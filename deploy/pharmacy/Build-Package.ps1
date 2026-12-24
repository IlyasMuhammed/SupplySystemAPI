<#
  Makes the SMS-Setup folder for a pharmacy's computer. Run on a developer machine (or in GitHub Actions) with the .NET 8 SDK and Node 20+:
      powershell -ExecutionPolicy Bypass -File deploy\pharmacy\Build-Package.ps1 -IncludeSoftware
  -IncludeSoftware also downloads everything listed in setup.json into the folder, so the pharmacy needs no internet.
  The licence check needs deploy\pharmacy\licence-public-key.xml: the public half of the key made by tools\licence-maker on our own computer.
  -Zip also makes SMS-Setup.zip beside the folder, to put on the website. Publish-Pharmacy.cmd does exactly that.
  The repository's appsettings.json is never packed: its secrets must not reach a customer.
#>
param([string]$Output = "$PSScriptRoot\..\..\SMS-Setup", [switch]$IncludeSoftware,
    [string]$LicencePublicKey = "$PSScriptRoot\licence-public-key.xml", [switch]$ServerOnly, [switch]$Zip)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
$Output = [IO.Path]::GetFullPath($Output)
function Run($what, [scriptblock]$do) { & $do; if ($LASTEXITCODE -ne 0) { throw "$what failed." } }

if (-not (Test-Path $LicencePublicKey)) { throw 'The licence public key is missing, so this package would run on any computer. Make your key with tools\licence-maker and save the public key as deploy\pharmacy\licence-public-key.xml.' }
$LicencePublicKey = (Resolve-Path $LicencePublicKey).Path
$keyText = [IO.File]::ReadAllText($LicencePublicKey)
if ($keyText -match '<(P|D|Q)>') { throw 'STOP: this file holds the SECRET key. Only the public key may be used here.' }
if ($keyText -notmatch '^\s*<RSAKeyValue><Modulus>([^<]+)</Modulus><Exponent>[^<]+</Exponent></RSAKeyValue>\s*$') { throw 'licence-public-key.xml is not a public key.' }
$modulus = $Matches[1]

if (-not $ServerOnly) {
if (Test-Path "$Output\App") { Remove-Item "$Output\App" -Recurse -Force }
New-Item -ItemType Directory -Force "$Output\App" | Out-Null

Push-Location "$repo\SupplyChainFrontend"
try {
    if (-not (Test-Path node_modules)) { Run 'npm ci' { npm ci --legacy-peer-deps } }
    Run 'The screens build' { npx ng build --configuration 'production,pharmacy' }
} finally { Pop-Location }
}
# Naming a runtime makes NuGet report old System.* facade packages (NU1605) as errors; .NET 8 brings its own copies of them.
Run 'The server build' { dotnet publish "$repo\src\SMS.API\SMS.API.csproj" -c Release -r win-x64 --self-contained true -o "$Output\App" '-p:WarningsAsErrors=' "-p:LicencePublicKeyFile=$LicencePublicKey" }
if (-not [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$Output\App\SMS.API.dll")).Contains($modulus)) { throw 'The licence key did not get into the program. Delete src\SMS.API\obj and build again.' }

# The program the pharmacy opens to make its licence text and to load the licence. A new one goes into every package.
Run 'The licence program build' { dotnet build "$repo\tools\licence-request\SMS-Licence.csproj" -c Release -o "$repo\tools\licence-request\bin\package" }
Copy-Item "$repo\tools\licence-request\bin\package\SMS-Licence.exe" $Output -Force

Remove-Item "$Output\App\appsettings*.json", "$Output\App\web.config" -Force -ErrorAction SilentlyContinue
if (-not $ServerOnly -and (Test-Path "$Output\App\wwwroot")) { Remove-Item "$Output\App\wwwroot" -Recurse -Force }
Copy-Item "$PSScriptRoot\appsettings.json" "$Output\App"
if (-not $ServerOnly) { Copy-Item "$repo\SupplyChainFrontend\dist\sakai-ng\browser" "$Output\App\wwwroot" -Recurse }
Remove-Item "$Output\App\wwwroot\web.config" -ErrorAction SilentlyContinue
'Install-SMS.cmd', 'Install-SMS.ps1', 'Run-SMS.cmd', 'Backup-SMS.ps1', 'Backup-To-USB.cmd', 'Backup-To-USB.ps1' |
    ForEach-Object { Copy-Item "$PSScriptRoot\$_" $Output -Force }
# setup.json is filled in per pharmacy, so one that is already in the folder is kept.
if (-not (Test-Path "$Output\setup.json")) { Copy-Item "$PSScriptRoot\setup.json" $Output }
if ($IncludeSoftware) {
    foreach ($item in (Get-Content "$Output\setup.json" -Raw | ConvertFrom-Json).software) {
        $file = Join-Path $Output $item.file
        New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
        if (-not (Test-Path $file)) { Write-Host "Downloading $($item.name)..."; Invoke-WebRequest $item.download -OutFile $file -UseBasicParsing }
        if ($item.sha256 -and (Get-FileHash $file).Hash -ne $item.sha256) { throw "$($item.file) is not the version in setup.json." }
    }
}
if (Get-ChildItem $Output -Recurse -Include 'SMS-Licence-Maker*', '*.smskey', 'secret-key.dat') { throw 'STOP: the licence maker or its key is inside the package. Remove it before anyone gets this folder.' }
if ($Zip) {
    $details = Get-Content "$Output\setup.json" -Raw | ConvertFrom-Json
    if ("$($details.tenant.name)$($details.owner.email)".Trim()) { throw 'setup.json in the package holds a pharmacy''s details. Empty them before making a zip for the website.' }
    if (Test-Path "$Output.zip") { Remove-Item "$Output.zip" }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($Output, "$Output.zip")
    Write-Host "For the website: $Output.zip" -ForegroundColor Green
}
Write-Host "Ready: $Output" -ForegroundColor Green
