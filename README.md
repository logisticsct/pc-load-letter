# PC Load Letter

**A stress test and hardware monitor for Windows PCs, in one exe, and now for Macs and Linux.** Press START and it loads the CPU, memory, graphics card and, if you want, the SSD, the video memory and the power supply.
It checks the CPU, memory and SSD results as it goes, watches the temperatures, and ends with one word: **STABLE** or **FAIL**, or **HEAT** if it ran too hot.

### [⬇ Download the latest version](https://github.com/logisticsct/pc-load-letter/releases/latest)
**Windows** (version 1.0.5, an early test version): Windows 10 or 11, 64-bit. No install: unzip it and open `PCLoadLetter.exe`.

**Mac** (version 1.0.3, still being tested): macOS 12 or newer, with separate downloads for Apple silicon (M series) and Intel. See the [Mac README](mac/README.md) for the first start.

**Linux** (version 1.0.3, still being tested): made for Ubuntu 22.04 or newer, 64-bit Intel or AMD. Nothing to install: extract it and run it. See the [Linux README](linux/README.md) for the first start and which sensors to expect.

All downloads are on the same page. The Mac and Linux versions have the same tests and languages as Windows. They do not have the Boomer, Pepe and Soyjak skins, the larger text, the update check or the About page.

The rest of this page is about the Windows version.

<picture>
  <source type="image/avif" srcset="docs/promo.avif">
  <img src="docs/promo.webp" width="100%" alt="Moving picture: press START, every test, STABLE, HEAT or FAIL, live readings, drive health, power, fans, nine languages, ten skins, updates and the 3D printer">
</picture>

## New for Windows (version 1.0.5)
- **Three new skins**: Boomer, Pepe and Soyjak. Boomer comes with a back yard cookout in the 3D test, and mowers driving over the cards

If you have 1.0.3 or 1.0.4 on Windows, the app offers 1.0.5 by itself. You can also press **Check now** in Settings.

**New in 1.0.4**
- **Larger text** in the whole app. The window is the same size
- **About PC Load Letter** and **Credits** are next to each other at the bottom of Settings, and the last line of About is no longer cut off

**New in 1.0.3**
- **Video memory test**: finds bad memory on the graphics card
- **Power swing test**: jumps between idle and full load, to catch a weak power supply
- **Check for updates** in Settings, on by default: see [Updates](#updates) (Windows)
- **New layout**: every test has its switch under its own card, and the run time is in one row, now with 1 and 5 minutes
- **About**: what changed in each version (Windows)

## Why use it
- **Lightweight and Portable** - no installer or annoying login
- **Plain answers.** STABLE or FAIL for the PC, and OK or FAIL for the CPU, RAM, GPU, video memory and SSD, so you know which part let you down. No scores.
- **It checks the work.** Every CPU result is compared with the known right answer, and memory and SSD data is read back and compared.
- **Nothing starts by itself.** Until you press START, it only shows live readings.
- **It stops when it should.** By default the first error, 10 seconds of thermal throttling or the heat limit ends the test.

## Features
The short version. Every button, card and setting is explained under [The dashboard](#the-dashboard).

| | |
|---|---|
| **CPU test** | One worker on every thread: Moderate, High or Max |
| **Memory test** | Fills half of the free RAM with six patterns, reads it all back and logs the address of any wrong value |
| **3D GPU test** | A ray-traced inkjet printer, with levels up to one sized for an RTX 5090. Shows FPS, temperature, load and power |
| **Video memory test** | Fills about 80% of the free video memory with the same six patterns, on the graphics card itself, and checks every value. Off unless you turn it on |
| **Power swing test** | Makes the CPU and graphics card jump between idle and full load together, to catch a weak power supply. Off unless you turn it on |
| **SSD test** | Writes, reads back and compares every byte on the Windows drive. Off unless you turn it on |
| **Live readings** | Now, average, lowest and highest for CPU, GPU and SSD: temperature, speed, power and load |
| **Drive health** | Step through every drive in the PC, with or without a letter: disk number, SMART health, life left, temperature and speeds |
| **Refresh** | Re-reads all sensors and drives, for example after plugging one in |
| **Power** | 12V, 5V and 3.3V rails and wattage, where the hardware reports them |
| **Fans** | Every fan and pump speed the app can find |
| **Updates** | Looks on this page for a newer version when it opens, and installs it if you say so. Can be turned off |
| **Export Specs** | A plain text file with the PC's specs, installed apps and last test results |
| **Logs** | A log and a second-by-second CSV of every run |
| **Nine languages** | English, Español, Français, Deutsch, Português, Русский, 中文, 日本語 and العربية, in the drop-down next to Refresh |
| **Thirteen skins** | HP Inkjet, Graphite, Dark Mode, Original Purple, Christmas, Billiam Mode, Raccoon, Louie Mode, Pepe, Soyjak, Boomer, Neuralese and Neuralese English |
| **Heat watch** | Warns when the CPU or graphics card gets hot or slows down from heat, and stops at a limit you can set for each |

## Screenshots
**HP Inkjet**: the default skin. The 3D test is an inkjet printer.
![HP Inkjet skin, with the 3D test running](docs/hp-inkjet.png)

**Original Purple**
![Original Purple skin, with the 3D test running](docs/original-purple.png)

**Graphite**
![Graphite skin, with the 3D test running](docs/graphite.png)

**Billiam Mode**: hacker green, with falling code.
![Billiam Mode skin, with the 3D test running](docs/billiam.png)

**Dark Mode**: pure black with orange, and a black printer.
![Dark Mode skin, with the 3D test running](docs/dark-mode.png)

**Christmas**: snow, lights and a hat for the printer.
![Christmas skin, with the 3D test running](docs/christmas.png)

**Neuralese English**: a glowing neural network behind the cards, and a black printer with cyan ink.
![Neuralese English skin, with the 3D test running](docs/neuralese-english.png)

### Just for fun
**Neuralese**: the same look, with every word turned into dots.
![Neuralese skin, with every word in dots and the 3D test running](docs/neuralese.png)

**Raccoon**: the 3D printer makes way for a family of raccoons eating trash.
![Raccoon skin, with the Fans drawer open](docs/raccoon.png)

**Louie Mode**: a Doberman pharaoh in front of the pyramids, and another one chasing a crowd of chicken drumsticks.
![Louie Mode skin, with the 3D test running](docs/louie.png)

**Boomer**: a computer from 1998, with mowers driving over the cards and a cookout in the back yard.
![Boomer skin, with the 3D test running](docs/boomer.png)

**Pepe**: neon pyramids, and Pepe in his temple.
![Pepe skin, with the 3D test running](docs/pepe.png)

**Soyjak**: yellow rays, and Soyjaks running along the cards.
![Soyjak skin, with the 3D test running](docs/soyjak.png)

*The screenshots show the real Windows app with sample sensor readings, on a machine without a graphics card. The FPS is so low because there is no graphics card; a real one is far faster.*

## First run
1. Open the exe. It is not code-signed, so Windows may warn you: More info > Run anyway.
2. Accept the admin prompt. It is for reading sensors, and for the driver described below.
3. Choose what to test and for how long, then press **START**.

The app needs a driver to read the CPU temperature and installs it by itself: see **The CPU temperature driver** below.
Found a bug? Email **support@logisticsct.com**: see **Bug reports**.

## What it tests
- **CPU** (Off, Moderate, High or Max): one worker on every thread. Every result is compared with the known right answer; an error names the logical processor.
- **Memory** (On or Off; on unless you turn it off): fills half of the free memory with six patterns, reads it all back, and logs the address of any wrong value.
  The patterns are all zeros, all ones, 0101, 1010, own address (every spot stores its own location, which catches data landing in the wrong place) and random.
  Addresses are the program's own (virtual), so they do not identify a particular memory stick.
- **3D GPU**: a ray-traced inkjet printer (modelled on the HP DeskJet 2855e) with FPS, GPU temperature, load and power. It catches crashes and driver
  resets. A few times a second the card also draws a small test picture, out of sight, that has one right answer; any wrong point in it is an error.
  That checks the card's calculations; the next test checks its memory.
- **Video memory** (Off or On; off unless you turn it on): takes about 80% of the video memory that is free and runs the same six patterns through it, on the graphics card itself,
  over and over until the time is up. One wrong bit is a FAIL, "Possible bad video memory", with the place, the pattern and the pass in the log.
  Graphics built into the processor use the system RAM, which the memory test already covers, so there it says "uses system RAM" and is skipped.
- **Power swing** (Off or On; off unless you turn it on): see **Power swing test**.
- **SSD** (off unless you turn it on; Moderate, High or Max): writes a temporary file of random data on the Windows drive, reads it back past
  Windows' cache and compares every byte. The file is deleted afterwards. Other drives are not tested.
- **Windows' own hardware error log** (WHEA) is checked during the run.

### Moderate, High or Max?
All three levels check every result in the same way. The difference is how hard they push the PC.

| | Moderate (default) | High | Max |
|---|---|---|---|
| **Best for** | A first look, or a quick check after a repair | A real stress test of an hour or more | The worst case for heat and power |
| **CPU** | Works about half the time | Works all the time | Works all the time on the math that draws the most power |
| **3D GPU** | 1536 x 1536, 2 rays per pixel, 4K textures, up to about 10% of the free video memory | 2560 x 2560, 4 rays, 8K textures, up to about 40% | 3840 x 3840, 8 rays, 16K textures, up to about 75%: sized for an RTX 5090 |
| **SSD** (off by default) | A 4 GB file, writes at most 4 GB | A 16 GB file, writes at most 100 GB | A 32 GB file, writes at most 500 GB |

- **A simple plan for a new or repaired PC:** Moderate for a first look, then High for an hour. Use Max to prove the cooling, and expect a HEAT warning on small coolers and laptops.
- **Moderate still works the graphics card hard.** The 3D test always draws as fast as it can, so the card can sit near 100% at any level. Higher levels make each picture heavier and use more video memory.
- **Memory has no levels.** It is on or off, and fills half of the free memory unless you change that in Settings.

The SSD test always leaves 10 GB of the drive free, so on a full drive the file is smaller. Writing wears an SSD a little, which is why it is off by default.

**On error** (in the Errors card) is set to **stop**: the first error halts the test within about a second. Click it before starting to choose **go on**, which keeps testing and counts errors.

A run ends **STABLE** (full time, no errors), **FAIL** (any error), **HEAT** (see **Heat**) or **stopped early**. With no temperature reading the heat limit cannot work, and the log says so.
Each run saves a `.log` and a second-by-second `.csv` in `Documents\PC Load Letter`.

## Stable or not
The Performance card shows one big word for the PC, and OK or FAIL for the CPU, RAM, GPU, video memory and SSD, so you can see which part failed.
- **STABLE**: every part you turned on has been checked, without an error. **FAIL**: any error. **HEAT**: it got too hot or slowed down from heat; see below.
- **INCOMPLETE**: no errors, but a part you turned on was never checked, for example because the test was stopped too soon.
- Some faults that Windows records do not say which part they came from. Those give FAIL without marking a part; the log has the details.

## Power swing test
Most tests load the PC steadily. A weak or worn power supply often holds up under a steady load and trips when the load jumps, as it does in games.
The switch is at the top of the **POWER** drawer. **Save your work first: a weak PC can shut off or restart.**

The CPU and 3D tests then go from idle to full load and back, together, for about 10 minutes:
1. warm-up, one minute at full load
2. slow jumps, 5 seconds each
3. fast jumps, one second each
4. random jumps, from a fifth of a second to three seconds

- The Time run card shows the step. If you chose a shorter time than it needs, the app runs long enough for all four, and says so.
- A **PSU** box joins the others: **OK, held up**, or **FAIL, power fault**. The line under the result shows how many jumps there were and the lowest 12V reading, where there is one.
- If the PC goes down during this test, the app knows it the next time you open it: **FAIL**, "PC went down: power test", with the step and about how far it got.
- It needs the CPU test or the 3D test, better both, at the level you choose. It never runs together with the SSD test, because a PC that goes down while it writes could lose files: turning one on turns the other off.
- The heat limits still apply. A shutdown usually points at the power supply, but a faulty motherboard, graphics card or cable, or a very high overclock, can do it too.

## Heat
**HEAT** is about temperature only; **FAIL** is kept for wrong results, crashes and hardware faults.

| What you see | When | What happens |
|---|---|---|
| Amber **HEAT**, "CPU is at 92°C" | The CPU is at 90°C or more, or the graphics card at 85°C or more | The test carries on. When it cools down, the box goes back to STABLE and notes the highest temperature |
| Amber **HEAT**, "Possible thermal throttle, 4 s" | Heat is slowing the CPU or graphics card down | The test carries on. If it recovers within 10 seconds, the box goes back to STABLE and counts it |
| Red **HEAT**, "Possible thermal throttle" | Slowed down for 10 seconds in a row | It stays as the result. The test stops if **On error** is set to stop |
| Red **HEAT**, "Reached the 95°C limit" | 3 seconds at the limit: CPU 95°C, graphics card 90°C, SSD 85°C while it is tested | The test stops |

- Both limits can be changed in **Settings**. If you set one so low that the warning would come later than the stop, the warning starts 5°C below the limit.
- Many Ryzen 7000 processors sit at 95°C by design under full load, and many Intel ones go to 100°C. If yours should run that hot, raise the CPU limit to 100.
- NVIDIA cards and Intel processors say themselves when heat slows them down. For the others the app goes by the signs: at least 12% slower than earlier in the run while the chip is close to its limit and has not cooled down. That is why it says "possible". A slowdown from a power limit cools the chip, so it is not counted.

## The dashboard
### Controls along the top
- **START / STOP**: starts the test with the choices you made, and ends it. Stopping releases the memory and deletes the SSD test file.
- **Run for**: how long to test: 1, 5, 10 or 30 minutes, 1, 4 or 24 hours. 10 minutes unless you change it. Settings takes any other length.
- What to test and how hard is chosen under each card: **CPU test**, **3D test**, **SSD test**, **RAM test** and **VRAM test**; see **What it tests**. They cannot be changed during a test.
- **Refresh**: reads all sensors and drives anew, for example after plugging in a drive. There is no second admin prompt and a running test carries on; temperatures, and with them the heat cutoff, can pause for a few seconds.
- **Language** (next to Refresh): English is the default. See **Languages**.
- **Opacity**: makes the dashboard see-through, down to 40%, so you can keep an eye on what is behind it.
- **°C / °F**: switches the temperatures on the dashboard.
- **Pin**: keeps the dashboard on top of other windows. Click it again to let other windows cover it.
- **3D, Fans, Power and Settings**: open and close the drawers on the right edge.
- **Logs**: opens the folder with the logs of every run, `Documents\PC Load Letter`.
- The line above them shows how many **agents** are running, what the app is doing, the date, time and version. Each agent is one worker of the test: one per CPU thread, plus memory, GPU and SSD.

### Cards
- **Time run**: how long the test has run and has left. Before a test it says how long it is set for. The small line is the CPU load of the last minute. The ring shows how close the CPU or graphics card, whichever is closer, is to its heat limit: 100% ends the test.
- **Working**: how many CPU workers are running. **Checks / sec**: how many results they work out and compare each second. It is a sign of life, not a score. **RAM traffic**: how much memory has been written and read back, and how many times the whole set of patterns was finished.
- **Errors**: every wrong result and hardware fault found in this run, and the **On error** switch. **Hottest**: the CPU or graphics card temperature, whichever is higher, and the two heat limits, CPU first.
- **Workers**: every CPU worker with its thread, speed and any wrong results. Scroll with the mouse wheel.
- **CPU, GPU and SSD cards**: now, average, lowest and highest. They cover the time since the app opened, then the current or last run.
  The drive temperature is the one of the disk Windows is on. It stays blank if the app cannot tell which disk that is.
- **SSD card**: starts on the drive Windows is on. With the arrows you step through every other drive in the PC, with or without a drive letter: its disk number (the same one Disk Management shows), letters, model, size, temperature, read, write and busy now, average, lowest and highest, and its own health report (SMART): GOOD, CAUTION or BAD, and how much of its life is left where the drive says so. The counter turns amber or red when a drive that is not on screen needs attention. Every drive is checked once at start and after a Refresh; after that only the Windows drive and the one on screen are read, so idle drives can sleep. Many USB sticks and some USB enclosures do not pass SMART on and show "not available". The SSD test always uses the Windows drive.
  CAUTION and BAD mean it is time to back up and plan a new drive. They do not change the STABLE or FAIL result. It needs the admin prompt, and drives behind some RAID or USB controllers show "not available".
- **Memory card**: gigabytes and percent used, which of the six patterns is being written or checked, speed (MT/s) and the temperature of the hottest stick, if it has a sensor
  (see **RAM temperature: DDR4 and DDR5**).
- **Video memory card**: gigabytes and percent used, the type (such as GDDR6X) and temperature where the card reports them, and the progress of the video memory test.
- **Sensors**: every temperature the app found, with the lowest and highest. The dot is green, amber where the warning starts and red at the limit. If something is missing, a button here turns the sensors on or installs the driver.
- **Performance**: the result of this or the last run; see **Stable or not**.
- **Live radar**: the same workers; fast ones sit near the centre, slow ones near the edge, red ones made an error.
  On Intel chips with efficiency cores, those cores normally sit further out.
- **Live log**: everything the app does and finds, as it happens. Scroll back with the mouse wheel; **Back to live** returns to the newest line. Filter by All, Memory or Errors; the RAM line shows the address being worked on right now.
- **PC Load Letter Session Activity**: CPU load, GPU load and a red mark for every error.

**Settings** is the tab on the dashboard's right edge (or the Settings button). It opens beside the dashboard and closes when a
test starts. It holds:
- **Skin**, and the same test choices as under the cards
- **Memory to test**: how much of the free memory the memory test fills, 50% unless you change it
- **Run for**: any length up to 24 hours, in minutes
- **Stop if CPU hits** and **Stop if GPU hits**: the heat limits, 95°C and 90°C unless you change them
- the buttons for **the CPU temperature driver**, explained further down
- **History charts**: larger charts of CPU use, memory use and temperatures over the last five minutes; point at a line to read a value
- **Check for updates when the app opens**, and **Check now**: see **Updates** below
- **Export Specs**, **Logs**, **About PC Load Letter** (what changed in each version) and **Credits** (everyone whose work is in the app)

The dashboard opens in the middle of the screen, or as far left of it as needed for an open drawer to fit beside it.

Below the Settings tab are the **POWER** and **FANS** tabs, described further down.

**3D TEST** is the bottom tab (or the 3D button). It opens when a test starts and closes when it ends. Closing it during a test
only hides the printer: the graphics card keeps working. Before a test it lets you pick the 3D level. On a small screen the drawers open over
the dashboard, and only one at a time if they do not fit.

## Updates
On Windows, the app asks this project's GitHub page for the newest version when it opens. If there is one, a window shows what is new.
Nothing is downloaded until you press **Update now**. The app then downloads the new version, compares it with the SHA-256 that GitHub gives for it, puts it in
place of the old one and opens again. Your settings and logs stay.

- It only asks which version is the newest. Nothing about you or your PC is sent, beyond what any visit to a web page shows, such as your IP address.
- To turn it off, untick **Check for updates when the app opens** in Settings. **Check now** still works.
- Without internet the app works as always, and Settings says to connect to check for updates.
- It never looks or updates while a test runs.

## Languages
The drop-down next to **Refresh** changes the language of the app at once, also while a test runs, and the app remembers it.
English is the default. Also included: Español, Français, Deutsch, Português, Русский, 中文 (simplified Chinese), 日本語 and العربية.
The last entry, in dots, is **Neuralese**: a joke language in which every word is a pattern of dots, and always the same one. The other names in the list and the names of the skins stay readable, so there is always a way back.

These stay in English in every language, so that support can read them wherever they come from: the saved log and CSV files, Export Specs,
sensor and drive names as the hardware gives them, and technical messages from the sensors and from Windows.

The translations were made by Claude.Ai. If a word is wrong or odd in your language, please write to support@logisticsct.com.
They are all in one text file, `src/Languages.txt`; one line holds one text in all nine languages.

## Export Specs
**Settings > Export Specs** saves a plain text file where you choose, and opens it. From top to bottom it holds:
1. PC Load Letter and its version, the hostname, the PC's local IP address and the date
2. PC specs: Windows, computer and motherboard, BIOS, processor, every memory stick, graphics, drives, network and sound
3. every installed app with its version and maker, then the apps from the Microsoft Store
4. test results: the latest test in full, with how long it ran, and up to 20 earlier ones. They come from the saved logs, so
   deleting the logs removes them here too

The file names the PC, its serial number and everything installed on it, so think about who you send it to. Opening it turns
the dashboard's **Pin** off, because a pinned dashboard would cover it.

## Power
The **POWER** tab on the right edge (or the **Power** button) shows:
- **Watts**: the whole PC if something measures it, otherwise the CPU and graphics card added together. The card says which.
- **12V, 5V and 3.3V rails**: **OK** within 5% of the right voltage (the ATX rule), else **LOW** or **HIGH**. More than 20% off is marked
  **bad reading**, because a PC with such a voltage would not be running.
- **Every power sensor found**: watts (W), volts (V) and amps (A) of the power supply, motherboard, processor, graphics card, DDR5 memory
  and battery, with the lowest and highest. Scroll for more. During a test they cover that test.

It can stay open beside the 3D test, so you can watch the rails sag under load. The rails and watts are also saved in each run's log and `.csv`.

**What to expect**
- The switch for the **Power swing test** is at the top of this drawer.
- **Whole-PC watts** need a power supply with a USB data port that the app knows, such as Corsair HXi and RMi models or the MSI MEG Ai1300P,
  connected to a USB header. Laptops show it while running on battery. Other PCs have no sensor for it; a wall-plug meter is the way to measure it.
- **Rails** come from the power supply if it reports them, otherwise from a chip on the motherboard. Laptops usually have none.
- **(est.)** means the app does not know this exact board. The chip then reports 12V and 5V as unnamed, scaled-down voltages, and the app works
  them out from the way that maker usually wires its boards. It only shows them if both came out near 12V and 5V when the app opened, but compare them
  with your BIOS screen once before you rely on them.
- **No 12V or 5V at all?** The live log has a line starting "motherboard" with the board model, the chip and its raw voltages. Send that line
  to support@logisticsct.com and the board can be added.
- Motherboard readings can be off by a few percent. If one looks wrong, check it with a multimeter before you blame the power supply.
- A LOW or HIGH rail does not stop a test or make it FAIL.
- Motherboard and processor readings need the CPU temperature driver.

## Fans
The **FANS** tab (or the **Fans** button) lists every fan and pump that reports its speed in RPM, with its lowest and highest:
- on the motherboard: CPU, chassis and system fans, and water-cooling pumps
- on the graphics card and in power supplies with a USB data port
- on USB fan controllers and coolers that the app knows, from makers such as Aqua Computer, Arctic, MSI, NZXT and Razer

**STOPPED** in amber means a motherboard fan was turning and is not any more. Graphics cards and some power supplies stop their fans on
purpose when they are cool. A stopped fan does not end a test or make it FAIL. The speeds are also saved at the end of each run's log.

**If a fan is missing**
- Fans that get their power straight from the power supply or a simple hub have no speed signal. A hub usually reports one fan for all of them.
- Motherboard fans need the CPU temperature driver, and a board that is supported. Many laptops do not report their fans.
- A motherboard header that never turned a fan is left out, because most likely nothing is plugged in.
- The app only reads fans and never changes their speed. The library it uses would set the fans of an **NZXT GRID+ V3** to 40%, so if one
  is connected, the app leaves all USB fan controllers and coolers alone and says so in the log.
- To find older fan controllers, the app briefly talks to some USB serial adapters when it opens.
- Close the maker's own program (NZXT CAM, iCUE and so on) if readings come and go: two programs can get in each other's way.

## Skins
**HP Inkjet** (default), **Graphite**, **Dark Mode** (pure black with orange, and a black printer), **Original Purple**, **Christmas**, **Billiam Mode** (hacker green, with falling code), **Raccoon** (a moonlit forest behind glass cards, with raccoons looking over them) and **Louie Mode** (pyramids at dusk, hieroglyphs, Dobermans dressed as pharaohs, some showing their teeth, and one of them chasing a stampede of chicken drumsticks), **Neuralese** (a glowing neural network, with every word in dots), **Neuralese English** (the same look with English words), **Pepe** (neon pyramids, and Pepe behind the cards), **Soyjak** (yellow rays, thick outlines, and Soyjaks running along the cards) and **Boomer** (a computer from 1998, with a line of news and mowers driving over the cards). The choice is remembered and also colours the 3D window, from
the next test on. Christmas adds a hat and snow to the 3D scene, which makes it a little heavier: compare frame rates on the same skin.
In **Louie Mode** the 3D printer makes way for Louie, a Doberman in a tuxedo and a gold collar, modelled after the real one. He sits between two obelisks with a pyramid behind him. Now and then he snarls.

In **Raccoon** the 3D printer makes way for a raccoon eating pizza in a trash can and her two kits. That scene is more than twice as heavy as the printer,
so expect a lower FPS at the same level.
The two Neuralese skins bring their own words. The next skin you pick gives your own language back. For another language on the Neuralese look, pick it next to **Refresh**.
In **Pepe** the 3D printer makes way for Pepe on an altar in front of a temple, with worshippers bowing and Soyjaks running around him. In **Soyjak** it is the Soyjak with the pacifier, and the runners again.
In **Boomer** it is a cookout in the back yard around a Windows 95 box, with mowers going round. That scene is heavier than the printer, so expect a lower FPS at the same level.
To add a skin, add an entry in `src/Skins.cs`.

## The CPU temperature driver
Windows does not let ordinary programs read the CPU temperature, so the app uses a small signed driver called
[PawnIO](https://pawnio.eu) by namazso. Its official installer (version 2.2.0) is inside the exe, unchanged.

**What happens by itself**
1. When you open the app and accept the admin prompt, it checks whether PawnIO is installed.
2. If it is missing, the app installs it silently. No clicks and no restart are normally needed.
3. When you close the app, it removes the driver again.

- A PawnIO that was already on the PC is left alone, because another program put it there.
- If the PC crashes during a test, the driver stays behind until the app is next opened and closed.

**Your controls, in Settings**
- **Keep the CPU temp driver installed**: tick it to leave the driver in place when the app closes, for example because FanControl or
  another monitoring program uses it too.
- **Install driver**: installs it now.
- **Remove driver**: removes it now, whoever installed it, so other programs that use it lose their readings. It stays off until you
  install it or open the app again.

**What needs it**: CPU temperature and power, RAM temperature, motherboard fan speeds, the 12V, 5V and 3.3V rails, and most motherboard temperatures.
**What works without it**: the stress test itself, CPU load and speed, RAM use and speed, drive activity, and usually graphics card and SSD temperatures.
Without a CPU temperature, the heat limit only watches the graphics card (and the SSD while it is being tested).

**If it does not install**
- Click **Show CPU temps: install driver** in the Sensors card. That runs the normal installer, which shows what is wrong.
- Some anti-cheat and antivirus programs block drivers like this one.
- If you said no to the admin prompt, click **Turn on temps** in the Sensors card.

## RAM temperature: DDR4 and DDR5
The app can only show a RAM temperature if the sticks have a sensor built in.

| Memory | Sensor in the stick | What to expect |
| --- | --- | --- |
| DDR5 | Normally yes; it is part of the DDR5 design | Usually works |
| DDR4 | Optional, and most ordinary sticks leave it out. Some server (ECC) and high-end gaming kits have one | Often nothing to read |
| DDR3 and older | Rare | Usually nothing to read |

No setting or driver can add a sensor that is not there. Even with a sensor, the motherboard or its BIOS can block the reading.

When there is no reading, the Memory card shows only the RAM speed, and a line in the live log says why:

| The log says "no RAM temperature:" and then | Meaning |
| --- | --- |
| none of these sticks has a sensor | The app found your sticks and they gave no temperature. Nothing to fix |
| the sticks could not be reached through this motherboard | The board or BIOS did not let the app talk to the sticks. Please report it with your motherboard model |
| it needs the same driver as the CPU temperature | PawnIO is not installed. See the section above |

With several sticks, the Memory card shows the hottest one and the Sensors card lists each of them. RAM temperature is only
shown and logged: it never stops a test. A missing one does not affect the memory test, which still checks every value.

## If any other temperature is missing
The live log has lines starting "Sensors:" that say which CPU was found, whether PawnIO is installed, and what went wrong.
The full text is saved in `sensors.txt` in the Logs folder.

## Bug reports
Email **[support@logisticsct.com](mailto:support@logisticsct.com)** with:
- what you were doing, what happened and what you expected
- the version (Settings > Credits), your Windows version, and the CPU, graphics card, motherboard and RAM
- a screenshot, if there is something to see
- these files from `Documents\PC Load Letter` (the **Logs** button opens it): the newest `run_...log` and `run_...csv`,
  plus `sensors.txt` and `app-errors.txt` if they are there

An **Export Specs** file covers most of that list.

The logs contain the PC's name, hardware names, readings and times. Have a look through them before you send them.

A **FAIL** is usually the PC and not a bug: it means the test caught an error. Report it if you think the result itself is wrong.

## CPU levels
| CPU level | Load per thread | Work |
| --- | --- | --- |
| Moderate (default) | about 50% | mixed math |
| High | 100% | mixed math |
| Max | 100% | the heaviest vector math the CPU has: AVX-512, or AVX2 |

Task Manager shows 100% for both High and Max; the difference is in watts and heat. The memory test also uses some CPU,
so total usage reads above 50% on Moderate while it runs.

## SSD levels
| SSD level | Test file | Work | Most it writes per run |
| --- | --- | --- | --- |
| Moderate | 4 GB | one worker, about half speed | 4 GB |
| High | 16 GB | 4 workers, full speed | 100 GB |
| Max | 32 GB | 8 workers, full speed | 500 GB |

Writing slowly wears any SSD, so after the limit the test only reads and checks. The file shrinks if needed to leave
10 GB free; below 11 GB free the test will not start.

## 3D levels
| 3D level | Render size | Rays per pixel | Textures | Free video memory filled |
| --- | --- | --- | --- | --- |
| Moderate (default) | 1536 x 1536 | 2 | 4K | up to 10% |
| High | 2560 x 2560 | 4 | 8K | up to 40% |
| Max (RTX 5090) | 3840 x 3840 | 8 | 16K | up to 75% |

Max means full power draw for the whole run. Stay near the PC the first time.

## agentglass
If [agentglass](https://github.com/SirAllap/agentglass) is running on the same PC, the top bar also shows how many AI coding
agents are working, how many need you, and the last 24 hours' cost. It only reads, only from this PC, and sends
agentglass's access token only after the server proves it is agentglass. Without agentglass nothing is shown.

## Build
The version number changes only when the owner decides to. It is in `InformationalVersion` and `AssemblyVersion` in `src/PCLoadMonitor.csproj`, and the top of this file.

With the .NET 10 SDK: `dotnet publish src -c Release -o .`
After changing `Printer.hlsl`, recompile each entry point into `src/Shaders` with Microsoft's fxc,
for example `fxc /T ps_5_0 /E ScenePS /Fo Shaders/ScenePS.cso Printer.hlsl` (`vs_5_0` for `FullscreenVS`).
`ScenePS` is the printer, `RaccoonPS` the raccoons, `LouiePS` Louie, `PepePS`, `SoyjakPS` and `BoomerPS` (in `Cutouts.hlsl`) the Pepe, Soyjak and Boomer scenes, `VramFillCS` and `VramCheckCS` (in `Vram.hlsl`, `cs_5_0`) the video memory test, and `CheckPS` the test picture, whose right answer is worked out in `src/TestPicture.cs`.

## Credits
Built with:
- [agentglass](https://github.com/SirAllap/agentglass) by David Pallares (SirAllap): the look of the dashboard (MIT)
- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) by LibreHardwareMonitor contributors: temperatures, clocks, voltages, power, fan speeds and motherboard wiring (MPL-2.0)
- [PawnIO](https://github.com/namazso/PawnIO) by namazso [@namazso](https://x.com/namazso): the CPU temperature driver (GPL-2.0)
- [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) by namazso [@namazso](https://x.com/namazso): what the driver reads the CPU with (LGPL-2.1)
- [DiskInfoToolkit](https://github.com/Blacktempel/DiskInfoToolkit) by Florian K. (Blacktempel): SSD temperature and SMART health (MPL-2.0)
- [CrystalDiskInfo](https://github.com/hiyohiyo/CrystalDiskInfo) by hiyohiyo: what DiskInfoToolkit's drive health is based on (MIT)
- [RAMSPDToolkit](https://github.com/Blacktempel/RAMSPDToolkit) by Florian K. (Blacktempel): memory module sensors (MPL-2.0)
- [BlackSharp](https://github.com/Blacktempel/BlackSharp) by Florian K. (Blacktempel): used by the two toolkits above (MPL-2.0)
- [HidSharp](https://software.seekye.com/hidsharp) by James F. Bellinger: USB power supplies and fan controllers (Apache-2.0)
- [Mono.Posix](https://github.com/mono/mono) by Microsoft and the Mono project: used by LibreHardwareMonitor (MIT)
- [DejaVu Sans](https://github.com/dejavu-fonts/dejavu-fonts) by the DejaVu fonts team, based on Bitstream's Vera: the dots and math signs of Neuralese (Bitstream Vera license)
- [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) by Amer Koleci and contributors [@AmerKoleci](https://x.com/AmerKoleci): Direct3D for the 3D printer (MIT)
- [Vortice.Mathematics](https://github.com/amerkoleci/Vortice.Mathematics) by Amer Koleci and contributors [@AmerKoleci](https://x.com/AmerKoleci): math for the 3D printer (MIT)
- [SharpGenTools](https://github.com/SharpGenTools/SharpGenTools) by Alexandre Mutel, Jeremy Koritzinsky, Amer Koleci [@xoofx](https://x.com/xoofx) [@AmerKoleci](https://x.com/AmerKoleci): used by Vortice (MIT)
- [.NET](https://github.com/dotnet/dotnet) by Microsoft and contributors [@dotnetfdn](https://x.com/dotnetfdn): what the app is built with (MIT)
- Billiam: Creator of Billy 11 - the most advanced Windows 11 installer
- Office Space (1999), written and directed by Mike Judge, 20th Century Fox: where the app's name comes from

PawnIO's official signed installer (https://pawnio.eu) is included unchanged.
The Mac version is built with other projects; they are credited in the [Mac README](mac/README.md), with their license texts in [mac/pack/THIRD-PARTY.txt](mac/pack/THIRD-PARTY.txt).
The same goes for the Linux version: [Linux README](linux/README.md) and [linux/pack/THIRD-PARTY.txt](linux/pack/THIRD-PARTY.txt).

Not affiliated with or endorsed by HP or any project above. The printer model is hand-made and carries no HP logo.

Languages: translations by Claude.Ai Opus 5.6. The language support uses no other project's code; the letters come from the fonts in Windows.

Constructed by Claude.Ai Opus 5.6  
Ben@LogisticsCT // [@LogisticsCT](https://x.com/LogisticsCT)
