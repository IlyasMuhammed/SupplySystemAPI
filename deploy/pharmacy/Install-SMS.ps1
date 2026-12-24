<#
  Installs SMS Pharmacy on one Windows 10/11 computer, or updates an existing installation. Safe to run again.
  What it does: the software in setup.json (what is missing) -> C:\SMS -> empty database -> starts SMS -> creates the pharmacy and its owner's
  login -> daily backup and Desktop shortcuts. No IIS, .NET or SSMS is needed. Run it through Install-SMS.cmd.
  setup.json lists the software to install, with versions, and may hold the pharmacy's and owner's details; whatever is empty is asked.
  The owner's password is always asked, never written in a file.
#>
param(
    [string]$PharmacyName, [string]$OwnerFirstName, [string]$OwnerLastName, [string]$OwnerEmail, [string]$OwnerPassword,
    [switch]$Unattended
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$Root = 'C:\SMS'; $App = "$Root\App"; $Url = 'http://localhost:8085'; $Database = 'SMS_Pharmacy'
$Task = 'SMS Pharmacy'; $BackupTask = 'SMS Pharmacy backup'
$SettingsFile = "$App\appsettings.Production.json"
$DoneFile = "$Root\Support\installed.txt"

function Say($text)  { Write-Host ''; Write-Host $text -ForegroundColor Cyan }
function Stop-With($text) { throw "STOP: $text" }
function New-Secret([int]$bytes = 48) {
    $b = New-Object byte[] $bytes
    $r = [Security.Cryptography.RandomNumberGenerator]::Create(); $r.GetBytes($b); $r.Dispose()
    [Convert]::ToBase64String($b)
}
function Test-Password($p) {
    $p.Length -ge 8 -and $p -cmatch '[A-Z]' -and $p -cmatch '[a-z]' -and $p -match '\d' -and $p -match '[!@#$%^&*]'
}
function Read-Plain($prompt) {
    $s = Read-Host $prompt -AsSecureString
    [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($s))
}
function Invoke-Sql($sql, $db = 'master') {
    $c = New-Object System.Data.SqlClient.SqlConnection "Server=.\SQLEXPRESS;Database=$db;Integrated Security=True;Connect Timeout=30"
    $c.Open()
    try { $q = $c.CreateCommand(); $q.CommandTimeout = 0; $q.CommandText = $sql; $q.ExecuteScalar() } finally { $c.Close() }
}
function Invoke-Api($path, $body, $token) {
    $h = @{}; if ($token) { $h.Authorization = "Bearer $token" }
    $json = [Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Depth 6))
    try { Invoke-RestMethod "$Url/api/$path" -Method Post -Body $json -ContentType 'application/json' -Headers $h -TimeoutSec 600 }
    catch {
        $detail = $_.ErrorDetails.Message
        throw "SMS answered with an error on '$path': $($_.Exception.Message) $detail"
    }
}
function Stop-Sms {
    if (Get-ScheduledTask -TaskName $Task -ErrorAction SilentlyContinue) { Stop-ScheduledTask -TaskName $Task }
    Get-CimInstance Win32_Process -Filter "Name='cmd.exe'" | Where-Object { $_.CommandLine -like '*Run-SMS.cmd*' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Get-Process SMS.API -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$App\*" } | Stop-Process -Force
    Start-Sleep 2
}
function Wait-Sms([int]$minutes) {
    $until = (Get-Date).AddMinutes($minutes)
    while ((Get-Date) -lt $until) {
        try { if ((Invoke-WebRequest $Url -UseBasicParsing -TimeoutSec 10).StatusCode -eq 200) { return } } catch { }
        Start-Sleep 3; Write-Host '.' -NoNewline
    }
    Stop-With "SMS did not start in $minutes minutes. Send us the file $Root\Logs\sms.log."
}

try {
    Say 'SMS Pharmacy installation'
    $me = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { Stop-With 'Double-click Install-SMS and click Yes when Windows asks.' }
    if (-not [Environment]::Is64BitOperatingSystem -or [Environment]::OSVersion.Version.Build -lt 17763) { Stop-With 'This computer needs 64-bit Windows 10 (version 1809 or newer) or Windows 11.' }
    if (-not (Test-Path "$PSScriptRoot\App\SMS.API.exe")) { Stop-With 'The App folder is missing. Copy the whole SMS-Setup folder again.' }
    if ((Get-PSDrive C).Free -lt 10GB) { Stop-With 'Drive C needs at least 10 GB of free space.' }
    $firstTime = -not (Test-Path $DoneFile)
    try { $plan = Get-Content "$PSScriptRoot\setup.json" -Raw -Encoding UTF8 | ConvertFrom-Json } catch { Stop-With "The file setup.json is missing or has a typing mistake: $($_.Exception.Message)" }
    if (-not $PharmacyName)   { $PharmacyName   = "$($plan.tenant.name)".Trim() }
    if (-not $OwnerFirstName) { $OwnerFirstName = "$($plan.owner.firstName)".Trim() }
    if (-not $OwnerLastName)  { $OwnerLastName  = "$($plan.owner.lastName)".Trim() }
    if (-not $OwnerEmail)     { $OwnerEmail     = "$($plan.owner.email)".Trim() }

    if ($firstTime) {
        if (-not $Unattended) {
            Write-Host 'Please answer these questions. Internet is needed unless SQL Server is in the SMS-Setup folder.'
            while (-not $PharmacyName)   { $PharmacyName   = (Read-Host 'Pharmacy name').Trim() }
            while (-not $OwnerFirstName) { $OwnerFirstName = (Read-Host 'Owner first name').Trim() }
            while (-not $OwnerLastName)  { $OwnerLastName  = (Read-Host 'Owner last name').Trim() }
            while ($OwnerEmail -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') { $OwnerEmail = (Read-Host 'Owner email (used as the user name)').Trim() }
            while (-not $OwnerPassword) {
                Write-Host 'Password: 8 or more characters, with a capital letter, a small letter, a number and one of ! @ # $ % ^ & *'
                $p = Read-Plain 'Choose the owner password'
                if (-not (Test-Password $p)) { Write-Host 'That password does not follow the rule.' -ForegroundColor Yellow; continue }
                if ((Read-Plain 'Type it once more') -cne $p) { Write-Host 'The two passwords are different.' -ForegroundColor Yellow; continue }
                $OwnerPassword = $p
            }
        }
        if (-not ($PharmacyName -and $OwnerFirstName -and $OwnerLastName -and $OwnerEmail) -or -not (Test-Password "$OwnerPassword")) { Stop-With 'The pharmacy name, owner details or password are missing or not valid.' }
    }

    # 1. Software
    Say '1 of 5  Checking the software this computer needs'
    foreach ($item in $plan.software) {
        if (Get-Service $item.installedWhenServiceExists -ErrorAction SilentlyContinue) { Write-Host "$($item.name): already here."; continue }
        if ($item.installedWhenServiceExists -like 'MSSQL$*') {
            # SQL Server cannot start on disks that report sectors above 4 KB (many new laptops). Microsoft's documented setting fixes it.
            $sector = (fsutil fsinfo sectorinfo C: | Select-String 'PhysicalBytesPerSectorForAtomicity\s*:\s*(\d+)').Matches
            $key = 'HKLM:\SYSTEM\CurrentControlSet\Services\stornvme\Parameters\Device'
            if ($sector -and [int]$sector[0].Groups[1].Value -gt 4096 -and -not (Get-ItemProperty $key -Name ForcedPhysicalSectorSizeInBytes -ErrorAction SilentlyContinue)) {
                New-Item $key -Force | Out-Null
                New-ItemProperty $key -Name ForcedPhysicalSectorSizeInBytes -PropertyType MultiString -Value '* 4095' -Force | Out-Null
                Stop-With 'This laptop''s disk needed one setting for SQL Server, and it is now done. RESTART the laptop and run Install-SMS again.'
            }
        }
        $exe = Join-Path $PSScriptRoot $item.file
        $temp = $null
        if (-not (Test-Path $exe)) {
            if ("$($item.download)" -notlike 'https://*') { Stop-With "The file $($item.file) is missing. Copy the whole SMS-Setup folder again." }
            $temp = $exe = Join-Path $env:TEMP (Split-Path $item.file -Leaf)
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Write-Host "Downloading $($item.name)..."
            Invoke-WebRequest $item.download -OutFile $exe -UseBasicParsing
        }
        if ($item.sha256 -and (Get-FileHash $exe -Algorithm SHA256).Hash -ne $item.sha256) {
            if ($temp) { Remove-Item $temp }
            Stop-With "The file for $($item.name) is damaged, or is not the version written in setup.json."
        }
        Write-Host "Installing $($item.name) $($item.version). This can take 10 to 30 minutes. Do not close this window."
        $p = Start-Process $exe $item.arguments -Wait -PassThru
        if ($p.ExitCode -notin 0, 3010) { Stop-With "$($item.name) was not installed (code $($p.ExitCode)). For SQL Server, send us the newest Summary.txt under C:\Program Files\Microsoft SQL Server\160\Setup Bootstrap\Log." }
        if (-not (Get-Service $item.installedWhenServiceExists -ErrorAction SilentlyContinue)) { Stop-With "$($item.name) finished but is not on this computer. Call us." }
        if ($temp) { Remove-Item $temp -ErrorAction SilentlyContinue }
    }
    Start-Service 'MSSQL$SQLEXPRESS'
    if ((Invoke-Sql "SELECT IS_SRVROLEMEMBER('sysadmin')") -ne 1) { Stop-With 'This Windows user may not manage the SQL Server that is already on this computer. Call us.' }

    # 2. Files
    Say '2 of 5  Copying SMS'
    'App', 'Logs', 'Backup', 'Support', 'App\wwwroot\uploads' | ForEach-Object { New-Item -ItemType Directory -Force "$Root\$_" | Out-Null }
    if (-not $firstTime) {
        Write-Host 'Making a backup before the update...'
        & "$PSHOME\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$Root\Backup-SMS.ps1"
        if ($LASTEXITCODE -ne 0) { Stop-With 'The backup before the update failed, so nothing was changed. Send us C:\SMS\Logs\backup.log.' }
    }
    Stop-Sms
    robocopy "$PSScriptRoot\App" $App /MIR /XD "$App\wwwroot\uploads" /XF appsettings.Production.json /R:3 /W:3 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Stop-With 'The files could not be copied.' }
    'Run-SMS.cmd', 'Backup-SMS.ps1', 'Backup-To-USB.cmd', 'Backup-To-USB.ps1', 'SMS-Licence.exe' | ForEach-Object { Copy-Item "$PSScriptRoot\$_" $Root -Force }
    # Everyone may read the program; only administrators, SMS and SQL Server reach settings, backups and logs.
    # S-1-5-32-544 Administrators, S-1-5-18 SYSTEM, S-1-5-19 LOCAL SERVICE (runs SMS), S-1-5-32-545 Users
    icacls $Root /inheritance:r /grant '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' '*S-1-5-19:(OI)(CI)RX' '*S-1-5-32-545:(OI)(CI)RX' | Out-Null
    icacls "$App\wwwroot\uploads" /grant '*S-1-5-19:(OI)(CI)M' | Out-Null
    icacls "$Root\Logs" /inheritance:r /grant '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' '*S-1-5-19:(OI)(CI)M' | Out-Null
    icacls "$Root\Backup" /inheritance:r /grant '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' '*S-1-5-19:(OI)(CI)M' 'NT SERVICE\MSSQL$SQLEXPRESS:(OI)(CI)M' | Out-Null
    icacls "$Root\Support" /inheritance:r /grant '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' | Out-Null

    if (-not (Test-Path $SettingsFile)) {
        if ((Invoke-Sql "SELECT CASE WHEN DB_ID('$Database') IS NULL THEN 0 ELSE 1 END") -eq 1) {
            Stop-With "A database named $Database is already here but its settings file is missing. Do not continue: call us, so that its data is not lost."
        }
        $settings = [ordered]@{
            Urls = $Url
            AppSettings = [ordered]@{ Secret = New-Secret; AesEncryptionKey = New-Secret; BaseUrl = $Url }
            Data = @{ mainOrg = "Server=.\SQLEXPRESS;Database=$Database;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True" }
            Install = @{ AdminPassword = 'Aa1!' + (New-Secret 18) }
        }
        [IO.File]::WriteAllText($SettingsFile, ($settings | ConvertTo-Json -Depth 5))
    }
    icacls $SettingsFile /inheritance:r /grant '*S-1-5-32-544:F' '*S-1-5-18:F' '*S-1-5-19:R' | Out-Null

    # 3. Database
    Say '3 of 5  Preparing the database'
    [void](Invoke-Sql "IF DB_ID(N'$Database') IS NULL CREATE DATABASE [$Database]; ALTER DATABASE [$Database] SET AUTO_CLOSE OFF; ALTER DATABASE [$Database] SET RECOVERY SIMPLE;")
    $svc = (New-Object Security.Principal.SecurityIdentifier 'S-1-5-19').Translate([Security.Principal.NTAccount]).Value
    [void](Invoke-Sql "IF SUSER_ID(N'$svc') IS NULL CREATE LOGIN [$svc] FROM WINDOWS;")
    [void](Invoke-Sql "IF USER_ID(N'$svc') IS NULL CREATE USER [$svc] FOR LOGIN [$svc]; ALTER ROLE [db_owner] ADD MEMBER [$svc];" $Database)

    # 4. Start SMS now and at every start of Windows
    Say '4 of 5  Starting SMS. The first start creates all the tables and can take 10 minutes.'
    $who = New-ScheduledTaskPrincipal -UserId 'S-1-5-19' -LogonType ServiceAccount
    $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) -Priority 4
    Register-ScheduledTask -TaskName $Task -Force -Principal $who -Settings $set -Trigger (New-ScheduledTaskTrigger -AtStartup) `
        -Action (New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\cmd.exe" -Argument "/c `"$Root\Run-SMS.cmd`"") | Out-Null
    $set2 = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable
    Register-ScheduledTask -TaskName $BackupTask -Force -Principal $who -Settings $set2 -Trigger (New-ScheduledTaskTrigger -Daily -At '10:00 PM') `
        -Action (New-ScheduledTaskAction -Execute "$PSHOME\powershell.exe" -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$Root\Backup-SMS.ps1`"") | Out-Null
    Start-ScheduledTask -TaskName $Task
    Wait-Sms 20

    # 5. The pharmacy and its owner
    Say '5 of 5  Setting up the pharmacy'
    if ($firstTime) {
        $settings = Get-Content $SettingsFile -Raw | ConvertFrom-Json
        $adminPassword = $settings.Install.AdminPassword
        $platform = Invoke-Api 'auth/login' @{ email = 'admin@sms.local'; password = $adminPassword }
        $token = $platform.result.accessToken
        $have = Invoke-RestMethod "$Url/api/system/organizations?pageSize=100" -Headers @{ Authorization = "Bearer $token" } -TimeoutSec 60
        if (($have | ConvertTo-Json -Depth 8) -match ('"orgCode":\s*"' + [regex]::Escape($plan.tenant.code) + '"')) {
            Write-Host 'The pharmacy was already created by an earlier try.'
            $signedIn = $null
            try { $signedIn = Invoke-Api 'auth/login' @{ email = $OwnerEmail; password = $OwnerPassword } } catch { }
            if (-not $signedIn) { Stop-With 'The pharmacy exists but its owner cannot sign in. Call us: we send a new invitation from the platform login.' }
        } else {
            $org = Invoke-Api 'system/organizations' @{
                orgCode = $plan.tenant.code; orgName = $PharmacyName; plan = $plan.tenant.plan; countryCode = $plan.tenant.countryCode
                industryType = $plan.tenant.industryType; timeZone = $plan.tenant.timeZone; contactPhone = $plan.tenant.phone; address = $plan.tenant.address
                contactEmail = $OwnerEmail; adminFirstName = $OwnerFirstName; adminLastName = $OwnerLastName; adminEmail = $OwnerEmail
            } $token
            $link = $org.result.invitation.inviteLink
            if (-not $link) { Stop-With 'The pharmacy was created but SMS gave no link for the owner login. Call us.' }
            [void](Invoke-Api 'auth/accept-invite' @{ token = ($link -split 'token=')[1]; newPassword = $OwnerPassword })
            [void](Invoke-Api 'auth/login' @{ email = $OwnerEmail; password = $OwnerPassword })
        }
        # The platform login is for the SMS team. Its password is unique to this computer; only administrators can open this file.
        [IO.File]::WriteAllText("$Root\Support\platform-login.txt", "SMS platform login (for the SMS team only)`r`nEmail: admin@sms.local`r`nPassword: $adminPassword`r`n")
        $settings.PSObject.Properties.Remove('Install')
        [IO.File]::WriteAllText($SettingsFile, ($settings | ConvertTo-Json -Depth 5))
        [IO.File]::WriteAllText($DoneFile, "Installed $(Get-Date -Format s) for $PharmacyName`r`n")
    } else { Write-Host 'Already set up; nothing to change.' }

    $desktop = [Environment]::GetFolderPath('CommonDesktopDirectory')
    [IO.File]::WriteAllText("$desktop\SMS Pharmacy.url", "[InternetShortcut]`r`nURL=$Url`r`n")
    $sh = (New-Object -ComObject WScript.Shell).CreateShortcut("$desktop\SMS Backup to USB.lnk")
    $sh.TargetPath = "$Root\Backup-To-USB.cmd"; $sh.Save()
    $sh = (New-Object -ComObject WScript.Shell).CreateShortcut("$desktop\SMS Licence.lnk")
    $sh.TargetPath = "$Root\SMS-Licence.exe"; $sh.Save()

    Write-Host ''
    Write-Host 'SUCCESS. SMS Pharmacy is ready.' -ForegroundColor Green
    Write-Host 'Next: open "SMS Licence" on the Desktop, write the pharmacy name, copy the text and send it to us.'
    Write-Host 'Load the licence file we send back. Then open "SMS Pharmacy" and sign in with the owner email and password.'
    if (-not $Unattended) { if ($firstTime) { Start-Process "$Root\SMS-Licence.exe" } else { Start-Process $Url } }
    exit 0
} catch {
    Write-Host ''
    Write-Host ($_.Exception.Message -replace '^STOP: ', '') -ForegroundColor Red
    if ($_.Exception.Message -notlike 'STOP:*') { Write-Host "(line $($_.InvocationInfo.ScriptLineNumber))" }
    Write-Host 'The installation is NOT complete. Take a photo of this window and send it to SMS support.' -ForegroundColor Red
    exit 1
}
