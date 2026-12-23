# Checks the licence maker on a throw-away machine. Used by .github/workflows/pharmacy-package.yml only.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:TEMP ('lm-' + [guid]::NewGuid().ToString('N'))
. "$PSScriptRoot\SMS-Licence-Maker.ps1" -Action Functions -Folder $dir
function Check($name, $ok) { if (-not $ok) { throw "FAILED: $name" }; Write-Host "ok  $name" }
function Fails([scriptblock]$do) { try { & $do | Out-Null; $false } catch { $true } }

New-Key
$xml = Get-KeyXml; $public = [IO.File]::ReadAllText($PublicFile)
Check 'the public file holds no secret' ($public -notmatch '<(P|D|Q)>')
Check 'the key file is not readable text' (-not [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($KeyFile)).Contains('RSAKeyValue'))
Check 'a second key is refused' (Fails { New-Key })
$b = Join-Path $dir 'b.smskey'
Check 'a short backup password is refused' (Fails { Export-Key $b 'short' })
Export-Key $b 'a long pass phrase'
Remove-Item $KeyFile, $PublicFile
Check 'a wrong backup password is refused' (Fails { Import-Key $b 'another pass phrase' })
Check 'a refused backup leaves no key' (-not (Test-Path $KeyFile))
Import-Key $b 'a long pass phrase'
Check 'the backup brings back the same key' ((Get-KeyXml) -ceq $xml -and [IO.File]::ReadAllText($PublicFile) -ceq $public)

$code = 'AF6XQJJ-JHMESA3-LKQBQN4-Y2UGIYQ-6SCACZ4-MOI3GEP-2QUCVPG-PF4WZEG'
New-Licence 'Al-Shifa Pharmacy' $code (Get-Date).AddYears(1) (Join-Path $dir '1.lic')
New-Licence 'City Medicos' $code.ToLower().Replace('-', ' ') (Get-Date).AddDays(12) (Join-Path $dir '2.lic')
Check 'both licences are in the list' (@(Get-Licences).Count -eq 2)
Check 'a mistyped code is refused' (Fails { New-Licence 'X' ('B' + $code.Substring(1)) (Get-Date) (Join-Path $dir '3.lic') })
Check 'an incomplete code is refused' (Fails { New-Licence 'X' $code.Substring(0, 40) (Get-Date) (Join-Path $dir '3.lic') })
$png = Join-Path $dir 'window.png'
& "$PSHOME\powershell.exe" -NoProfile -ExecutionPolicy Bypass -STA -File "$PSScriptRoot\SMS-Licence-Maker.ps1" -Action Picture -Folder $dir -OutFile $png
Check 'the window opens' (Test-Path $png)
Write-Host "PICTURE:$([Convert]::ToBase64String([IO.File]::ReadAllBytes($png)))"
exit 0
