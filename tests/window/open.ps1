# Opens the built program on Windows, takes a picture, closes it, and fails if it dies, never shows its window, or doesn't close cleanly.
param([string]$Program, [string]$Folder)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Folder | Out-Null; $out = (Resolve-Path $Folder).Path
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Picture($name) {
  $b = [System.Windows.Forms.SystemInformation]::VirtualScreen; $m = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $g = [System.Drawing.Graphics]::FromImage($m); $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $m.Size); $m.Save("$out/$name"); $g.Dispose(); $m.Dispose()
}
function Fail($why) { Write-Host "::error::$why"; try { Picture 'failed.png' } catch { }; Get-Content "$out/program.log", "$out/program-errors.log" -ErrorAction SilentlyContinue; exit 1 }
$p = Start-Process (Resolve-Path $Program).Path -PassThru -RedirectStandardOutput "$out/program.log" -RedirectStandardError "$out/program-errors.log"; $null = $p.Handle
for ($i = 0; $i -lt 100; $i++) { $p.Refresh(); if ($p.HasExited) { Fail "The program stopped by itself with code $($p.ExitCode) before its window opened." }; if ($p.MainWindowHandle -ne 0) { break }; Start-Sleep -Milliseconds 300 }
if ($p.MainWindowHandle -eq 0) { Fail 'No window after 30 seconds.' }
Start-Sleep 5; $p.Refresh(); if ($p.HasExited) { Fail 'The window opened and then the program stopped.' }
Picture '00-opened.png'; "Title: $($p.MainWindowTitle)" | Out-File "$out/window.txt"
$null = $p.CloseMainWindow(); if (-not $p.WaitForExit(10000)) { Fail 'The program was still running 10 seconds after its window was closed.' }
if ($p.ExitCode -ne 0) { Fail "The program ended with code $($p.ExitCode)." }
if ((Get-Item "$out/program-errors.log").Length -gt 0) { Fail 'The program wrote something to its error output.' }
Write-Host 'Opened, stayed open, and closed cleanly.'
