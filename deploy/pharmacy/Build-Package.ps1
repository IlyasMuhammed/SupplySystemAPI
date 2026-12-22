<#
  Makes the SMS-Setup folder for a pharmacy's computer. Run on a developer machine (or in GitHub Actions) with the .NET 8 SDK and Node 20+:
      powershell -ExecutionPolicy Bypass -File deploy\pharmacy\Build-Package.ps1 -IncludeSqlServer
  -IncludeSqlServer also downloads SQL Server Express into the folder, so the pharmacy needs no internet.
  The repository's appsettings.json is never packed: its secrets must not reach a customer.
#>
param([string]$Output = "$PSScriptRoot\..\..\SMS-Setup", [switch]$IncludeSqlServer)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
$Output = [IO.Path]::GetFullPath($Output)
function Run($what, [scriptblock]$do) { & $do; if ($LASTEXITCODE -ne 0) { throw "$what failed." } }

if (Test-Path "$Output\App") { Remove-Item "$Output\App" -Recurse -Force }
New-Item -ItemType Directory -Force "$Output\App" | Out-Null

Push-Location "$repo\SupplyChainFrontend"
try {
    if (-not (Test-Path node_modules)) { Run 'npm ci' { npm ci --legacy-peer-deps } }
    Run 'The screens build' { npx ng build --configuration 'production,pharmacy' }
} finally { Pop-Location }
# Naming a runtime makes NuGet report old System.* facade packages (NU1605) as errors; .NET 8 brings its own copies of them.
Run 'The server build' { dotnet publish "$repo\src\SMS.API\SMS.API.csproj" -c Release -r win-x64 --self-contained true -o "$Output\App" '-p:WarningsAsErrors=' }

Remove-Item "$Output\App\appsettings*.json", "$Output\App\web.config" -Force -ErrorAction SilentlyContinue
if (Test-Path "$Output\App\wwwroot") { Remove-Item "$Output\App\wwwroot" -Recurse -Force }
Copy-Item "$PSScriptRoot\appsettings.json" "$Output\App"
Copy-Item "$repo\SupplyChainFrontend\dist\sakai-ng\browser" "$Output\App\wwwroot" -Recurse
Remove-Item "$Output\App\wwwroot\web.config" -ErrorAction SilentlyContinue
'Install-SMS.cmd', 'Install-SMS.ps1', 'Run-SMS.cmd', 'Backup-SMS.ps1', 'Backup-To-USB.cmd', 'Backup-To-USB.ps1' |
    ForEach-Object { Copy-Item "$PSScriptRoot\$_" $Output -Force }
if ($IncludeSqlServer -and -not (Test-Path "$Output\SQLEXPR_x64_ENU.exe")) {
    $url = (Select-String -Path "$PSScriptRoot\Install-SMS.ps1" -Pattern "SqlUrl\s*=\s*'([^']+)'").Matches[0].Groups[1].Value
    Invoke-WebRequest $url -OutFile "$Output\SQLEXPR_x64_ENU.exe" -UseBasicParsing
}
Write-Host "Ready: $Output" -ForegroundColor Green
