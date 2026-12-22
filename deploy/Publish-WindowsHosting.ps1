<#
.SYNOPSIS
    Builds React frontend + ASP.NET Core 8 backend into a single Windows Hosting (IIS) package for vnchrms.site.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File deploy/Publish-WindowsHosting.ps1
#>
[CmdletBinding()]
param(
    [switch]$SkipNpmInstall,
    [switch]$SkipMigrationScript,
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$frontendDir = Join-Path $repoRoot 'frontend'
$backendDir = Join-Path $repoRoot 'backend'
$deployDir = Join-Path $repoRoot 'deploy'
$publishDir = Join-Path $deployDir 'publish'
$zipPath = Join-Path $deployDir 'vnchrms-publish.zip'
$sqlScriptPath = Join-Path $deployDir 'vnc-hrms-migration.sql'

Write-Host '=== [1/5] Build Frontend (React + Vite) ===' -ForegroundColor Cyan
Push-Location $frontendDir
try {
    if (-not $SkipNpmInstall -and -not (Test-Path (Join-Path $frontendDir 'node_modules'))) {
        npm ci
        if ($LASTEXITCODE -ne 0) { throw 'npm ci failed.' }
    }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw 'npm run build failed.' }
}
finally {
    Pop-Location
}

Write-Host '=== [2/5] Publish Backend (.NET 8 Release) ===' -ForegroundColor Cyan
if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}
$publishArgs = @('publish', (Join-Path $backendDir 'Backend.csproj'), '-c', 'Release', '-o', $publishDir)
if ($NoRestore) {
    $publishArgs += '--no-restore'
}
& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

# Remove non-Windows / ARM runtime binaries (QuestPDF, SqlClient) to keep ZIP small for Windows IIS hosting
$runtimesDir = Join-Path $publishDir 'runtimes'
if (Test-Path $runtimesDir) {
    Get-ChildItem $runtimesDir -Directory | Where-Object { $_.Name -notin @('win', 'win-x64', 'win-x86') } | Remove-Item -Recurse -Force
}

Write-Host '=== [3/5] Bundle Frontend dist into publish/wwwroot ===' -ForegroundColor Cyan
$wwwrootDir = Join-Path $publishDir 'wwwroot'
New-Item -ItemType Directory -Path $wwwrootDir -Force | Out-Null
Copy-Item -Path (Join-Path $frontendDir 'dist\*') -Destination $wwwrootDir -Recurse -Force

# Remove development config from publish output if present
$devSettings = Join-Path $publishDir 'appsettings.Development.json'
if (Test-Path $devSettings) {
    Remove-Item $devSettings -Force
}

$prodSettingsSource = Join-Path $backendDir 'appsettings.Production.json'
if (Test-Path $prodSettingsSource) {
    Copy-Item -Path $prodSettingsSource -Destination (Join-Path $publishDir 'appsettings.Production.json') -Force
    Write-Host 'Included backend/appsettings.Production.json in publish output.' -ForegroundColor Green
}
else {
    Write-Warning 'backend/appsettings.Production.json not found! Copy backend/appsettings.Production.example.json -> backend/appsettings.Production.json and fill in your real ConnectionString & Jwt:SigningKey before uploading.'
}

# Ensure web.config exists and sets ASPNETCORE_ENVIRONMENT=Production
$webConfigPath = Join-Path $publishDir 'web.config'
if (Test-Path $webConfigPath) {
    [xml]$xml = Get-Content $webConfigPath
    $aspNetCore = $xml.SelectSingleNode('//aspNetCore')
    if ($null -ne $aspNetCore) {
        $envVars = $aspNetCore.SelectSingleNode('environmentVariables')
        if ($null -eq $envVars) {
            $envVars = $xml.CreateElement('environmentVariables')
            [void]$aspNetCore.AppendChild($envVars)
        }
        $existing = $envVars.SelectSingleNode("environmentVariable[@name='ASPNETCORE_ENVIRONMENT']")
        if ($null -eq $existing) {
            $envNode = $xml.CreateElement('environmentVariable')
            $envNode.SetAttribute('name', 'ASPNETCORE_ENVIRONMENT')
            $envNode.SetAttribute('value', 'Production')
            [void]$envVars.AppendChild($envNode)
        }
        $xml.Save($webConfigPath)
    }
}

if (-not $SkipMigrationScript) {
    Write-Host '=== [4/5] Generate Idempotent SQL Migration Script ===' -ForegroundColor Cyan
    Push-Location $repoRoot
    try {
        $efArgs = @('ef', 'migrations', 'script', '--idempotent', '--project', (Join-Path $backendDir 'Backend.csproj'), '--startup-project', (Join-Path $backendDir 'Backend.csproj'), '--output', $sqlScriptPath)
        if ($NoRestore) {
            $efArgs += @('--no-build', '--configuration', 'Release')
        }
        & dotnet @efArgs
        if ($LASTEXITCODE -ne 0) {
            Write-Warning 'Could not generate SQL migration script automatically. You can run Initialize-RemoteDatabase.ps1 instead.'
        }
        else {
            Write-Host "Generated SQL migration script: $sqlScriptPath" -ForegroundColor Green
        }
    }
    finally {
        Pop-Location
    }
}

Write-Host '=== [5/5] Create ZIP package ===' -ForegroundColor Cyan
if (Test-Path $zipPath) {
    Remove-Item $zipPath -Force
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($publishDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host ''
Write-Host 'DONE! Deployment package is ready:' -ForegroundColor Green
Write-Host "  ZIP file   : $zipPath"
Write-Host "  Folder     : $publishDir"
if (Test-Path $sqlScriptPath) {
    Write-Host "  SQL script : $sqlScriptPath"
}
