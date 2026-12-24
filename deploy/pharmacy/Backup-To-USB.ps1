# Makes a fresh backup and copies it to the first USB drive found.
$usb = Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=2' | Where-Object { $_.Size } | Select-Object -First 1
if (-not $usb) { Write-Host 'No USB drive found. Plug it in and try again.' -ForegroundColor Red; exit 1 }
Write-Host 'Making the backup. Please wait...'
& "$PSHOME\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Backup-SMS.ps1')
if ($LASTEXITCODE -ne 0) { Write-Host 'The backup FAILED. Send us C:\SMS\Logs\backup.log.' -ForegroundColor Red; exit 1 }
$bak = Get-ChildItem (Join-Path $PSScriptRoot 'Backup\*.bak') | Sort-Object LastWriteTime | Select-Object -Last 1
$to = Join-Path $usb.DeviceID 'SMS-Backup'
try {
    New-Item -ItemType Directory -Force $to | Out-Null
    Copy-Item $bak.FullName, ($bak.FullName -replace '\.bak$', '-files.zip') $to -ErrorAction Stop
    Write-Host "DONE. The backup is on the USB, in $to. You can remove the USB now." -ForegroundColor Green
} catch { Write-Host "Copying to the USB FAILED: $($_.Exception.Message)" -ForegroundColor Red; exit 1 }
