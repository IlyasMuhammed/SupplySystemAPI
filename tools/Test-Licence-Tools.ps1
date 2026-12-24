# Builds and checks both licence programs on a throw-away Windows machine. Used by .github/workflows/pharmacy-package.yml only.
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
function Check($name, $ok) { if (-not $ok) { throw "FAILED: $name" }; Write-Host "ok  $name" }
foreach ($t in 'licence-request', 'licence-maker') { dotnet build "$PSScriptRoot\$t" -c Release -o "$Out\$t" -v q -clp:ErrorsOnly; if ($LASTEXITCODE) { throw "$t does not build." } }
$ask = "$Out\licence-request\SMS-Licence.exe"; $make = "$Out\licence-maker\SMS-Licence-Maker.exe"
$dir = Join-Path $env:TEMP ('lm-' + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $dir | Out-Null
$oldDir = Join-Path $dir 'old'; $newDir = Join-Path $dir 'new'

# A key made with the first licence maker (the script of commit 27a2686) must go on working.
$old = Join-Path $dir 'old.ps1'
git -C $PSScriptRoot show 27a2686:tools/licence-maker/SMS-Licence-Maker.ps1 | Set-Content $old
. $old -Action Functions -Folder $oldDir
New-Key; Export-Key "$dir\old.smskey" 'a long pass phrase'
$secret = Get-KeyXml; $public = [IO.File]::ReadAllText($PublicFile)

# Piping makes PowerShell wait for a program that has a window.
$request = (& $ask --request 'Al-Shifa (24/7)   Pharmacy' | Out-String).Trim()
Write-Host $request
Check 'the pharmacy program makes the text' ($LASTEXITCODE -eq 0 -and $request -match 'Pharmacy: Al-Shifa \(24/7\) Pharmacy' -and $request -match 'Computer: ([A-Z2-7]{7}-){7}[A-Z2-7]{7}')
$until = (Get-Date).AddYears(1).ToString('yyyy-MM-dd')
function Maker { $script:said = (& $make @args | Out-String).Trim(); $LASTEXITCODE -eq 0 }

Check 'the old key makes a licence' (Maker issue --folder $oldDir --text $request --expires $until --file "$dir\1.lic")
$p = [IO.File]::ReadAllText("$dir\1.lic").Split('.')
$rsa = New-Object Security.Cryptography.RSACng; $rsa.FromXmlString($public)
Check 'the public key accepts it' ($rsa.VerifyData([Convert]::FromBase64String($p[0]), [Convert]::FromBase64String($p[1]), [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1))
Check 'a text with lost line breaks works' (Maker issue --folder $oldDir --text ("Salam, " + ($request -replace '\r?\n', ' ') + " thanks") --expires $until --file "$dir\2.lic")
Check 'the code alone works' (Maker issue --folder $oldDir --text ($request -split 'Computer: ')[1] --pharmacy 'City Medicos' --expires (Get-Date).AddDays(12).ToString('yyyy-MM-dd') --file "$dir\3.lic")
Check 'a cut text is refused' (-not (Maker issue --folder $oldDir --text $request.Substring(0, $request.Length - 5) --expires $until --file "$dir\4.lic"))
[void](Maker list --folder $oldDir); Check 'the list keeps every licence and name' (($said -split "`n").Count -eq 3 -and $said -match 'Al-Shifa \(24/7\) Pharmacy\|')

Check 'a second key is refused' (-not (Maker create-key --folder $oldDir))
Check 'a wrong backup password is refused' (-not (Maker restore --folder $newDir --file "$dir\old.smskey" --password 'another pass phrase'))
Check 'the old backup opens in the new program' (Maker restore --folder $newDir --file "$dir\old.smskey" --password 'a long pass phrase')
Check 'it is the same key' ([IO.File]::ReadAllText("$newDir\licence-public-key.xml") -ceq $public -and [IO.File]::ReadAllText("$newDir\licence-public-key.xml") -notmatch '<(P|D|Q)>')
Check 'a short password is refused' (-not (Maker backup --folder $newDir --file "$dir\n.smskey" --password 'short'))
Check 'a new backup is made' (Maker backup --folder $newDir --file "$dir\n.smskey" --password 'a long pass phrase')
Remove-Item "$newDir\secret-key.dat"
Check 'and can be restored' ((Maker restore --folder $newDir --file "$dir\n.smskey" --password 'a long pass phrase'))
$KeyFile = "$newDir\secret-key.dat"
Check 'with the same secret' ((Get-KeyXml) -ceq $secret)

Check 'without SMS the licence is not loaded' ((& $ask --load "$dir\1.lic" | Out-String) -match 'not installed')
& $ask --picture "$dir\ask.png" | Out-Null; Check 'the pharmacy window opens' (Test-Path "$dir\ask.png")
Check 'the maker window opens' (Maker picture --folder $oldDir --file "$dir\make.png" --text $request)
foreach ($f in "$dir\ask.png", "$dir\make.png", $make) { Write-Host "FILE:$(Split-Path $f -Leaf):$([Convert]::ToBase64String([IO.File]::ReadAllBytes($f)))" }
exit 0
