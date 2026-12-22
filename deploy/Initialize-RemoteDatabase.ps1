<#
.SYNOPSIS
    Applies EF Core migrations and creates the initial Admin account on the remote SQL Server (MonsterASP / SmarterASP).
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File deploy/Initialize-RemoteDatabase.ps1 -AdminUsername admin -AdminPassword "StrongPassword@123" -AdminEmail "admin@vnchrms.site"
#>
[CmdletBinding()]
param(
    [string]$AdminUsername = 'admin',
    [string]$AdminPassword = '',
    [string]$AdminEmail = 'admin@vnchrms.site',
    [switch]$SkipBootstrap
)

$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$backendDir = Join-Path $repoRoot 'backend'
$prodSettingsPath = Join-Path $backendDir 'appsettings.Production.json'

if (-not (Test-Path $prodSettingsPath)) {
    throw "Missing $prodSettingsPath. Copy backend/appsettings.Production.example.json to backend/appsettings.Production.json and configure your remote SQL Server ConnectionString first."
}

$config = Get-Content $prodSettingsPath -Raw | ConvertFrom-Json
$connectionString = $config.ConnectionStrings.DefaultConnection
$jwtSigningKey = $config.Jwt.SigningKey

if ([string]::IsNullOrWhiteSpace($connectionString) -or $connectionString -like '*YOUR_DB_PASSWORD*') {
    throw 'Please set a real ConnectionStrings:DefaultConnection in backend/appsettings.Production.json.'
}

if ([string]::IsNullOrWhiteSpace($jwtSigningKey) -or $jwtSigningKey -like 'REPLACE_WITH_*' -or [System.Text.Encoding]::UTF8.GetByteCount($jwtSigningKey) -lt 32) {
    throw 'Please set Jwt:SigningKey (at least 32 characters) in backend/appsettings.Production.json.'
}

Write-Host '=== [1/2] Applying EF Core Migrations to Remote SQL Server ===' -ForegroundColor Cyan
Push-Location $repoRoot
try {
    $env:ConnectionStrings__DefaultConnection = $connectionString
    $env:Jwt__SigningKey = $jwtSigningKey
    $env:ASPNETCORE_ENVIRONMENT = 'Production'

    dotnet ef database update --no-build --configuration Release --project (Join-Path $backendDir 'Backend.csproj') --startup-project (Join-Path $backendDir 'Backend.csproj') --connection $connectionString
    if ($LASTEXITCODE -ne 0) { throw 'dotnet ef database update failed.' }

    if (-not $SkipBootstrap) {
        if ([string]::IsNullOrWhiteSpace($AdminPassword)) {
            $securePwd = Read-Host 'Enter initial Admin password (min 6 chars, uppercase + digit + special char)' -AsSecureString
            $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePwd)
            try { $AdminPassword = [System.Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr) }
            finally { [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
        }

        Write-Host '=== [2/2] Bootstrapping Initial Admin Account ===' -ForegroundColor Cyan
        dotnet run --project (Join-Path $backendDir 'Backend.csproj') -- `
            --BootstrapOnly=true `
            --ConnectionStrings:DefaultConnection="$connectionString" `
            --Jwt:SigningKey="$jwtSigningKey" `
            --Bootstrap:Username="$AdminUsername" `
            --Bootstrap:Password="$AdminPassword" `
            --Bootstrap:Email="$AdminEmail"
        if ($LASTEXITCODE -ne 0) { throw 'Bootstrap failed.' }
    }
}
finally {
    Remove-Item Env:ConnectionStrings__DefaultConnection -ErrorAction SilentlyContinue
    Remove-Item Env:Jwt__SigningKey -ErrorAction SilentlyContinue
    Remove-Item Env:ASPNETCORE_ENVIRONMENT -ErrorAction SilentlyContinue
    Pop-Location
}

Write-Host 'Remote database initialized successfully!' -ForegroundColor Green
