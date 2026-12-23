<#
  SMS Licence Maker - for OUR computer only. Never give it, or the key it makes, to a pharmacy.
  It makes a licence for one pharmacy on one computer until one date.

  The secret key is made here on first use, locked to this Windows user, and never leaves this computer except as a
  password-protected backup file. Whoever has the key can make licences; without it no licence can be renewed.

  Without -Action it opens a window. The actions are for scripts and for the package test.
#>
param(
    [ValidateSet('', 'CreateKey', 'Issue', 'Functions', 'Picture')][string]$Action = '',
    [string]$Pharmacy, [string]$ComputerCode, [string]$Expires, [string]$OutFile,
    [string]$Folder = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'SMS Licences')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$KeyFile = Join-Path $Folder 'secret-key.dat'
$PublicFile = Join-Path $Folder 'licence-public-key.xml'
$ListFile = Join-Path $Folder 'licences.csv'
$Alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'

function Get-Bytes([int]$n) { $b = New-Object byte[] $n; $r = [Security.Cryptography.RandomNumberGenerator]::Create(); $r.GetBytes($b); $r.Dispose(); , $b }

# --- the key ---
function New-Key {
    if (Test-Path $KeyFile) { throw 'There is already a key on this computer. A second key would make every licence given so far useless.' }
    New-Item -ItemType Directory -Force $Folder | Out-Null
    $rsa = New-Object Security.Cryptography.RSACng 3072
    Save-Key $rsa.ToXmlString($true)
    $rsa.Dispose()
}
function Save-Key([string]$xml) {
    New-Item -ItemType Directory -Force $Folder | Out-Null
    $locked = [Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes($xml), $null, 'CurrentUser')
    [IO.File]::WriteAllBytes($KeyFile, $locked)
    $rsa = New-Object Security.Cryptography.RSACng; $rsa.FromXmlString($xml)
    [IO.File]::WriteAllText($PublicFile, $rsa.ToXmlString($false)); $rsa.Dispose()
}
function Get-KeyXml {
    if (-not (Test-Path $KeyFile)) { throw 'There is no key yet. Make one first.' }
    try { [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($KeyFile), $null, 'CurrentUser')) }
    catch { throw 'The key on this computer belongs to another Windows user. Use "Restore key" with your backup file.' }
}
function Get-BackupKeys([string]$password, [byte[]]$salt) {
    $d = New-Object Security.Cryptography.Rfc2898DeriveBytes $password, $salt, 300000, ([Security.Cryptography.HashAlgorithmName]::SHA256)
    $k = $d.GetBytes(64); $d.Dispose(); , $k
}
function Export-Key([string]$file, [string]$password) {
    if ($password.Length -lt 10) { throw 'Use a password of at least 10 characters.' }
    $salt = Get-Bytes 16; $k = Get-BackupKeys $password $salt
    $aes = [Security.Cryptography.Aes]::Create(); $aes.Key = [byte[]]$k[0..31]; $aes.GenerateIV()
    $plain = [Text.Encoding]::UTF8.GetBytes((Get-KeyXml))
    $body = [byte[]]($salt + $aes.IV + $aes.CreateEncryptor().TransformFinalBlock($plain, 0, $plain.Length))
    $mac = (New-Object Security.Cryptography.HMACSHA256 (, [byte[]]$k[32..63])).ComputeHash($body)
    [IO.File]::WriteAllBytes($file, [byte[]]($mac + $body))
}
function Import-Key([string]$file, [string]$password) {
    if (Test-Path $KeyFile) { throw 'There is already a key on this computer.' }
    $all = [IO.File]::ReadAllBytes($file)
    if ($all.Length -lt 100) { throw 'This is not a key backup file.' }
    $mac = $all[0..31]; $body = [byte[]]$all[32..($all.Length - 1)]
    $k = Get-BackupKeys $password ([byte[]]$body[0..15])
    $real = (New-Object Security.Cryptography.HMACSHA256 (, [byte[]]$k[32..63])).ComputeHash($body)
    if (Compare-Object $mac $real -SyncWindow 0) { throw 'The password is wrong, or the file is damaged.' }
    $aes = [Security.Cryptography.Aes]::Create(); $aes.Key = [byte[]]$k[0..31]; $aes.IV = [byte[]]$body[16..31]
    Save-Key ([Text.Encoding]::UTF8.GetString($aes.CreateDecryptor().TransformFinalBlock($body, 32, $body.Length - 32)))
}

# --- the computer code (the same format as src/SMS.Shared/Licensing/ComputerCode.cs) ---
function Read-ComputerCode([string]$text) {
    $clean = ($text.ToUpperInvariant() -replace '[^A-Z0-9]', '')
    if ($clean.Length -ne 56 -or $clean -match '[^A-Z2-7]') { throw 'The computer code is not complete. It has 56 letters and numbers. Ask the pharmacy to copy it again.' }
    $bytes = New-Object 'System.Collections.Generic.List[byte]'; $buffer = 0; $bits = 0
    foreach ($c in $clean.ToCharArray()) {
        $buffer = ($buffer -shl 5) -bor $Alphabet.IndexOf($c); $bits += 5
        if ($bits -ge 8) { $bytes.Add([byte](($buffer -shr ($bits - 8)) -band 255)); $bits -= 8 }
        $buffer = $buffer -band ((1 -shl $bits) - 1)
    }
    $body = $bytes.GetRange(0, 33).ToArray()
    $sum = [Security.Cryptography.SHA256]::Create().ComputeHash($body)
    if ($body[0] -ne 1 -or $sum[0] -ne $bytes[33] -or $sum[1] -ne $bytes[34]) { throw 'The computer code has a mistake in it. Ask the pharmacy to copy it again, not type it.' }
    $known = 0
    for ($i = 0; $i -lt 4; $i++) { if ($body[(1 + $i * 8)..(8 + $i * 8)] | Where-Object { $_ -ne 0 }) { $known++ } }
    if ($known -lt 2) { throw 'This computer does not report enough about itself to lock a licence to it. Use another computer.' }
    [pscustomobject]@{ Text = (($clean -split '(.{7})' | Where-Object { $_ }) -join '-'); Known = $known }
}

# --- licences ---
function Get-Licences { if (Test-Path $ListFile) { @(Import-Csv $ListFile -Encoding UTF8) } else { @() } }
function New-Licence([string]$pharmacy, [string]$code, [datetime]$expires, [string]$file) {
    $pharmacy = $pharmacy.Trim()
    if (-not $pharmacy) { throw 'Write the pharmacy name.' }
    $computer = Read-ComputerCode $code
    $id = [guid]::NewGuid().ToString('N')
    $data = [ordered]@{ id = $id; pharmacy = $pharmacy; issued = (Get-Date).ToString('yyyy-MM-dd'); expires = $expires.ToString('yyyy-MM-dd'); computer = $computer.Text }
    $payload = [Text.Encoding]::UTF8.GetBytes(($data | ConvertTo-Json -Compress))
    $rsa = New-Object Security.Cryptography.RSACng; $rsa.FromXmlString((Get-KeyXml))
    $signature = $rsa.SignData($payload, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1); $rsa.Dispose()
    [IO.File]::WriteAllText($file, [Convert]::ToBase64String($payload) + '.' + [Convert]::ToBase64String($signature))
    [pscustomobject]@{ Pharmacy = $pharmacy; Issued = $data.issued; Expires = $data.expires; Computer = $computer.Text; Id = $id } |
        Export-Csv $ListFile -Append -NoTypeInformation -Encoding UTF8
}

if ($Action -eq 'CreateKey') { New-Key; Write-Host "Public key: $PublicFile"; exit 0 }
if ($Action -eq 'Issue') { New-Licence $Pharmacy $ComputerCode ([datetime]::ParseExact($Expires, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)) $OutFile; exit 0 }

if ($Action -eq 'Functions') { return }

# --- the window ---
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$form = New-Object Windows.Forms.Form -Property @{ Text = 'SMS Licence Maker'; ClientSize = '640,560'; StartPosition = 'CenterScreen'; FormBorderStyle = 'FixedSingle'; MaximizeBox = $false; Font = (New-Object Drawing.Font 'Segoe UI', 10) }
function Add-Control($type, $x, $y, $w, $h, $text) {
    $c = New-Object "Windows.Forms.$type"; $c.Left = $x; $c.Top = $y; $c.Width = $w; $c.Height = $h; $c.Text = $text; $form.Controls.Add($c); $c
}
function Show-Info($text) { [void][Windows.Forms.MessageBox]::Show($form, $text, 'SMS Licence Maker', 'OK', 'Information') }
function Confirm-Yes($text) { [Windows.Forms.MessageBox]::Show($form, $text, 'SMS Licence Maker', 'YesNo', 'Warning', 'Button2') -eq 'Yes' }
function Invoke-Safely([scriptblock]$do) { try { & $do } catch { [void][Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, 'SMS Licence Maker', 'OK', 'Error') } }
function Read-Password($title, [bool]$twice) {
    $d = New-Object Windows.Forms.Form -Property @{ Text = $title; ClientSize = '380,170'; StartPosition = 'CenterParent'; FormBorderStyle = 'FixedDialog'; MaximizeBox = $false; MinimizeBox = $false; Font = $form.Font }
    $l = New-Object Windows.Forms.Label -Property @{ Left = 16; Top = 12; Width = 350; Text = $(if ($twice) { 'Password (10 or more characters), twice:' } else { 'Password of the backup file:' }) }
    $a = New-Object Windows.Forms.TextBox -Property @{ Left = 16; Top = 40; Width = 345; UseSystemPasswordChar = $true }
    $b = New-Object Windows.Forms.TextBox -Property @{ Left = 16; Top = 74; Width = 345; UseSystemPasswordChar = $true; Visible = $twice }
    $ok = New-Object Windows.Forms.Button -Property @{ Left = 261; Top = 118; Width = 100; Height = 32; Text = 'OK'; DialogResult = 'OK' }
    $d.Controls.AddRange(@($l, $a, $b, $ok)); $d.AcceptButton = $ok
    if ($d.ShowDialog($form) -ne 'OK') { return $null }
    if ($twice -and $a.Text -cne $b.Text) { throw 'The two passwords are different.' }
    $a.Text
}
function Save-Backup {
    $s = New-Object Windows.Forms.SaveFileDialog -Property @{ Title = 'Save the key backup on a USB'; FileName = 'SMS-key-backup.smskey'; Filter = 'SMS key backup|*.smskey' }
    if ($s.ShowDialog($form) -ne 'OK') { return $false }
    $p = Read-Password 'Password for the backup' $true
    if ($null -eq $p) { return $false }
    Export-Key $s.FileName $p
    Show-Info "The backup is saved. Keep the USB in a safe place and remember the password.`n`nWithout this key you cannot renew any licence."
    $true
}
function Update-Screen {
    $has = Test-Path $KeyFile
    $newKey.Enabled = -not $has; $restore.Enabled = -not $has; $backup.Enabled = $has; $copyPublic.Enabled = $has; $make.Enabled = $has
    $list.Items.Clear()
    foreach ($r in (Get-Licences | Sort-Object Expires)) {
        $i = $list.Items.Add($r.Pharmacy); [void]$i.SubItems.Add($r.Expires); [void]$i.SubItems.Add($r.Issued); [void]$i.SubItems.Add($r.Computer.Substring(0, 15) + '...')
        if ([datetime]$r.Expires -lt (Get-Date).AddDays(30)) { $i.ForeColor = 'Firebrick' }
    }
}

[void](Add-Control Label 20 18 600 22 '1. Pharmacy name')
$name = Add-Control TextBox 20 42 600 28 ''
[void](Add-Control Label 20 78 600 22 '2. Computer code (the pharmacy sends it to you)')
$code = Add-Control TextBox 20 102 600 28 ''
[void](Add-Control Label 20 138 300 22 '3. The licence ends on')
$until = Add-Control DateTimePicker 20 162 200 28 ''
$until.Format = 'Custom'; $until.CustomFormat = 'dd MMM yyyy';
# Set when the window is made: a date set before that is not shown.
$form.Add_Load({ $until.MinDate = [datetime]::Today; $until.Value = [datetime]::Today.AddYears(1) })
$make = Add-Control Button 420 156 200 38 'Make the licence'
[void](Add-Control Label 20 210 600 22 'Licences you have made (red: ended, or ends within 30 days)')
$list = Add-Control ListView 20 234 600 220 ''
$list.View = 'Details'; $list.FullRowSelect = $true
'Pharmacy', 'Ends', 'Made', 'Computer' | ForEach-Object { [void]$list.Columns.Add($_) }
$list.Columns[0].Width = 230; $list.Columns[1].Width = 95; $list.Columns[2].Width = 95; $list.Columns[3].Width = 155
[void](Add-Control Label 20 468 600 22 'Your secret key')
$newKey = Add-Control Button 20 494 140 36 'Make my key'
$backup = Add-Control Button 170 494 140 36 'Back up key'
$restore = Add-Control Button 320 494 140 36 'Restore key'
$copyPublic = Add-Control Button 470 494 150 36 'Copy public key'

$newKey.Add_Click({ Invoke-Safely {
    New-Key; Update-Screen
    Show-Info 'Your key is ready. Now save a backup of it on a USB.'
    if (-not (Save-Backup)) { Show-Info 'No backup was saved. Click "Back up key" before you make the first licence.' }
} })
$backup.Add_Click({ Invoke-Safely { [void](Save-Backup) } })
$restore.Add_Click({ Invoke-Safely {
    $o = New-Object Windows.Forms.OpenFileDialog -Property @{ Filter = 'SMS key backup|*.smskey' }
    if ($o.ShowDialog($form) -eq 'OK') { $p = Read-Password 'Password of the backup' $false; if ($null -ne $p) { Import-Key $o.FileName $p; Update-Screen; Show-Info 'Your key is back.' } }
} })
$copyPublic.Add_Click({ Invoke-Safely { [Windows.Forms.Clipboard]::SetText([IO.File]::ReadAllText($PublicFile)); Show-Info 'The public key is copied. It is safe to share: it can check licences but not make them.' } })
$make.Add_Click({ Invoke-Safely {
    $c = Read-ComputerCode $code.Text
    if ($until.Value.Date -lt [datetime]::Today.AddDays(28) -and -not (Confirm-Yes "This licence ends on $($until.Value.ToString('dd MMM yyyy')), in $(($until.Value.Date - [datetime]::Today).Days) day(s).`n`nIs that right?")) { return }
    $before = Get-Licences
    $sameComputer = @($before | Where-Object { $_.Computer -eq $c.Text -and $_.Pharmacy -ne $name.Text.Trim() })
    $samePharmacy = @($before | Where-Object { $_.Pharmacy -eq $name.Text.Trim() -and $_.Computer -ne $c.Text })
    if ($sameComputer -and -not (Confirm-Yes "This computer already has a licence for $($sameComputer[-1].Pharmacy).`n`nMake one for $($name.Text.Trim()) anyway?")) { return }
    if ($samePharmacy -and -not (Confirm-Yes "$($name.Text.Trim()) already has a licence on ANOTHER computer, until $($samePharmacy[-1].Expires). It keeps working there until that date.`n`nMake a second one for this computer?")) { return }
    $s = New-Object Windows.Forms.SaveFileDialog -Property @{ InitialDirectory = $Folder; Filter = 'SMS licence|*.lic'; FileName = (($name.Text.Trim() -replace '[\\/:*?"<>|]', '') + ' ' + $until.Value.ToString('yyyy-MM-dd') + '.lic') }
    if ($s.ShowDialog($form) -ne 'OK') { return }
    New-Licence $name.Text $code.Text $until.Value $s.FileName
    $name.Text = ''; $code.Text = ''; Update-Screen
    Show-Info "The licence is saved. Send this file to the pharmacy:`n$($s.FileName)"
} })
Update-Screen
if ($Action -eq 'Picture') {
    $form.Show(); [Windows.Forms.Application]::DoEvents()
    if ($until.Value.Date -ne [datetime]::Today.AddYears(1)) { throw 'The window does not start one year ahead.' }
    $bmp = New-Object Drawing.Bitmap $form.Width, $form.Height
    $form.DrawToBitmap($bmp, (New-Object Drawing.Rectangle 0, 0, $form.Width, $form.Height)); $bmp.Save($OutFile); $form.Close(); exit 0
}
[void]$form.ShowDialog()
