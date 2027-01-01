# Opens Harmonia.exe on a Windows computer without .NET, and uses it with a real mouse: an empty plant, a pump from the ribbon, both examples, and a real Rapid SCADA server.
# Then it spoils a file, and opens it again. It fails if anything isn't as it should be.
# Use: exe.ps1 <Harmonia.exe> <folder for the pictures>
param([string]$Program, [string]$Folder)
$ErrorActionPreference = 'Stop'; New-Item -ItemType Directory -Force $Folder | Out-Null; $out = (Resolve-Path $Folder).Path; $exe = (Resolve-Path $Program).Path; $mine = Join-Path $env:LOCALAPPDATA 'Harmonia'; $script:wrong = 0; $script:n = 0
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Hand {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint what, int x, int y, uint data, UIntPtr more);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr w, uint what, IntPtr a, IntPtr b);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
}
'@
$null = [Hand]::SetProcessDPIAware(); try { Set-DisplayResolution -Width 1920 -Height 1080 -Force } catch { Write-Host "The screen stays as it is: $_" }; Start-Sleep 2
function Picture($name) {
  $b = [System.Windows.Forms.SystemInformation]::VirtualScreen; $m = New-Object System.Drawing.Bitmap $b.Width, $b.Height; $g = [System.Drawing.Graphics]::FromImage($m)
  try { $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $m.Size); $script:n++; $m.Save("$out/$('{0:00}' -f $script:n)-$name.png") } finally { $g.Dispose(); $m.Dispose() }
}
function Check($what, $good, $why = '') { if ($good) { Write-Host "ok     $what" } else { Write-Host "::error::$what  $why"; $script:wrong++; Picture 'wrong' }; "$(if ($good) { 'ok' } else { 'WRONG' })`t$what`t$why" | Add-Content "$out/results.txt" }
# While a window changes, looking into it can fail. Then there's nothing to be seen this time, and the next look comes soon.
function Look($within, $how, $what) { try { , @($within.FindAll($how, $what)) } catch { , @() } }
function Until($what, $seconds) { $t = [Diagnostics.Stopwatch]::StartNew(); do { $r = & $what; if ($r) { return $r }; Start-Sleep -Milliseconds 120 } while ($t.Elapsed.TotalSeconds -lt $seconds); return $null }
$Auto = [System.Windows.Automation.AutomationElement]; $Reach = [System.Windows.Automation.TreeScope]; $All = [System.Windows.Automation.Condition]::TrueCondition; function Like($property, $value) { New-Object System.Windows.Automation.PropertyCondition $property, $value }
function Ours { @(Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($mine, 'OrdinalIgnoreCase') }) }
function Win($title, $seconds = 40) {
  # A question that belongs to a window hangs under that window, and not beside it.
  Until { foreach ($w in (Look ($Auto::RootElement) ($Reach::Children) $All)) { try { if ($w.Current.Name -like $title) { return $w }; if ($w.Current.Name -like '*Harmonia') { foreach ($q in (Look $w ($Reach::Children) (Like ($Auto::ControlTypeProperty) ([System.Windows.Automation.ControlType]::Window)))) { if ($q.Current.Name -like $title) { return $q } } } } catch { } } } $seconds
}
function Thing($within, $name, $seconds = 10) { Until { $f = (Look $within ($Reach::Descendants) (Like ($Auto::NameProperty) $name)) | Where-Object { try { -not $_.Current.IsOffscreen -and $_.Current.BoundingRectangle.Width -gt 0 } catch { $false } }; $f | Sort-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Text' } | Select-Object -First 1 } $seconds }
function Middle($thing) { $r = $thing.Current.BoundingRectangle; , @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)) }
function Click($at) { $null = [Hand]::SetCursorPos($at[0], $at[1]); Start-Sleep -Milliseconds 120; [Hand]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60; [Hand]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 350 }
function Press($within, $name) { $b = Thing $within $name; if (-not $b) { throw "There is no `"$name`" to press." }; Click (Middle $b) }
function Drag($from, $to) { $null = [Hand]::SetCursorPos($from[0], $from[1]); Start-Sleep -Milliseconds 120; [Hand]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); for ($k = 1; $k -le 20; $k++) { $null = [Hand]::SetCursorPos($from[0] + ($to[0] - $from[0]) * $k / 20, $from[1] + ($to[1] - $from[1]) * $k / 20); Start-Sleep -Milliseconds 20 }; if ($args.Count) { Picture $args[0] }; [Hand]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 400 }
function Says($within, $part, $seconds = 10) { [bool](Until { foreach ($t in (Look $within ($Reach::Descendants) (Like ($Auto::ControlTypeProperty) ([System.Windows.Automation.ControlType]::Text)))) { try { if ($t.Current.Name -like "*$part*") { return $true } } catch { } } } $seconds) }
function Words($within) { try { ((Look $within ($Reach::Descendants) (Like ($Auto::ControlTypeProperty) ([System.Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name }) -join ' / ' } catch { "$_" } }
function Shut { foreach ($p in Ours) { if ($p.Name -eq 'Harmonia.exe') { $q = Get-Process -Id $p.ProcessId -ErrorAction SilentlyContinue; if ($q -and $q.MainWindowHandle -ne 0) { $null = $q.CloseMainWindow() } } }; $ask = Win 'Save your changes?' 2; if ($ask) { Press $ask "Don't save" }; [bool](Until { -not (Ours | Where-Object Name -eq 'Harmonia.exe') } 15) }
function Open-It($arguments) { $p = if ($arguments) { Start-Process $exe -ArgumentList $arguments -PassThru } else { Start-Process $exe -PassThru }; $null = $p.Handle; $p }

try {
  Check 'This computer has no .NET' (-not (Get-Command dotnet -ErrorAction SilentlyContinue) -and -not (Test-Path 'C:\Program Files\dotnet\dotnet.exe') -and -not $env:DOTNET_ROOT)
  Check 'Nothing of Harmonia is here yet' (-not (Test-Path $mine))

  # In a folder of downloads anything may lie about, also a file with the name of one of Windows' own libraries. It must not be touched.
  foreach ($d in 'dwmapi.dll', 'bcrypt.dll', 'ncrypt.dll', 'version.dll', 'iphlpapi.dll', 'crypt32.dll') { Set-Content (Join-Path (Split-Path $exe) $d) 'This is no library.' }
  # The first time.
  $clock = [Diagnostics.Stopwatch]::StartNew(); $p = Open-It; $small = Win 'Harmonia is getting ready' 15; Check 'It says that it is getting ready' ([bool]$small); Start-Sleep -Milliseconds 300; Picture 'getting-ready'
  $w = Win '*New plant*Harmonia' 90; Check 'The window opens' ([bool]$w) "after $([int]$clock.Elapsed.TotalSeconds) s"; $first = $clock.Elapsed.TotalSeconds; if (-not $w) { throw 'No window.' }; $p.WaitForExit(10000) | Out-Null; Check 'The opener is gone, without a fault' ($p.HasExited -and $p.ExitCode -eq 0) "code $($p.ExitCode)"; Start-Sleep 2; Picture 'empty'
  Check 'It opens on an empty plant' (Says $w 'Drag equipment here')
  # A pump from the ribbon.
  $r = $w.Current.BoundingRectangle; $sheet = @([int]($r.X + $r.Width * 0.4), [int]($r.Y + $r.Height * 0.6)); Drag (Middle (Thing $w 'Pump')) $sheet 'dragging'; Check 'A pump can be dragged onto it' (-not (Says $w 'Drag equipment here' 1)); Picture 'pump'
  foreach ($tab in 'File', 'Logic', 'Alarms', 'Historian', 'Devices', 'Examples') { Press $w $tab; Start-Sleep -Milliseconds 400; Picture "tab-$($tab.ToLower())" }
  Press $w 'Water and power'; $ask = Win 'Save your changes?' 5; Check 'It asks before it lets go of a change' ([bool]$ask); if ($ask) { Press $ask "Don't save" }; $w = Win 'Water and power*Harmonia' 10; Check 'The water and power plant opens' ([bool]$w); Start-Sleep 5; Picture 'water-and-power'
  Press $w 'Examples'; Press $w 'Leach tank'; $w = Win 'Leach tank*Harmonia' 10; Check 'The leach tank opens' ([bool]$w); Start-Sleep 3; Picture 'leach-tank'
  # The same plant in a real Rapid SCADA server, started with two clicks.
  Press $w 'Devices'; Press $w 'Start server'; $form = Win 'Start a Rapid SCADA server' 10; Check 'The form for a server opens' ([bool]$form); Picture 'start-server'; Press $form 'Start'; Check 'The plant runs in Rapid SCADA on this computer' (Says $w 'signed in as admin' 120) (Words $w); Start-Sleep 5; Picture 'on-rapid-scada'; Write-Host "       $((Ours).Count) programs run"
  $running = (Ours | Where-Object Name -eq 'dotnet.exe').Count; Check 'The server, the link and the pretend controller all run with the .NET that came along' ($running -ge 3) "$running"
  Check 'The window closes' (Shut); Start-Sleep 3; Check 'The plant goes on without the window' ((Ours | Where-Object Name -eq 'dotnet.exe').Count -eq $running); Picture 'the-console'
  $starter = Ours | Where-Object Name -eq 'Harmonia.Start.exe'; $console = Until { Get-Process | Where-Object { $_.MainWindowTitle -like '*runs in Rapid SCADA*' } | Select-Object -First 1 } 5; if ($console) { $null = $console.CloseMainWindow() } elseif ($starter) { Write-Host 'The console has no window of its own here.'; Stop-Process -Id $starter.ProcessId -Force }
  Check 'Closing its console stops everything' ([bool](Until { (Ours).Count -eq 0 } 30)) ((Ours | ForEach-Object Name) -join ', '); $log = Get-ChildItem "$mine/sites/*/starter.log" | Select-Object -First 1; if ($console) { Check '  in good order' ((Get-Content $log -Raw) -match 'Stopping') (Get-Content $log -Tail 3 | Out-String) }

  # Again, with a diagram that is dropped on it.
  Copy-Item "$mine/sites/Leach tank/from-the-window.json" "$env:TEMP/my own plant.json"; $clock.Restart(); $p = Open-It "`"$env:TEMP\my own plant.json`""; $w = Win 'Leach tank*Harmonia' 40; Check 'The next time it opens at once, with the diagram that was dropped on it' ([bool]$w -and $clock.Elapsed.TotalSeconds -lt 20) "$($clock.Elapsed.TotalSeconds) s"; $second = $clock.Elapsed.TotalSeconds; $null = Shut
  # A file that a failing disk or a virus scanner has spoilt.
  $home1 = (Get-ChildItem "$mine/program" -Directory)[0].FullName; $bad = Join-Path $home1 'programs/window/Avalonia.Base.dll'; $was = (Get-FileHash $bad).Hash; [IO.File]::WriteAllBytes($bad, (New-Object byte[] (Get-Item $bad).Length)); Remove-Item "$home1/programs/window/Harmonia.Canvas.dll"
  $p = Open-It; $w = Win '*New plant*Harmonia' 60; Check 'With one file spoilt and another gone it puts itself right, and opens' ([bool]$w -and (Get-FileHash $bad).Hash -eq $was); Picture 'put-right'; $null = Shut
  Check 'Nothing was written down as an error' (-not (Test-Path "$mine/errors.txt")) (Get-Content "$mine/errors.txt" -Raw -ErrorAction SilentlyContinue)
  "First time {0:n1} s, after that {1:n1} s, on {2}. It takes {3:n0} MB there." -f $first, $second, (Get-CimInstance Win32_OperatingSystem).Caption, ((Get-ChildItem "$mine/program" -Recurse -File | Measure-Object Length -Sum).Sum / 1MB) | Tee-Object "$out/window.txt" | ForEach-Object { Write-Host "::notice::$_" }
} catch { Write-Host "::error::$_ $($_.InvocationInfo.PositionMessage)"; $script:wrong++; try { Picture 'stopped' } catch { } }
finally { Ours | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } }
Copy-Item "$mine/errors.txt", "$mine/sites/*/starter.log" $out -ErrorAction SilentlyContinue
if ($script:wrong) { Write-Host "$($script:wrong) things are wrong."; exit 1 }; Write-Host 'All is well.'
