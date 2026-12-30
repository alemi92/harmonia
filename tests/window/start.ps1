# Starts everything with the one command on Windows, waits until all is well, then kills the starter and checks that nothing runs on unwatched.
param([string]$Program, [string]$Folder)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Folder | Out-Null; $out = (Resolve-Path $Folder).Path; $site = Join-Path ([IO.Path]::GetTempPath()) ('harmonia-' + [guid]::NewGuid())
$p = Start-Process (Resolve-Path $Program).Path -ArgumentList 'water-power', '--site', $site, '--no-window', '--speed', '20' -PassThru -RedirectStandardOutput "$out/start.log" -RedirectStandardError "$out/start-errors.log"; $null = $p.Handle
function Ours { @(Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like "*$site*" -and $_.ProcessId -ne $PID }) }
function Fail($why) { Write-Host "::error::$why"; Get-Content "$out/start.log", "$out/start-errors.log" -ErrorAction SilentlyContinue; Get-Content "$site/ScadaServer/Log/*.log", "$site/ScadaComm/Log/*.log" -ErrorAction SilentlyContinue | Select-Object -Last 60; Ours | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }; exit 1 }
$good = $false
for ($i = 0; $i -lt 120; $i++) { if ($p.HasExited) { Fail "It stopped by itself with code $($p.ExitCode)." }; if ((Test-Path "$site/status.json") -and (Get-Content "$site/status.json" -Raw -ErrorAction SilentlyContinue) -match '"health":"Good"') { $good = $true; break }; Start-Sleep 1 }
if (-not $good) { Fail 'It never said that all is well.' }
$n = (Ours).Count; if ($n -lt 4) { Fail "Only $n programs run, and it should be the starter, the server, the link and the pretend controller." }
Stop-Process -Id $p.Id -Force
for ($i = 0; $i -lt 40; $i++) { if ((Ours).Count -eq 0) { break }; Start-Sleep 1 }
if ((Ours).Count -ne 0) { Fail 'The starter was killed, and something it had started still runs.' }
Write-Host "All was well with $n programs, and all stopped when the starter was killed."
