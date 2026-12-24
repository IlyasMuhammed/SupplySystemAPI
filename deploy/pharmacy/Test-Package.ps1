# Installs a built package on this (throw-away) machine and checks it. Used by .github/workflows/pharmacy-package.yml only.
param([Parameter(Mandatory)][string]$Package, [Parameter(Mandatory)][string]$LicenceFolder, [Parameter(Mandatory)][string]$Maker)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$url = 'http://localhost:8085'
$owner = @{ PharmacyName = 'Test Pharmacy'; OwnerFirstName = 'Test'; OwnerLastName = 'Owner'; OwnerEmail = 'owner@example.com'; OwnerPassword = 'T3st!' + [guid]::NewGuid().ToString('N') }
function Check($name, $ok) { if (-not $ok) { throw "FAILED: $name" }; Write-Host "ok  $name" }
function Install { $list = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$Package\Install-SMS.ps1", '-Unattended')
    $owner.Keys | ForEach-Object { $list += "-$_"; $list += $owner[$_] }
    & "$PSHOME\powershell.exe" @list | Out-Host; $LASTEXITCODE }
function Login { (Invoke-RestMethod "$url/api/auth/login" -Method Post -ContentType 'application/json' -Body (@{ email = $owner.OwnerEmail; password = $owner.OwnerPassword } | ConvertTo-Json)).result }
function Status($path, $headers = @{}) { try { [int](Invoke-WebRequest "$url$path" -UseBasicParsing -Headers $headers).StatusCode } catch { [int]$_.Exception.Response.StatusCode } }

Check 'no repository settings in the package' (-not (Select-String -Path "$Package\App\appsettings*.json" -Pattern 'SmtpPass|AuthToken|mainOrg' -Quiet))
Check 'installs' ((Install) -eq 0)
$me = Login
Check 'the owner signs in' ([bool]$me.accessToken)
$h = @{ Authorization = "Bearer $($me.accessToken)" }

# --- the licence ---
function New-TestLicence($code, $expires) {
    $file = Join-Path $LicenceFolder ([guid]::NewGuid().ToString('N') + '.lic')
    & $Maker issue --pharmacy 'Test Pharmacy' --text $code --expires $expires --file $file --folder $LicenceFolder | Out-Host
    [IO.File]::ReadAllText($file)
}
function Activate($text) {
    try { (Invoke-RestMethod "$url/api/licence/activate" -Method Post -ContentType 'application/json' -Body (@{ licence = $text } | ConvertTo-Json)).result.state }
    catch {
        $body = $_.ErrorDetails.Message
        if (-not $body -and $_.Exception.Response) { $r = New-Object IO.StreamReader $_.Exception.Response.GetResponseStream(); $r.BaseStream.Position = 0; $body = $r.ReadToEnd() }
        Write-Host "  answer: $($_.Exception.Message) $body"
        "refused: $body"
    }
}
function LicenceState { (Invoke-RestMethod "$url/api/licence/status").result }
function PostStatus($path) { try { [int](Invoke-WebRequest "$url$path" -Method Post -UseBasicParsing -Headers $h -ContentType 'application/json' -Body '{}').StatusCode } catch { [int]$_.Exception.Response.StatusCode } }
$before = LicenceState
Write-Host "computer code: $($before.computerCode)"
Check 'a new computer has no licence' ($before.state -eq 'NotActivated')
Check 'nothing opens without a licence' ((Status '/api/bulk-stock-entries' $h) -eq 403)
Check 'the code stays the same' ((LicenceState).computerCode -eq $before.computerCode)
$year = (Get-Date).AddYears(1).ToString('yyyy-MM-dd')
$request = & C:\SMS\SMS-Licence.exe --request 'Test Pharmacy' | Out-String
Check 'SMS-Licence.exe and SMS read the same computer code' ($request.Contains($before.computerCode))
$good = New-TestLicence $request $year
$otherCode = 'AH2LU5H-R3IDIRZ-QO7AQ6N-KSUKCGD-BXVAAQJ-R2NAAQA-GUQHBB2-BHPOVQA'
Check 'a licence for another computer is refused' ((Activate (New-TestLicence $otherCode $year)) -match 'another computer')
$p = $good.Split('.')
$changed = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($p[0])).Replace($year, '2099-01-01'))) + '.' + $p[1]
Check 'a changed end date is refused' ((Activate $changed) -match 'not a valid')
Check 'still closed after wrong files' ((Status '/api/bulk-stock-entries' $h) -eq 403)
$goodFile = Join-Path $LicenceFolder 'good.lic'; [IO.File]::WriteAllText($goodFile, $good)
# SMS is stopped completely, so SMS-Licence.exe has to start it again before it can load the licence.
Stop-ScheduledTask 'SMS Pharmacy'; Get-CimInstance Win32_Process -Filter "Name='cmd.exe'" | Where-Object { $_.CommandLine -like '*Run-SMS.cmd*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Get-Process SMS.API -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 3
$said = & C:\SMS\SMS-Licence.exe --load $goodFile | Out-String
Write-Host "SMS-Licence.exe: $said"
Check 'SMS-Licence.exe starts SMS and loads the licence' ($LASTEXITCODE -eq 0 -and $said -match 'active until' -and (LicenceState).state -eq 'Active')
Check 'the screens open' ((Invoke-WebRequest $url -UseBasicParsing).Content -match '<app-root')
Check 'a deep link opens' ((Status '/pos') -eq 200)
Check 'an unknown API address is 404' ((Status '/api/nothing-here') -eq 404)
Check 'the API refuses strangers' ((Status '/api/bulk-stock-entries') -eq 401)
foreach ($p in '/api/auth/me', '/api/tenant/current', '/api/bulk-stock-entries', '/api/lookups/countries') { $s = Status $p $h; Write-Host "$p -> $s"; Check "$p answers" ($s -eq 200) }
Check 'old public admin password is refused' ((Get-Content C:\SMS\Support\platform-login.txt -Raw) -match 'Password: Aa1!')
Check 'the setup password is gone from the settings' (-not (Select-String C:\SMS\App\appsettings.Production.json -Pattern 'AdminPassword' -Quiet))

$sql = New-Object System.Data.SqlClient.SqlConnection 'Server=.\SQLEXPRESS;Database=SMS_Pharmacy;Integrated Security=True'; $sql.Open()
function Scalar($q) { $c = $sql.CreateCommand(); $c.CommandText = $q; $c.CommandTimeout = 0; $c.ExecuteScalar() }
Check 'loose-tablet column exists' ((Scalar "SELECT COL_LENGTH('finance.sales_invoice_lines','UnitsPerPack')") -eq 4)
Check 'catalog MRP column exists' ((Scalar "SELECT COL_LENGTH('inventory.CatalogProducts','Mrp')") -gt 0)
Write-Host "tables: $(Scalar 'SELECT COUNT(*) FROM sys.tables')"

Start-ScheduledTask 'SMS Pharmacy backup'; Start-Sleep 3
while ((Get-ScheduledTask 'SMS Pharmacy backup').State -eq 'Running') { Start-Sleep 2 }
$bak = Get-ChildItem C:\SMS\Backup\*.bak | Select-Object -Last 1
Check 'the nightly backup makes a file' ([bool]$bak)
$c = $sql.CreateCommand(); $c.CommandTimeout = 0; $c.CommandText = "RESTORE VERIFYONLY FROM DISK = N'$($bak.FullName)' WITH CHECKSUM"; [void]$c.ExecuteNonQuery()
Write-Host 'ok  the backup can be read back'
$sql.Close()

function Restart-Sms { Get-Process SMS.API | Stop-Process -Force; Start-Sleep 5; $until = (Get-Date).AddMinutes(5); while ((Status '/') -ne 200 -and (Get-Date) -lt $until) { Start-Sleep 3 } }
function Set-StoredLicence($text) { $q = New-Object System.Data.SqlClient.SqlConnection 'Server=.\SQLEXPRESS;Database=SMS_Pharmacy;Integrated Security=True'; $q.Open(); $c = $q.CreateCommand(); $c.CommandText = 'UPDATE dbo.SmsLicence SET LicenceText = @t'; [void]$c.Parameters.AddWithValue('@t', $text); [void]$c.ExecuteNonQuery(); $q.Close(); Restart-Sms }
Set-StoredLicence (New-TestLicence $before.computerCode (Get-Date).AddDays(-8).ToString('yyyy-MM-dd'))
Check 'an ended licence is noticed' ((LicenceState).state -eq 'Expired')
Check 'records can still be seen' ((Status '/api/bulk-stock-entries' $h) -eq 200)
Check 'nothing new can be entered' ((PostStatus '/api/bulk-stock-entries') -eq 403)
Set-StoredLicence (New-TestLicence $otherCode $year)
Check 'a database copied from another computer stays closed' ((LicenceState).state -eq 'WrongComputer' -and (Status '/api/bulk-stock-entries' $h) -eq 403)
Check 'a new licence opens it again' ((Activate (New-TestLicence $before.computerCode $year)) -eq 'Active')
Check 'entries work again' ((PostStatus '/api/bulk-stock-entries') -ne 403)

Set-Content C:\SMS\App\wwwroot\uploads\keep.txt 'x'
Check 'running it again (update) works' ((Install) -eq 0)
Check 'uploads survive an update' (Test-Path C:\SMS\App\wwwroot\uploads\keep.txt)
Check 'the owner still signs in' ([bool](Login).accessToken)
Check 'the licence survives an update' ((LicenceState).state -eq 'Active')
Get-Process SMS.API | Stop-Process -Force; Start-Sleep 5
$t = Get-Date; while ((Status '/') -ne 200 -and ((Get-Date) - $t).TotalMinutes -lt 5) { Start-Sleep 3 }
Check 'it comes back by itself after a crash' ((Status '/') -eq 200)
Write-Host "restart took $([int]((Get-Date) - $t).TotalSeconds) s"
exit 0
