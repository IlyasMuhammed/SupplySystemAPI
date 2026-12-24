# Daily backup (scheduled task "SMS Pharmacy backup"). Keeps the last 30 days in C:\SMS\Backup.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$log  = Join-Path $root 'Logs\backup.log'
try {
    $name = 'SMS_Pharmacy_' + (Get-Date -Format 'yyyy-MM-dd_HHmmss')
    $bak  = Join-Path $root "Backup\$name.bak"
    $c = New-Object System.Data.SqlClient.SqlConnection 'Server=.\SQLEXPRESS;Database=SMS_Pharmacy;Integrated Security=True'
    $c.Open()
    $q = $c.CreateCommand(); $q.CommandTimeout = 0
    $q.CommandText = "BACKUP DATABASE [SMS_Pharmacy] TO DISK = N'$bak' WITH INIT, CHECKSUM"
    [void]$q.ExecuteNonQuery()
    $c.Close()
    # Uploaded pictures and documents, and the settings: without its keys some stored details cannot be read back.
    $files = @((Join-Path $root 'App\appsettings.Production.json'))
    $uploads = Join-Path $root 'App\wwwroot\uploads'
    if (Get-ChildItem $uploads -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1) { $files += $uploads }
    Compress-Archive -Path $files -DestinationPath (Join-Path $root "Backup\$name-files.zip") -Force
    Get-ChildItem (Join-Path $root 'Backup') -File | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-30) } | Remove-Item -Force
    Add-Content $log "$(Get-Date -Format s) OK $name"
} catch {
    Add-Content $log "$(Get-Date -Format s) FAILED $($_.Exception.Message)"
    exit 1
}
