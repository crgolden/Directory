Set-StrictMode -Version Latest
$ErrorActionPreference = [Management.Automation.ActionPreference]::Stop
$script:publishAction = '/Action:Publish'
$script:sourceFileFormat = '/SourceFile:{0}'
$script:targetFormat = '/TargetConnectionString:{0}'
$script:waitForEachStatement = '/p:CommandTimeout=0'
$script:appSettingsRelativePath = 'Directory\appsettings.Development.json'
$script:packageRelativePath = 'Directory.Data\bin\Release\Directory.Data.dacpac'
$script:dataSourceKey = 'Data Source'
$script:catalogKey = 'Initial Catalog'
$script:userKey = 'User ID'
$script:passwordKey = 'Password'
$script:encryptKey = 'Encrypt'
$script:trustCertificateKey = 'TrustServerCertificate'
$script:integratedSecurityKey = 'Integrated Security'
$script:enabledValue = 'True'
$script:disabledValue = 'False'
$script:missingCatalogExitCode = 1
$script:missingCatalogMessage = 'SqlConnectionStringBuilder__InitialCatalog names no catalog, so there is no test database to publish the schema to'
$script:publishingFormat = 'Publishing Directory.Data to {0} on {1}'

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$developmentSql = (Get-Content -Raw (Join-Path $repo $script:appSettingsRelativePath) | ConvertFrom-Json).SqlConnectionStringBuilder
$catalog = $env:SqlConnectionStringBuilder__InitialCatalog
if ([string]::IsNullOrWhiteSpace($catalog)) {
    Write-Host $script:missingCatalogMessage
    exit $script:missingCatalogExitCode
}
$target = [Data.Common.DbConnectionStringBuilder]::new()
$target[$script:dataSourceKey] = $env:SqlConnectionStringBuilder__DataSource ?? $developmentSql.DataSource
$target[$script:catalogKey] = $catalog
if ($env:SqlConnectionStringBuilder__UserID) {
    $target[$script:userKey] = $env:SqlConnectionStringBuilder__UserID
    $target[$script:passwordKey] = $env:SqlConnectionStringBuilder__Password
    $target[$script:encryptKey] = $script:enabledValue
    $target[$script:trustCertificateKey] = $script:disabledValue
}
else {
    $target[$script:integratedSecurityKey] = [string]$developmentSql.IntegratedSecurity
    $target[$script:trustCertificateKey] = [string]$developmentSql.TrustServerCertificate
}
Write-Host ($script:publishingFormat -f $catalog, $target[$script:dataSourceKey])
$source = Join-Path $repo $script:packageRelativePath
sqlpackage $script:publishAction ($script:sourceFileFormat -f $source) ($script:targetFormat -f $target.ConnectionString) $script:waitForEachStatement
exit $LASTEXITCODE
