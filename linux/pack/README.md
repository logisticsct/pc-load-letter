# PC Load Letter for Linux
Version 1.0.3. A stress test and hardware monitor for PCs, the sister of the Windows and Mac versions. Stable or not: no score.

New, and still being tested. Made for **Ubuntu 22.04 or newer** (64-bit Intel or AMD, with a desktop); other recent distributions should work too.

## Start it
Nothing to install.
1. Right-click `PCLoadLetter-1.0.3-linux-x64.tar.gz` and choose **Extract**.
2. Open the new `PCLoadLetter` folder, right-click the file **PCLoadLetter** and choose **Run as a Program**.

Or in a terminal:

    tar xzf PCLoadLetter-1.0.3-linux-x64.tar.gz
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
- **3D GPU**: draws the ray-traced printer with Vulkan and shows it in the drawer. Louie and the raccoons have their own scenes. A few times a second the chip also draws a small test picture, out of sight, that has one right answer; any wrong point in it is an error.
- **Video memory** (off unless you turn it on): runs the same six patterns through about 80% of the graphics card's free memory, on the card itself. One wrong bit is a FAIL. Graphics built into the processor use the system RAM, which the memory test covers, so there it says "uses system RAM" and is skipped.
- **Power swing test** (off unless you turn it on, at the top of the **Power** drawer): the CPU and 3D tests jump between idle and full load together for about 10 minutes, to catch a weak power supply. **Save your work first: a weak PC can shut off.** If that happens, the app says so the next time you open it. It never runs together with the SSD test.
- **SSD**: writes a test file, reads it back and checks every byte. It only tests the drive your home folder is on. Moderate writes 4 GB, High at most 100 GB and Max at most 500 GB per run. Writing wears a drive a little, so it is off unless you turn it on.
- **STABLE** means that everything you chose ran and made no error. **FAIL** means a wrong result. **INCOMPLETE** means that something did not get to run. Each part shows its own OK or FAIL.
- **HEAT** in amber means the CPU is at 90°C or more, the graphics card at 85°C or more, or that heat is slowing one of them down. The test carries on, and the box goes back to STABLE when it recovers. **HEAT** in red is a result: 10 seconds of slowdown in a row, or 3 seconds at the limit (CPU 95°C, graphics card 90°C, SSD 85°C while it is tested). NVIDIA cards and Intel processors say themselves when heat slows them down. For the others the app goes by the signs: at least 12% slower than earlier in the run while the chip is close to its limit and has not cooled down. That is why it says "possible".
- **Drawers** on the right: Settings, Power, Fans and the 3D test. Esc closes them.
- **SSD card**: the arrows step through every drive, with its SMART health where the drive or its enclosure gives it. Most USB enclosures do not.
- **Refresh** looks for sensors and drives again. **Pin** keeps the window on top; it is off at first.
- **Skins** (HP Inkjet, Graphite, Dark Mode (pure black with orange, and a black printer), Original Purple, Christmas, Billiam Mode, Raccoon, Louie Mode, Neuralese (a glowing neural network with every word in dots), Neuralese English (the same look in English), Pepe and Soyjak), **Export Specs**, **Credits** and the history charts are in Settings.

## Moderate, High or Max?
All three levels check every result in the same way. The difference is how hard they push the PC.

| | Moderate (default) | High | Max |
|---|---|---|---|
| **Best for** | A first look, or a quick check after a repair | A real stress test of an hour or more | The worst case for heat and power |
| **CPU** | Works about half the time | Works all the time | Works all the time on the math that draws the most power (AVX2 or AVX-512) |
| **3D GPU** | 1536 x 1536, 2 rays per pixel, textures up to 4K, up to about 10% of the free video memory | 2560 x 2560, 4 rays, up to 8K, up to about 40% | 3840 x 3840, 8 rays, up to 16K, up to about 75% |
| **SSD** (off by default) | A 4 GB file, writes at most 4 GB | A 16 GB file, writes at most 100 GB | A 32 GB file, writes at most 500 GB |

- **A simple plan for a new or repaired PC:** Moderate for a first look, then High for an hour. Use Max to prove the cooling, and expect a HEAT warning on small coolers and laptops.
- **Moderate still works the graphics card hard.** The 3D test always draws as fast as it can, so the card can sit near 100% at any level. Higher levels make each picture heavier and use more video memory.
- **Memory has no levels.** It is on or off, and fills half of the free memory unless you change that in Settings.

## Languages
The drop-down next to **Refresh**: English (default), Español, Français, Deutsch, Português, Русский, 中文 (simplified Chinese), 日本語 and العربية. The app remembers it. The last entry, in dots, is Neuralese, a joke language; the other names in the list stay readable.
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

The heat limits start at 95°C for the CPU and 90°C for the graphics card. You can set each from 60 to 115°C. Many Ryzen 7000 processors sit at 95°C by design under full load, and many Intel ones go to 100°C: if yours should run that hot, raise the CPU limit to 100.
If the 3D test cannot start, install the Vulkan driver (`sudo apt install mesa-vulkan-drivers`, or NVIDIA's own driver). The app says so and calls the result INCOMPLETE, not FAIL.
Faults that Linux itself records during a test (processor, memory, graphics or drive) count as errors. For that your account must be allowed to read the system log, as the first account on Ubuntu is.

## Logs
`~/.local/share/PC Load Letter/Logs` (the **Logs** button opens it): a `.log` and a `.csv` for each run.

## Bug reports
Write to **support@logisticsct.com** with the newest `.log`, the PC's model or main board, and your Linux version. The log lists which sensors were found.

## Remove it
Delete the folder. Leftovers: `~/.local/share/PC Load Letter`.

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
- [DejaVu Sans](https://github.com/dejavu-fonts/dejavu-fonts) by the DejaVu fonts team, based on Bitstream's Vera: the dots and math signs of Neuralese (Bitstream Vera license)
- [Selawik](https://github.com/microsoft/Selawik) by Aaron Bell and Microsoft: the typeface of the titles (SIL Open Font License)
- [.NET](https://github.com/dotnet/dotnet) by Microsoft and contributors: what the app is built with (MIT)
- Billiam: Creator of Billy 11 - the most advanced Windows 11 installer
- Office Space (1999), written and directed by Mike Judge, 20th Century Fox: where the app's name comes from

Languages: translations by Claude.Ai Opus 5.6. Arabic letters are joined with HarfBuzz; Chinese, Japanese and Arabic use the fonts in Ubuntu.
The license texts are in `THIRD-PARTY.txt`; PC Load Letter itself is GPL-3.0 (`LICENSE`).
Not affiliated with or endorsed by Canonical, the Linux Foundation, HP or any project above. The printer model is hand-made and carries no HP logo.

Constructed by Claude.Ai Opus 5.6  
Ben@LogisticsCT // [@LogisticsCT](https://x.com/LogisticsCT)
