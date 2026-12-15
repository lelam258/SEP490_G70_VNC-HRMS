[CmdletBinding()]
param(
    [string]$ConnectionString,
    [switch]$Apply,
    [switch]$ConfirmAliases,
    [switch]$AllowDefaultJoinDate,
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if (!$ConnectionString) {
    $settings = Get-Content (Join-Path $repoRoot 'backend/appsettings.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $ConnectionString = $settings.ConnectionStrings.DefaultConnection
}
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repoRoot '.local/staff-site-reconciliation' }
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$stamp = [datetime]::Now.ToString('yyyyMMdd-HHmmss-fff')
$sql = Get-Content (Join-Path $PSScriptRoot 'ReconcileStaffSitesFromPayroll2026.sql') -Raw -Encoding UTF8
$connection = [Data.SqlClient.SqlConnection]::new($ConnectionString)

function Invoke-TableQuery([string]$Text, [string]$AccountsJson = '[]') {
    $command = $connection.CreateCommand()
    $command.CommandTimeout = 120
    $command.CommandText = $Text
    [void]$command.Parameters.Add('@AccountsJson',[Data.SqlDbType]::NVarChar,-1)
    $command.Parameters['@AccountsJson'].Value = $AccountsJson
    $data = [Data.DataSet]::new()
    $adapter = [Data.SqlClient.SqlDataAdapter]::new($command)
    try { [void]$adapter.Fill($data); return ,$data } finally { $adapter.Dispose(); $command.Dispose() }
}
function New-PasswordHash([string]$Password) {
    $salt = New-Object byte[] 16
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($salt) } finally { $rng.Dispose() }
    $derive = [Security.Cryptography.Rfc2898DeriveBytes]::new($Password,$salt,210000,[Security.Cryptography.HashAlgorithmName]::SHA512)
    try { $key = $derive.GetBytes(32) } finally { $derive.Dispose() }
    $bytes = New-Object byte[] 61
    $bytes[0] = 1
    [Buffer]::BlockCopy([BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([int]2)),0,$bytes,1,4)
    [Buffer]::BlockCopy([BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([int]210000)),0,$bytes,5,4)
    [Buffer]::BlockCopy([BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([int]16)),0,$bytes,9,4)
    [Buffer]::BlockCopy($salt,0,$bytes,13,16)
    [Buffer]::BlockCopy($key,0,$bytes,29,32)
    return [Convert]::ToBase64String($bytes)
}
try {
    $connection.Open()
    $preview = Invoke-TableQuery $sql
    $preview.Tables[0] | Select-Object SiteCode,SourceRow,SourceName,FullName,staff_code,PreviousSite,DepartmentName,PlannedAction,NeedsDefaultDate |
        Export-Csv (Join-Path $OutputDirectory "$stamp-plan.csv") -NoTypeInformation -Encoding UTF8
    $preview.Tables[0] | Group-Object SiteCode,PlannedAction | Select-Object Name,Count | Format-Table -AutoSize
    Write-Output "Unlisted employees preserved: $($preview.Tables[1].Rows.Count)"
    if (!$Apply) { Write-Output 'Preview only. No database changes.'; return }
    if (!$ConfirmAliases) { throw 'ConfirmAliases is required after verifying the four name mappings.' }
    if (!$AllowDefaultJoinDate -and @($preview.Tables[0] | Where-Object NeedsDefaultDate -eq $true).Count) {
        throw 'AllowDefaultJoinDate is required for new staff without a known join date.'
    }
    # Keep a local pre-change snapshot. Never print existing password hashes or commit this output.
    $backup = Invoke-TableQuery 'SELECT DB_NAME() AS database_name; SELECT * FROM dbo.staff; SELECT * FROM dbo.users; SELECT * FROM dbo.positions; SELECT * FROM dbo.departments; SELECT * FROM dbo.sites;'
    $backup.WriteXml((Join-Path $OutputDirectory "$stamp-before.xml"),[Data.XmlWriteMode]::WriteSchema)
    $existing = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($user in $backup.Tables[2]) { [void]$existing.Add([string]$user.username) }
    $accounts = @(); $credentials = @()
    foreach ($row in $preview.Tables[0]) {
        if ($row.PlannedAction -ne 'CREATE') { continue }
        $plain = ([string]$row.FullName).Replace([char]0x0110,[char]'D').Replace([char]0x0111,[char]'d').Normalize([Text.NormalizationForm]::FormD)
        $stem = [regex]::Replace($plain.ToLowerInvariant(),'[^a-z0-9]','')
        $stem = $stem.Substring(0,[Math]::Min(30,$stem.Length))
        $suffix = 0
        do {
            $tail = if ($suffix -eq 0) { '' } else { [string]$suffix }
            $username = "$stem$tail@vnc.local"
            $suffix++
        } while (!$existing.Add($username))
        $randomBytes = New-Object byte[] 18
        $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
        try { $rng.GetBytes($randomBytes) } finally { $rng.Dispose() }
        $password = 'Vn!' + [Convert]::ToBase64String($randomBytes) + '9a'
        $accounts += [pscustomobject]@{ SiteCode=$row.SiteCode; SourceRow=[int]$row.SourceRow; Username=$username; PasswordHash=(New-PasswordHash $password) }
        $credentials += [pscustomobject]@{ SiteCode=$row.SiteCode; FullName=$row.FullName; Username=$username; Password=$password }
    }
    $credentialPath = Join-Path $OutputDirectory "$stamp-new-accounts.csv"
    if ($credentials.Count) { $credentials | Export-Csv $credentialPath -NoTypeInformation -Encoding UTF8 }
    $applySql = $sql.Replace('DECLARE @Apply bit = 0;','DECLARE @Apply bit = 1;').
        Replace('DECLARE @ConfirmAliases bit = 0;','DECLARE @ConfirmAliases bit = 1;').
        Replace("DECLARE @NewAccountsJson nvarchar(max) = N'[]';",'DECLARE @NewAccountsJson nvarchar(max) = @AccountsJson;')
    if ($AllowDefaultJoinDate) { $applySql = $applySql.Replace('DECLARE @AllowPlaceholderDate bit = 0;','DECLARE @AllowPlaceholderDate bit = 1;') }
    $json = ConvertTo-Json -InputObject @($accounts) -Depth 3 -Compress
    $result = Invoke-TableQuery $applySql $json
    $result.Tables[$result.Tables.Count-1] | Format-Table -AutoSize
    $verification = Invoke-TableQuery 'SELECT s.staff_id,s.staff_code,s.full_name,t.site_code,d.name AS department,p.name AS position,s.date_joined,s.status,u.username,u.account_status,u.is_provisioned FROM dbo.staff s JOIN dbo.users u ON u.user_id=s.user_id LEFT JOIN dbo.sites t ON t.site_id=s.site_id LEFT JOIN dbo.departments d ON d.department_id=s.department_id LEFT JOIN dbo.positions p ON p.position_id=s.position_id ORDER BY t.site_code,s.full_name;'
    $verification.Tables[0] | Export-Csv (Join-Path $OutputDirectory "$stamp-after.csv") -NoTypeInformation -Encoding UTF8
    Write-Output "Applied successfully. Backup and verification: $OutputDirectory"
    if ($credentials.Count) { Write-Output "New active accounts: $($credentials.Count). Credentials saved locally: $credentialPath" }
} finally { $connection.Dispose() }
