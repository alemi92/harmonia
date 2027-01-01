# Makes Harmonia.exe: one file that opens on a Windows computer that has nothing installed.
# Use, on Windows, with the .NET 10 SDK and Visual Studio's C++ tools: pwsh tools/make-exe.ps1 [-Out folder]
param([string]$Out = 'out/exe')
$ErrorActionPreference = 'Stop'; $root = (Resolve-Path "$PSScriptRoot/..").Path; New-Item -ItemType Directory -Force $Out | Out-Null; $Out = (Resolve-Path $Out).Path
function Net { & dotnet @args; if ($LASTEXITCODE) { throw "dotnet $($args[0]) $($args[1]) ended with code $LASTEXITCODE." } }
$inside = Join-Path $Out 'inside'; if (Test-Path $inside) { Remove-Item -LiteralPath $inside -Recurse -Force }; New-Item -ItemType Directory $inside | Out-Null

# 1. The window, with machine code beside its own, so that it opens sooner. It looks for .NET in the folder that comes along, and nowhere else.
Net publish "$root/src/Harmonia.Desktop" -c Release -r win-x64 --self-contained false '-p:PublishReadyToRun=true' '-p:AppHostDotNetSearch=AppRelative' '-p:AppHostRelativeDotNet=../../dotnet' -o "$inside/programs/window"
# A hundred megabytes of notes for whoever repairs Skia stay behind. Our own small ones come along, because they put line numbers into errors.txt.
Get-ChildItem "$inside/programs/window" -Recurse -File -Filter *.pdb | Where-Object Name -notlike '*Harmonia*' | ForEach-Object { Remove-Item -LiteralPath $_.FullName }

# 2. The starter, and with it Rapid SCADA's server and communicator and the pretend controller.
Net build "$root/src/Harmonia.Start" -c Release '-p:NoPackages=true' --no-incremental
# Only a published program can be told where to look for .NET, so the .exe of the starter comes from there.
Net publish "$root/src/Harmonia.Start" -c Release '-p:NoPackages=true' '-p:AppHostDotNetSearch=AppRelative' '-p:AppHostRelativeDotNet=./dotnet' -o "$Out/starter"
$made = "$root/src/Harmonia.Start/bin/Release/net10.0"; Get-ChildItem $made -Recurse -File | ForEach-Object {
  $at = [IO.Path]::GetRelativePath($made, $_.FullName).Replace('\', '/')
  # The window comes from above. The starter runs the other programs through .NET itself, so they need no .exe.
  if ($at -like 'programs/window/*' -or $at -like 'programs/*.exe' -or ($at -like '*.pdb' -and $_.Name -notlike '*Harmonia*')) { return }
  $to = Join-Path $inside $at; New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null; Copy-Item -LiteralPath $_.FullName $to
}
Copy-Item "$Out/starter/Harmonia.Start.exe" "$inside/" -Force
foreach ($p in 'Harmonia.Start.exe', 'programs/window/Harmonia.exe') { if (-not ([Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes("$inside/$p")) -match '\.{1,2}[/\\](\.\.[/\\])?dotnet\0')) { throw "$p wouldn't find the .NET that comes along." } }

# 3. .NET itself, as Microsoft made it: only the part that runs programs.
$net = Split-Path (Get-Command dotnet).Source; $version = Get-ChildItem "$net/shared/Microsoft.NETCore.App" -Directory | Where-Object Name -like '10.0.*' | Sort-Object { [version]$_.Name } | Select-Object -Last 1 -ExpandProperty Name; if (-not $version) { throw 'There is no .NET 10 here.' }
New-Item -ItemType Directory -Force "$inside/dotnet/host/fxr", "$inside/dotnet/shared/Microsoft.NETCore.App" | Out-Null; Copy-Item "$net/dotnet.exe" "$inside/dotnet/"; Copy-Item "$net/host/fxr/$version" "$inside/dotnet/host/fxr/" -Recurse; Copy-Item "$net/shared/Microsoft.NETCore.App/$version" "$inside/dotnet/shared/Microsoft.NETCore.App/" -Recurse

# 4. Whose work it is. A licence that isn't on this list has to be read by somebody first.
$words = "$inside/licences"; Copy-Item "$PSScriptRoot/licences" $words -Recurse; Copy-Item "$root/external/scada-v6/LICENSE.txt" "$words/Rapid-SCADA.txt"; Copy-Item "$net/LICENSE.txt" "$words/dotnet-LICENSE.txt"; Copy-Item "$net/ThirdPartyNotices.txt" "$words/dotnet-ThirdPartyNotices.txt"
$store = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$HOME/.nuget/packages" }; $lines = foreach ($l in (Get-Content "$inside/programs/window/Harmonia.deps.json" -Raw | ConvertFrom-Json -AsHashtable).libraries.GetEnumerator() | Where-Object { $_.Value.type -eq 'package' } | Sort-Object Key) {
  $name, $v = $l.Key.Split('/'); $at = "$store/$($name.ToLowerInvariant())/$v"; $about = ([xml](Get-Content (Get-ChildItem "$at/*.nuspec")[0] -Raw)).package.metadata
  $licence = if ($about.license.type -eq 'expression') { $about.license.'#text' } elseif ($about.license.type -eq 'file') { "its own, in packages/$name" } elseif ($about.licenseUrl) { $about.licenseUrl } else { 'none' }
  if ($licence -notmatch '^(MIT|BSD-3-Clause|BSD-2-Clause|Apache-2\.0|its own, .+|https?://.+)$') { throw "$name $v has the licence `"$licence`". Read it before it goes into Harmonia.exe." }
  $own = Get-ChildItem $at -File -Recurse | Where-Object { $_.Name -match '^(licen[cs]e|notice|third.?party.?notices|copying)' }; if ($about.license.type -eq 'file' -and -not $own) { throw "$name $v has a licence of its own, and it isn't there." }
  foreach ($f in $own) { New-Item -ItemType Directory -Force "$words/packages/$name" | Out-Null; Copy-Item -LiteralPath $f.FullName "$words/packages/$name/" }
  "$name $v`r`n  $($about.copyright ? $about.copyright : 'By ' + $about.authors)`r`n  Licence: $licence`r`n"
}
Set-Content "$words/packages.txt" $lines -Encoding utf8

# 5. The program that people open, compiled to machine code, with all of that behind its end.
Net publish "$root/src/Harmonia.Exe" -c Release -r win-x64 -o "$Out/opener"; Net build "$root/tools/Harmonia.Pack" -c Release
& "$root/tools/Harmonia.Pack/bin/Release/net10.0/Harmonia.Pack.exe" "$Out/opener/Harmonia.exe" $inside "$Out/Harmonia.exe"; if ($LASTEXITCODE) { throw 'Packing failed.' }
$sum = (Get-FileHash "$Out/Harmonia.exe" -Algorithm SHA256).Hash.ToLowerInvariant(); "$sum  Harmonia.exe" | Set-Content "$Out/Harmonia.exe.sha256"; Write-Host ".NET $version comes along. SHA-256 $sum"
function Big($path) { [math]::Round((Get-ChildItem $path -Recurse -File | Measure-Object Length -Sum).Sum / 1MB, 1) }
$parts = 'dotnet', 'programs/window', 'programs/service', 'programs/controller', 'licences' | ForEach-Object { "$_ $(Big "$inside/$_") MB" }; $large = Get-ChildItem "$inside/programs" -Recurse -File | Sort-Object Length -Descending | Select-Object -First 14 | ForEach-Object { "$($_.Name) $([math]::Round($_.Length / 1MB, 1))" }
Write-Host "::notice::Harmonia.exe is $(Big "$Out/Harmonia.exe") MB. Unpacked: $($parts -join ', '). Largest: $($large -join ', ')."
Get-Content "$words/packages.txt" | Write-Host
