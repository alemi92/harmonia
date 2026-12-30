# Harmonia canvas

Screens and rules for small plants, on top of Rapid SCADA.

> **Not ready for a real plant yet.** The rules now move into Rapid SCADA's own server, so this page is changing. Until the list "What has been tested" says otherwise, use it with simulated plants only.

There are two views of the same plant:

- **Plant** shows the equipment: pumps, valves, tanks, pipes, gauges and alarms.
- **Rules** shows what makes it run, as boxes and wires, the way Grasshopper does it.

In Rules:

- A **reading** is one Rapid SCADA channel, or a test that the operator does by hand.
- A **rule** turns readings into on or off: limits, on and off levels, dosing in pulses, "all of these", and so on.
- A **screen** shows things: plots, a tank picture, or an operator screen that opens in a window of its own.
- An **action** asks Rapid SCADA to switch a machine, or raises an alarm.

Two diagrams come with it: a solar and water plant, and a gold leach tank. They use the same parts. Moving to another plant means drawing another diagram, not writing another program.

## Run it

You need the .NET 10 SDK.

    dotnet run --project src/Harmonia.Desktop

It opens with simulated readings. Nothing is connected to a real plant.

    dotnet run --project tests/Harmonia.Checks

This runs the checks and needs no packages.

    dotnet build tests/Harmonia.WindowTest
    bash tests/window/use.sh tests/Harmonia.WindowTest/bin/Debug/net10.0/Harmonia.WindowTest out

This opens the window on a virtual screen and uses it like a person would. It puts pictures and a list of what went wrong in `out`. It needs Linux with `xvfb`, `openbox`, `xdotool` and `imagemagick`.

If Harmonia has an error that nobody foresaw, it stays open, says so in a red line, stops switching machines, and writes the details to `Harmonia/errors.txt` in your local application data folder.

## The plant view

- **Machines** show what they report, not only what was asked. A pump that was asked to run and doesn't, for 15 seconds, reads "Failed to start" and raises the most urgent alarm. Give a machine the channel that says it's running for this to work.
- **Click anything** to see its value, its trend, and why it's on or off. The reasons are read from the wires.
- **Alarms** have three levels, 1 the most urgent, each with its own shape, colour and number. Accept one to say you've seen it, or set it aside for an hour. It comes back by itself.
- **Hold it off** keeps a machine off whatever the rules say. It is not a safety lock. Cut the power at the machine before anyone works on it. There is no "force on", because that would go round the rules.
- **Arrange** lets you move equipment, pull pipes between blue dots, and add symbols. Pipes follow what you move.
- **Look** is in colour, or calm grey, where colour is kept for trouble.

The ideas of clear equipment states, alarms you can accept or set aside, and the calm look come from Ignition's documentation. The drawings and the code are our own.

## Your own equipment

Press **Define new equipment**. Give it a name, a look, up to five readings and up to three switches. It becomes a box in Rules and a symbol in Plant, and it is saved inside the diagram file. Then set its channel numbers on its box. In simulation its readings show the "pretend value" you type, because the simulated plant doesn't know your equipment.

This covers new equipment. A new kind of rule still needs code: see "Add a new kind of part" below.

## Connect it to Rapid SCADA

1. Put Rapid SCADA's source beside the code. Only its client library is used.

       git clone --depth 1 https://github.com/RapidScada/scada-v6 external/scada-v6

2. Run the app again. A **Rapid SCADA** button appears in the toolbar.
3. Give each Reading and Command the channel number it has in your Rapid SCADA project, then connect.

It starts by watching. It switches nothing until you tick **Let this diagram switch machines**. **Don't use this first link with real machines:** Rapid SCADA keeps the last value of a dead sensor and marks it "Unreliable", and this link still takes such a value as good. The server module that replaces it does not.

## What must not live here

This app is a window on the plant. If the computer sleeps or the network drops, its rules stop. So any rule that protects people, water or machines has to run on the controller beside the plant as well. In the plan that is the Rust box and the Arduino Opta. The diagram file is plain text (JSON), so the same rules can be read there later.

For a leach tank this matters more. Cyanide can release a deadly gas when the pH drops, so the gas detector, the emergency stop and the pH rule for air stay wired and independent of this app.

## History

Rapid SCADA keeps the history. When you connect, each plot asks it for the stretch it shows, and opens with those past readings in place. Up to three days come from the minute archive, or the hourly one if that is empty. Longer plots use the hourly archive.

- Two missed points in a row show as a hole in the line, so a gap is never drawn as if nothing happened. If your archive stores a value only when it changes, a quiet stretch will show as a hole too. Have it store on a period as well.
- Only channels have a past. What a rule decided shows from the moment you connect. To see when a machine really ran, plot the channel it reports on.
- Rapid SCADA keeps a year unless you set it otherwise.

## Add a new kind of part

1. Describe it in `shared/catalog.json`: its name, inputs, outputs and settings. The panel builds itself from this.
2. Say what it does, in `Engine.Run` (C#) and `Engine.eval` (web preview).
3. Say what it shows, in `Scene.Box` (C#) and `Scene.box` (web preview). A new symbol goes in `PlantView.Symbol` and `web/plant.js`.
4. Run `node web/expected.js`, then the checks. They fail if C# and the preview disagree.

## What has been tested

| Part | Tested how |
|---|---|
| Rules, files, wiring, pointer (`Harmonia.Canvas`) | Built and run. 240,000 steps of random faults, with machines held off at random, never broke the safety rules listed in the checks. |
| Plant view, alarms, own equipment (`PlantView`, `Engine`) | Built and run, without a window. |
| History | Tested with a stand-in that answers late and has a hole in it. **Never run against a real archive.** |
| C# against the web preview | Same answers on eight runs, with faults, to within a billionth, and the same equipment states, pipes, alarms and reasons. |
| Window (`Harmonia.Desktop`) | Built, opened and closed on Ubuntu 24.04 and Windows Server 2025 by GitHub, on every change (`.github/workflows/window.yml`). On Ubuntu it is also used with a real mouse and keyboard: `tests/Harmonia.WindowTest` drags, wires, types, tries a fault, accepts its alarm, saves and closes. **Never used by a person at a real plant.** |
| Rapid SCADA link (`Harmonia.RapidScada`) | Type-checked against Rapid SCADA's source (29 October 2026). **Never run against a server.** |
| Web preview | 44 checks in a stand-in for a browser. |
| The two simulated plants | Rough models with made-up numbers. They test the rules, not the plants. |

## The leach tank diagram

The dosing, air and cyanide limits are examples to try the rules with, not advice for a real tank. Its readings are simulated too, so a real tank first needs its controller joined to Rapid SCADA, for example over Modbus or MQTT.

## Licences

Avalonia is MIT and Rapid SCADA is Apache 2.0. Neither is copied into this folder.
