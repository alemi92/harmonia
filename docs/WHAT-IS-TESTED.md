# What is proven, what is tested, and what isn't

Kept up with the code. The numbers are from 30 December 2026, and those about the ribbon, the tabs and Harmonia.exe from 2 January 2027. Anyone can run every check again: see [the README](../README.md#the-code).

**No software can promise never to fail.** What Harmonia aims for is this: when any part fails, each machine goes to the side you chose as safe, and a person hears of it. This page says how far that has been shown.

## Proven

**Nothing, in the strict sense.** No rule here has a mathematical proof. Everything below is tested, which means it held every time somebody tried.

## Tested on real Rapid SCADA servers

These start Rapid SCADA 6.5.1's own server and its Modbus link, built from its own source, with a pretend controller behind them. Then they break something. Times are from one run and change a little each time.

| What was broken | What happened |
|---|---|
| Server killed | The controller stopped the pump by itself after 7 s. The homes kept their power. The server came back by itself. What a person held off stayed off, and the pump waited for a person. |
| Server frozen, so that it runs but does nothing | The pump stopped after 9 s. The screen showed no old value. The watcher outside said so, stopped the server by force after 61 s and started it afresh. |
| Link program killed | It came back by itself, with no harm done. |
| Line to the controller cut, and one that swallows everything without a word | The pump stopped after 7 and 8 s, and an alarm came after 11 and 9 s. Orders stuck on the way started nothing when the line came back. |
| pH probe dead at the leach tank | Lime and air were off after 2.4 s. An alarm said so. The history has a hole there, not a flat line. |
| Memory file cut in half | The copy before it was used, and an alarm said so. |
| History that can't be written | An alarm said so after 17 s. The rules went on. |
| Disk full | An alarm said that nothing is kept. The plant ran on and took orders. *Tried on one computer only, because GitHub's can't make a small disk.* |
| A changed diagram that is unsafe, broken, or altered behind its back | It never ran. The one before it ran on, or the controller stayed safe, and a person was told why. |
| Files of a new diagram that can't be written | The diagram before it came back. |
| The program that watches over the others killed | The others stopped by themselves, so that none ran on unwatched. |
| The same program killed, then frozen, while it runs as a service of a Linux computer | The computer started it again: well after 8 s when killed. A frozen one is started afresh once it has shown no sign of life for three minutes. |

On the same servers: a wrong password gives no order. Someone who may only look gets a no from Rapid SCADA itself. An operator can't decide whether the rules may switch machines. An order straight to a machine, past the rules, is refused with the reason. Accepting an alarm is kept with the person's number.

A quarter of an hour with a person at the plant, at twenty times the speed: it never went down, all 205 orders were taken, and the programs stayed the same size in memory.

Rapid SCADA's Administrator can work with the project that Harmonia makes: its own code opens both examples, and saves them with nothing lost. Only its windows weren't opened, because they need Windows and a person.

**These found faults that reading the code had not.** One was an order that sat in a dead line for a minute and started the pump for a moment when the line came back. Now the controller gets its own clock back as the heartbeat, so it can tell an old message from a new one. Another was the name of the person who accepts an alarm: Rapid SCADA drops it without a word when the alarm is accepted before its event has reached the disk. Now the rules look it up afterwards and write it again until it's there.

## Tested without a server

- **Trouble at random:** 67 hours of a simulated plant, twelve runs, 3,141 failures of the line, the orders, the server, its memory and the program. No machine stayed on its unsafe side for more than 25 s, and nothing failed without a sign.
- **The rules of the two examples:** 240,000 steps with failing sensors and machines held off. The water valve never opened without passing tests, and air never ran at a low pH.
- **The check on wiring:** in 4,320 runs of random diagrams, a dying sensor moved a machine to its unsafe side 395 times. It had warned of every one.
- **Trouble reaches the people at the plant:** in both examples, each of the 6 machines in turn didn't do as it was told, and each of the 12 sensors in turn died. The beacon rang every time, within 100 s, and stopped when it was over. Until 30 December it stayed quiet when a machine failed, and only the screens said so.
- **A node made of others** does what the old wires did: four parts, 12,000 steps each, with faults.
- **What a screen shows** is what the rules in the server say: 300 looks at each example, both views, alarms and reasons included.
- **C# and the web preview** give the same answers on eight runs, and find the same faults in 120 random diagrams.
- **Nothing moves on the plant view without proof:** 31,200 pictures of three plants, with sensors failing, orders not obeyed, no readings at all, a clock that stops, pauses, and diagrams that don't say what proves what. No machine turned that didn't report that it ran, and no pipe flowed without its proof. Nothing pulses faster than about once a second.
- **The window and the web preview paint the same plant,** stroke by stroke: eleven scenes, twelve moments of each, light and dark, in colour and in calm grey.
- **The checks themselves:** fourteen rules were spoiled, one at a time, nine about safety and five about movement. The checks noticed all fourteen. Two of them they missed at first, because the check on movement asked the program itself what counts as proof. Now it has a list of its own.

## Tested with the window open

GitHub opens the window on Ubuntu 24.04 and Windows Server 2025 on every change. On Ubuntu it is used with a real mouse and keyboard, against a real Rapid SCADA server: signing in, a wrong password, the two water tests, Start, holding the pump off, a failure and its alarm, wiring in a new node and putting it to work, the server falling while a person types, the plant changing while a button is down, and a button that slides under the mouse just before the press.

It starts there from an empty window. A river, a pump and a tank are dragged from the ribbon and joined with pipes, the pump gets a command and the tank a reading, a switch is dragged in and wired to the pump, and then the pump has to run, the water to flow and the tank to fill. Every tab is opened, empty and with a plant, and looked over for words that are cut off. Both examples are opened, the historian's table is exported and read back, and the leach tank is put to work in a real Rapid SCADA server with two clicks.

The moving plant view is tried there as well. On pause, two pictures of the whole screen are the same to the last dot. With contact lost, nothing moves. With less movement chosen, nothing turns or flows. Four scenes are filmed on every change: a plant that is built from nothing, one that starts, a pump that fails, and the leach tank.

What it costs, on GitHub's computer, which has no graphics card, so that the processor paints everything:

| Plant view | Pictures a second | Of one processor core |
|---|---|---|
| before anything moved, when it painted all of it again each time | 15 | 15 to 22 % |
| now, left to itself | 31 | 15 to 24 % |
| now, with less movement | 1 | 1 % |
| now, on pause | 0 | 0 % |

The figures are from several runs, and GitHub's computers aren't all as fast. It takes 240 to 310 MB of memory, where it was about 215 MB before, and in six minutes of running it didn't swell. When the computer is busy, it makes 20 or 12 pictures a second by itself, so that readings, alarms and clicks come first. A click counted at once, also with the whole program kept on one core. The web preview takes 23 % of a core in a browser without a graphics card, where it was 15 %.

GitHub also types the README's one command on a fresh computer, on both, and checks that the plant and the window come up and that the plant goes on when the window closes.

The servers aren't broken on purpose on Windows, only on Ubuntu.

## Harmonia.exe

GitHub makes it on every change, and opens it on Windows Server 2022 and 2025 after taking .NET away from them. With a real mouse it drags in a pump, looks at every tab, opens both examples, and puts the leach tank to work in Rapid SCADA. The plant has to go on when the window closes, and to stop in good order when its console closes. Then a file of the program is filled with zeros and another is deleted, and it has to put both right and open. The virus scanner that comes with Windows finds nothing in it.

On Ubuntu the same file is spoilt in every way we could think of: cut short, one bit changed in 25 places, killed while it unpacks, a file full of zeros as after a power cut, no room on the disk, opened three times at once. Each time it puts itself right, or says in words what is wrong.

## Not tested yet

- **A real controller.** Only our pretend one has ever answered, on the same computer. A real one will have its own habits.
- **A real plant, sensor, pump or valve.** The two simulated plants are rough models with made-up numbers. They test the rules, not the plants. The limits for dosing, air and cyanide are examples, not advice.
- **Days and months.** The longest run on a real server is a quarter of an hour. The 67 hours above are with a stand-in for it. To try longer, leave `dotnet run --project tests/Harmonia.Live soak 600` on for a night: it runs a plant for 600 minutes and says whether anything stopped or swelled.
- **The power going out for real,** and what that does to a cheap memory card. Only its results are tried: killed programs and half-written files.
- **A small computer at a site,** such as a Raspberry Pi, and heat, dust and bad mains. The figures for the moving plant view are from a fast computer. How smooth it is on a slow one, nobody has seen.
- **Two computers.** The window and the watcher have only talked to a server on the same one, the watcher also by its network address.
- **A real text message.** The command that sends one is tried with a stand-in.
- **Rapid SCADA's own web pages,** and the windows of its Administrator, with the project that Harmonia makes.
- **An attack.** Nobody outside has looked for ways in. Keep it on a network of its own.
- **People.** No operator has used it.
- **Harmonia.exe on somebody's own Windows 10 or 11.** GitHub only has the server editions of Windows. It isn't signed, so Windows warns about it, and another maker's virus scanner may stop it.
- **macOS.**

Before it runs anything real, the first four of these come first, in that order, at a desk before a plant.
