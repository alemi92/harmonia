# Harmonia

Screens and rules for small plants, on top of [Rapid SCADA](https://github.com/RapidScada/scada-v6). You draw a plant by dragging nodes and wires. Rapid SCADA's server runs what you drew.

> **Not ready for a real plant yet.** No real controller and no real machine has ever been connected to it. [What is tested, and what isn't](docs/WHAT-IS-TESTED.md) says exactly how far it is.

Three examples of use come with it: water, power and a gold leach tank. They are two diagrams and nothing more. Another plant means drawing another diagram, not writing another program.

![The water and power example, with simulated readings](docs/plant-water-power-light.svg)

## Start it

You need Git and the .NET 10 SDK.

    git clone --recurse-submodules https://github.com/alemi92/harmonia.git
    cd harmonia
    dotnet run --project src/Harmonia.Start

That last line is the whole start. The first time it also builds Rapid SCADA from its own source, so it takes longer. Then it:

1. makes a Rapid SCADA project from the diagram, channel numbers included;
2. starts Rapid SCADA's server, its link to the controller, and a **pretend** controller with a simulated solar and water plant behind it;
3. opens the window, which asks for a name and password;
4. keeps watching, starts again what stops or hangs, and says so.

Nothing real is connected. The names and passwords are made on your computer the first time. They are in `site/water-power/passwords.txt`. Sign in as `operator` to run the plant, or as `admin` to change it too.

Then try a morning at the plant: type the two water tests, press **Start**, and watch the pump. As `admin`, pick something under **Try a fault**. Close the window: the plant goes on without it. Press Ctrl+C in the console to stop everything.

| To | Type |
|---|---|
| run the leach tank | `dotnet run --project src/Harmonia.Start -- leach-tank` |
| run it twenty times faster | `dotnet run --project src/Harmonia.Start -- --speed 20` |
| run your own diagram | `dotnet run --project src/Harmonia.Start -- my-plant.json` |
| only check a diagram | `dotnet run --project src/Harmonia.Start -- check my-plant.json` |
| only make the Rapid SCADA project | `dotnet run --project src/Harmonia.Start -- project my-plant.json folder` |
| see every option | `dotnet run --project src/Harmonia.Start -- --help` |

## What runs where

    window  <-->  Rapid SCADA's server  <-->  Rapid SCADA's link  <-->  controller  <-->  machines
    (looks,       (rules, alarms, users,      (Modbus TCP)              (its own safe
     asks)         history, events)                                      state, always)

- **The rules run inside Rapid SCADA's server**, as a module of it (`ModHarmonia`). They go on with every window closed.
- **The window only shows and asks.** Every reading, alarm, past value and event in it comes from the server. Every press goes to the server, which checks who asks and whether they may.
- **The controller has the last word.** It takes every machine to its safe side by itself when the heartbeat from the rules stops.

## When something fails

Any part can fail. What it must never do is fail without a word, or leave a machine running that shouldn't.

- **A sensor dies:** its reading becomes "no signal", never the last good value. Every rule that needs it goes to its safe side, and an alarm says which one.
- **The link, the server or its computer stops:** the controller hears no heartbeat, and takes every machine to its safe side within about 15 seconds. You choose that side for each machine. The homes' power stays on, for example, and the river pump stops.
- **A machine doesn't do as it was told:** an alarm says so, and the beacon at the plant rings. If it stays on its unsafe side, the rules hold back the heartbeat, so that the controller stops it.
- **Everything comes back:** what a person held off stays off. Nothing that a person has to start starts by itself.
- **The window loses the server:** it shows no value at all and says NO CONTACT. It never shows an old value as if it were live.

A program that has stopped can't say so itself. So the starter watches from outside, and can send a message:

    dotnet run --project src/Harmonia.Start -- --tell "command that sends a text"

The message is in the variable `HARMONIA_MESSAGE`. If the command fails, the console says NOBODY WAS TOLD, and it tries again. If the whole computer goes dark, only another computer can tell you. Run the watcher there too:

    dotnet run --project src/Harmonia.Start -- watch app.xml site.json --host 192.168.1.10 --tell "…"

Take `app.xml` and `Views/Harmonia/site.json` from the site's folder. `app.xml` holds a password, so treat it like one.

## Draw your own plant

**Plant** shows the equipment. **Rules** shows what makes it run, as boxes and wires, the way Grasshopper does it.

- A **reading** is a sensor, or a test that a person does by hand. The **alarm list** is one too: it's on while any alarm stands. Wire it to a beacon or a horn, so that people at the plant know, and not only the screens.
- A **rule** turns readings into on or off: limits, on and off levels, dosing in pulses, "all of these", and so on.
- A **screen** shows things: plots, a tank, or an operator screen that opens in a window of its own.
- An **action** switches a machine or raises an alarm.

**A new node, by wiring:** hold Shift, click several boxes, and press **Make one part of these**. They become one node with a name of its own under **My parts**. Use it as often as you like, also inside other parts.

**New equipment:** press **Define new equipment**. Give it a name, a look, up to five readings and up to three switches. It appears in both views.

**What moves is what is proven.** On the plant view a machine turns only while it reports that it runs. Being asked to run isn't enough. Water, power and air move only where the diagram names something that proves it:

- **A machine:** give it the *channel that says it runs*. A stirrer in a tank has one of its own.
- **A pipe or cable:** pick it while arranging, and say which equipment has to run, or which reading its speed follows and how much that is at full speed. Below zero it goes the other way, as with a battery. With neither, the pipe is only drawn as full, and nothing moves in it.
- **When a reading is missing,** what depends on it stands still, and says so. When the server is gone, everything stands still.

Under **Movement** you can ask for less: then nothing turns or flows, and levels go straight to their reading. It follows your computer's own setting until you choose. Only alarms and the beacon pulse, about once a second.

**It checks the wiring before it runs.** With nothing picked, the panel lists what must change ("Fix before it can run a real plant") and what's worth knowing. A diagram where a dead sensor or a late test could switch a machine to its unsafe side is refused, with the reason in words. It also tells you when an urgent alarm has no way to reach anyone at the plant.

**To put a changed diagram to work,** sign in on the site's own computer as `admin` and press **Put it to work**. The machines go to their safe side for some seconds while it changes over. If the new diagram can't run, the one before it comes back. Earlier ones are kept in the site's folder under `earlier`.

You never type channel numbers. Every part gets one by itself and keeps it, so its history stays its own.

## Connect a real controller

Read [what is tested](docs/WHAT-IS-TESTED.md) first. This has only been run with a pretend controller.

1. Make the project: `dotnet run --project src/Harmonia.Start -- project my-plant.json folder`. It holds `Controller.md`, a sheet with every register and coil, and the six duties of the controller.
2. Program the controller to do what that sheet says. The heartbeat and the safe side of each machine come first.
3. Start: `dotnet run --project src/Harmonia.Start -- my-plant.json --controller 192.168.1.20`

**It only watches at first.** It switches nothing until someone signs in as `admin` and turns on **Rules may switch machines**.

**Anything that protects people has to work without this software.** Emergency stops, gas detectors, fuses and level switches stay wired, and the rules that can't wait stay in the controller's own program. For a leach tank that means the cyanide detector and the pH rule for air. *Hold it off* on the screen is not a safety lock: cut the power at the machine before anyone works on it.

**Keep it on a network of its own.** Modbus has no passwords at all, and Rapid SCADA protects the password at sign-in but not the rest of what it sends. Never open its ports to the internet.

**To start it with the computer** on Linux, use [`harmonia.service`](src/Harmonia.Start/harmonia.service). The steps are at its top. The service manager starts it again when it stops or hangs.

## The site's folder

Everything about one site is in `site/<name>`, or in the folder that you give with `--site`. Git ignores `site`, because it holds passwords.

| File | What it is |
|---|---|
| `passwords.txt`, `keys.json`, `app.xml` | names, passwords and keys. On Linux only you can read them; on Windows, whoever can open the folder can |
| `status.json`, `watch.log` | how it is now, and what went wrong and when |
| `project/` | the Rapid SCADA project, with `Controller.md` |
| `earlier/` | diagrams that ran before |
| `ScadaServer/`, `ScadaComm/`, `Archive/` | Rapid SCADA's own programs, logs and history |

## The code

| Folder | What it does |
|---|---|
| `src/Harmonia.Canvas` | diagrams, rules, alarms, safety checks and drawing. It knows nothing of Rapid SCADA or of windows |
| `src/Harmonia.Module` | the module that runs those rules inside Rapid SCADA's server |
| `src/Harmonia.Project` | makes a Rapid SCADA project from a diagram |
| `src/Harmonia.RapidScada` | what the window and the watcher use to talk to the server |
| `src/Harmonia.Desktop` | the window, in Avalonia |
| `src/Harmonia.Start`, `src/Harmonia.Service` | the one command, and Rapid SCADA's programs as it runs them |
| `src/Harmonia.Controller` | the pretend controller |
| `src/RapidScada` | builds Rapid SCADA from its own source, unchanged |
| `web` | a preview for the browser, with simulated plants only |

**Run the checks** with `dotnet run --project tests/Harmonia.Checks`. Break real servers on purpose with `dotnet run --project tests/Harmonia.Live`, which takes about five minutes. See whether the checks notice a spoiled safety rule with `python3 tests/spoil.py`. GitHub runs all of it on every change except the full disk, and uses the window with a real mouse.

**A new kind of rule** that can't be wired from the others needs code: describe it in `shared/catalog.json`, say what it does in `Engine.Run` and `web/engine.js`, and what it shows in `Scene.Box` and `web/scene.js`. Run `node web/expected.js`, then the checks. They fail when the two disagree.

## Licences

Rapid SCADA is © Rapid Software LLC, Apache License 2.0. It is a pointer to their repository at a fixed version, not a copy. Avalonia is MIT and comes from nuget.org. The ideas of clear equipment states, alarms to accept or set aside, and the calm look come from Ignition's documentation. The drawings are our own.
