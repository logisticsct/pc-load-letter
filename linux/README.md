# PC Load Letter for Linux
Version 1.0.2c. A stress test and hardware monitor for PCs, the sister of the Windows and Mac versions. Stable or not: no score.

New, and still being tested. Made for **Ubuntu 22.04 or newer** (64-bit Intel or AMD, with a desktop); other recent distributions should work too.

## Start it
Nothing to install.
1. Right-click `PCLoadLetter-1.0.2c-linux-x64.tar.gz` and choose **Extract**.
2. Open the new `PCLoadLetter` folder, right-click the file **PCLoadLetter** and choose **Run as a Program**.

Or in a terminal:

    tar xzf PCLoadLetter-1.0.2c-linux-x64.tar.gz
    ./PCLoadLetter/PCLoadLetter

Keep the files in the folder together.

### Why it asks for your password
Linux shows drive health (SMART) and the processor's power to administrators only. When the app starts, Linux's own window asks for your password for that; the app never sees the password.
Only a small part of the app that reads sensors runs as administrator. It changes nothing on the PC, and it ends when you close the app.
**You can press Cancel.** Everything else still works, tests included.

## Using it
Nothing runs until you press **START**. Memory, CPU and the 3D test start at Moderate, the SSD test is off, and the run time is 10 minutes.
Plug a laptop into power for a long test.

- **CPU**: every thread works out sums with a known answer, and every answer is checked. Moderate is busy half of the time, High all of the time, Max adds the heaviest math of the chip (AVX2 or AVX-512).
- **Memory**: fills free memory (half of it unless you change that) with six patterns and reads every byte back. It stops at 92% in use.
- **3D GPU**: draws the ray-traced printer with Vulkan and shows it in the drawer. Louie and the raccoons have their own scenes.
- **SSD**: writes a test file, reads it back and checks every byte. It only tests the drive your home folder is on. Moderate writes 4 GB, High at most 100 GB and Max at most 500 GB per run. Writing wears a drive a little, so it is off unless you turn it on.
- **STABLE** means that everything you chose ran and made no error. **FAIL** means a wrong result. **TOO HOT** means that the heat limit was reached. **INCOMPLETE** means that something did not get to run. Each part shows its own OK or FAIL.
- **Drawers** on the right: Settings, Power, Fans and the 3D test. Esc closes them.
- **SSD card**: the arrows step through every drive, with its SMART health where the drive or its enclosure gives it. Most USB enclosures do not.
- **Refresh** looks for sensors and drives again. **Pin** keeps the window on top; it is off at first.
- **Skins** (HP Inkjet, Graphite, Dark Mode (pure black with orange, and a black printer), Original Purple, Christmas, Billiam Mode, Raccoon and Louie Mode), **Export Specs**, **Credits** and the history charts are in Settings.

## Languages
The drop-down next to **Refresh**: English (default), Español, Français, Deutsch, Português, Русский, 中文 (simplified Chinese), 日本語 and العربية. The app remembers it.
Saved logs, Export Specs and sensor names stay in English so that support can read them.
The translations were made by Claude.Ai. If a word is wrong or odd in your language, please write to support@logisticsct.com.

## What you can expect to see
It installs no driver. It reads what the drivers in your Linux offer:
- **CPU temperature and speed**: Intel and AMD, on nearly every PC.
- **Graphics**: AMD and Intel cards with the drivers in Linux, NVIDIA cards with NVIDIA's own driver (Ubuntu: **Additional Drivers**). Graphics built into an Intel processor have no temperature of their own.
- **Fans, main board temperatures and voltages**: only if Linux has a driver for the board's monitoring chip and has loaded it. If the Fans drawer is empty, this often helps: `sudo apt install lm-sensors`, then `sudo sensors-detect`, then restart. Voltages are shown only where the driver knows what they are.
- **RAM temperature**: DDR5, and DDR4 sticks that have a sensor, if Linux has loaded its driver for them.
- **Whole-PC watts**: on a laptop running on its battery.
- **Drive health**: NVMe and SATA drives, and many USB enclosures; needs the password. Hard drives that have stopped spinning are left asleep.

The heat limit starts at 90°C. You can set 60 to 115°C.
If the 3D test cannot start, install the Vulkan driver (`sudo apt install mesa-vulkan-drivers`, or NVIDIA's own driver). The app says so and calls the result INCOMPLETE, not FAIL.
Faults that Linux itself records during a test (processor, memory, graphics or drive) count as errors. For that your account must be allowed to read the system log, as the first account on Ubuntu is.

## Logs
`~/.local/share/PC Load Letter/Logs` (the **Logs** button opens it): a `.log` and a `.csv` for each run.

## Bug reports
Write to **support@logisticsct.com** with the newest `.log`, the PC's model or main board, and your Linux version. The log lists which sensors were found.

## Remove it
Delete the folder. Leftovers: `~/.local/share/PC Load Letter`.

## Build
The .NET 10 SDK builds it, on Linux:

    linux/pack/pack.sh <work folder> <folder for the tar.gz> LICENSE

The window, the tests and the drawing are shared with the Mac version in `mac`, and the skins and languages with Windows in `src`. This folder holds what only Linux has: its sensors, drives and system log.

## Credits
- [agentglass](https://github.com/SirAllap/agentglass) by David Pallares (SirAllap): the look of the dashboard (MIT)
- [lm-sensors](https://github.com/lm-sensors/lm-sensors) and the hwmon developers of the Linux kernel: how to read temperatures, fans and voltages (GPL-2.0)
- [smartmontools](https://github.com/smartmontools/smartmontools) by Bruce Allen, Christian Franke, Geoffrey Keating, Alex Samorukov and others: how to read drive health (SMART) on Linux (GPL-2.0)
- [NVML](https://developer.nvidia.com/management-library-nvml) by NVIDIA: NVIDIA card readings; it comes with the card's own driver, not with this app
- [Avalonia](https://github.com/AvaloniaUI/Avalonia) by AvaloniaUI and contributors: the Linux window (MIT)
- [SkiaSharp](https://github.com/mono/SkiaSharp) by Microsoft and contributors: everything drawn on the dashboard (MIT)
- [Skia](https://skia.org) by Google and contributors: the drawing engine inside SkiaSharp (BSD)
- [HarfBuzz](https://github.com/harfbuzz/harfbuzz) by Behdad Esfahbod and contributors: text shaping, such as joined Arabic letters (MIT)
- [Tmds.DBus](https://github.com/tmds/Tmds.DBus) by Tom Deseyn, Alp Toker and contributors: how Avalonia talks to the desktop (MIT)
- [Silk.NET](https://github.com/dotnet/Silk.NET) by .NET Foundation and contributors: the bridge to the graphics for the 3D test (MIT)
- [wgpu](https://github.com/gfx-rs/wgpu) by The gfx-rs developers: runs the 3D test on Vulkan, with [wgpu-native](https://github.com/gfx-rs/wgpu-native) and the Rust libraries listed in `THIRD-PARTY.txt` (MIT or Apache-2.0)
- [DirectXShaderCompiler](https://github.com/microsoft/DirectXShaderCompiler) by Microsoft and contributors: prepared the 3D scenes for Linux (LLVM)
- [Cascadia Code](https://github.com/microsoft/cascadia-code) by Aaron Bell and Microsoft: the dashboard's typeface (SIL Open Font License)
- [Selawik](https://github.com/microsoft/Selawik) by Aaron Bell and Microsoft: the typeface of the titles (SIL Open Font License)
- [.NET](https://github.com/dotnet/dotnet) by Microsoft and contributors: what the app is built with (MIT)
- Billiam: Creator of Billy 11 - the most advanced Windows 11 installer
- Office Space (1999), written and directed by Mike Judge, 20th Century Fox: where the app's name comes from

Languages: translations by Claude.Ai Opus 5.6. Arabic letters are joined with HarfBuzz; Chinese, Japanese and Arabic use the fonts in Ubuntu.
The license texts are in `THIRD-PARTY.txt`; PC Load Letter itself is GPL-3.0 (`LICENSE`).
Not affiliated with or endorsed by Canonical, the Linux Foundation, HP or any project above. The printer model is hand-made and carries no HP logo.

Constructed by Claude.Ai Opus 5.6  
Ben@LogisticsCT // [@LogisticsCT](https://x.com/LogisticsCT)
