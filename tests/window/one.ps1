# Types the README's one command, as a person would on a new computer, and checks that the plant and the window come up and that the plant goes on without the window (Windows).
param([string]$Folder)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Folder | Out-Null; $out = (Resolve-Path $Folder).Path; $root = (Resolve-Path "$PSScriptRoot/../..").Path; $site = Join-Path $root 'site\water-power'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Picture($name) {
  $b = [System.Windows.Forms.SystemInformation]::VirtualScreen; $m = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $g = [System.Drawing.Graphics]::FromImage($m); $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $m.Size); $m.Save("$out/$name"); $g.Dispose(); $m.Dispose()
}
function Fail($why) { Write-Host "::error::$why"; try { Picture 'one-failed.png' } catch { }; Get-Content "$out/one.log", "$out/one-errors.log" -ErrorAction SilentlyContinue; exit 1 }
function Well { (Test-Path "$site/status.json") -and ((Get-Content "$site/status.json" -Raw -ErrorAction SilentlyContinue) -match '"health":"(Good|Trouble)"') }
$p = Start-Process dotnet -ArgumentList 'run', '--project', 'src/Harmonia.Start' -WorkingDirectory $root -PassThru -RedirectStandardOutput "$out/one.log" -RedirectStandardError "$out/one-errors.log"; $null = $p.Handle
for ($i = 0; $i -lt 420; $i++) { if ($p.HasExited) { Fail "It stopped by itself with code $($p.ExitCode)." }; if (Well) { break }; Start-Sleep 1 }
if (-not (Well)) { Fail "The one command didn't bring up the plant." }; Write-Host "ok     the README's one command builds it all and brings up the plant ($i s)"
$w = $null; for ($i = 0; $i -lt 80; $i++) { $w = Get-Process Harmonia -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1; if ($w) { break }; Start-Sleep -Milliseconds 500 }
if (-not $w) { Fail 'No window opened.' }; Start-Sleep 5; Picture 'one-command.png'; Write-Host 'ok     the window opens by itself'
# The form that asks for a name stands in front, so it goes first, then the window, each with Alt+F4 as a person would.
$keys = New-Object -ComObject WScript.Shell; for ($i = 0; $i -lt 6; $i++) { if ($w.HasExited) { break }; $null = $keys.AppActivate($w.Id); Start-Sleep -Milliseconds 500; $keys.SendKeys('%{F4}'); $null = $w.WaitForExit(4000) }
if (-not $w.HasExited) { Fail "The window didn't close." }
$before = (Get-Item "$site/status.json").LastWriteTimeUtc; Start-Sleep 12
if ($p.HasExited -or -not (Well) -or (Get-Item "$site/status.json").LastWriteTimeUtc -le $before) { Fail "The plant didn't go on without the window." }; Write-Host 'ok     with the window closed, the plant goes on'
Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*Harmonia.Start*' -and $_.ProcessId -ne $PID } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
