param([int]$SoakMinutes = 5)
$ErrorActionPreference = 'Stop'
function Shot($n) { Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $m = New-Object Drawing.Bitmap $b.Width, $b.Height; [Drawing.Graphics]::FromImage($m).CopyFromScreen(0, 0, 0, 0, $m.Size); $m.Save("$pwd\$n.png") }
function Must($what) { if ($LASTEXITCODE -ne 0) { throw "FAILED: $what" }; "OK: $what" }
New-Item -ItemType Directory -Force "$env:APPDATA\PhoneCamera" | Out-Null
Set-Content "$env:APPDATA\PhoneCamera\phones.txt" ("c1" * 16 + "`tTest phone")

# 1. install exactly like the user: run the downloaded file
$p = Start-Process .\PhoneCamera.exe -PassThru; if (-not $p.WaitForExit(60000)) { Shot stuck; throw 'installer hung' }
if ($p.ExitCode -ne 0) { throw "installer exit $($p.ExitCode)" }
Start-Sleep 4
$app = Get-Process PhoneCamera; "OK: installed, running from $($app.Path)"
Shot waiting
# 2. both 64-bit and 32-bit programs can create the camera
$t = "[Activator]::CreateInstance([Type]::GetTypeFromCLSID('7C1D5E0A-3B64-4F2E-9A57-61C0D8E4B7F3')) | Out-Null; [IntPtr]::Size"
powershell -NoProfile -Command $t; Must '64-bit'
& "$env:WINDIR\SysWOW64\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -Command $t; Must '32-bit'
# 3. Chrome and Edge, with a test card (checks colours, size and left/right)
$ph = Start-Process python -ArgumentList 'test\fake_phone.py 75 card' -PassThru -NoNewWindow; Start-Sleep 3
Shot connected
python test\browser.py card; Must 'Chrome and Edge show the right picture'
$ph.WaitForExit()
# 4. real pictures from the Android app, with the connection cut half way: the recording must not break
$ph = Start-Process python -ArgumentList 'test\fake_phone.py 28 frames.bin drop' -PassThru -NoNewWindow; Start-Sleep 2
$ErrorActionPreference = 'Continue'
ffmpeg -y -hide_banner -loglevel warning -rtbufsize 500M -f dshow -i video="Phone Camera" -t 20 -r 30 -c:v libx264 -preset ultrafast rec.mp4 2>&1 | ForEach-Object { "$_" }; Must 'recorded through a dropped connection'
ffprobe -v error -count_frames -show_entries stream=width,height,nb_read_frames,duration -of default=nw=1 rec.mp4
ffmpeg -y -loglevel error -ss 3 -i rec.mp4 -frames:v 1 r1.png; ffmpeg -y -loglevel error -ss 10 -i rec.mp4 -frames:v 1 r2.png; ffmpeg -y -loglevel error -ss 18 -i rec.mp4 -frames:v 1 r3.png
$ph.WaitForExit()
# 5. a long session with a program watching all the time
$app.Refresh(); $m0 = $app.PrivateMemorySize64 / 1MB; $c0 = $app.TotalProcessorTime.TotalSeconds; $s = $SoakMinutes * 60
$ph = Start-Process python -ArgumentList "test\fake_phone.py $($s + 10) frames.bin" -PassThru -NoNewWindow; Start-Sleep 3
ffmpeg -y -hide_banner -loglevel warning -rtbufsize 500M -f dshow -i video="Phone Camera" -t $s -vf "blackdetect=d=1,freezedetect=d=3" -f null - 2>&1 | ForEach-Object { "$_" }; Must "$SoakMinutes minute session"
$app.Refresh(); if ($app.HasExited) { throw 'the program closed' }
"memory MB: $([int]$m0) -> $([int]($app.PrivateMemorySize64 / 1MB)); cpu: $([int](100 * ($app.TotalProcessorTime.TotalSeconds - $c0) / $s))% of one core"
$ph.WaitForExit()
# 6. installing again over a running copy (that's what an update does)
$p = Start-Process .\PhoneCamera.exe -PassThru; $p.WaitForExit(60000) | Out-Null; Start-Sleep 3
if ($p.ExitCode -ne 0 -or -not (Get-Process PhoneCamera -ErrorAction SilentlyContinue)) { throw 'reinstall failed' }; 'OK: update over a running copy'
Get-Content "$env:APPDATA\PhoneCamera\log.txt"
exit 0
