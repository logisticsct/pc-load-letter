# PC Load Letter for Mac
Version 1.0.3. A stress test and hardware monitor for Macs, the sister of the Windows version. Stable or not: no score.

## Which download?
Apple menu > **About This Mac**:
- it says **Chip: Apple M...** : `PCLoadLetter-1.0.3-mac-apple-silicon.zip`
- it says **Processor: ... Intel ...** : `PCLoadLetter-1.0.3-mac-intel.zip`

macOS 12 or newer. The 3D test is made for macOS 14 and newer; if it cannot start on yours, the app says so, calls the result INCOMPLETE instead of FAIL, and tests everything else.

## First start
The app is not signed with a paid Apple developer account, so macOS stops it the first time. You only do this once.
1. Double-click the zip and drag **PC Load Letter** into **Applications**.
2. Open it. macOS says it could not check the app. Click **Done** (not Move to Trash).
3. Open **System Settings > Privacy & Security**, scroll down to **Security**, and click **Open Anyway** next to PC Load Letter.
4. Confirm with **Open Anyway** and your password or Touch ID.

On macOS 12 to 14, right-click the app and choose **Open** instead of steps 2 to 4.
If macOS says the app is damaged, open **Terminal**, paste this line and press Return:

    xattr -dr com.apple.quarantine "/Applications/PC Load Letter.app"

It installs no driver and never needs an administrator password while running.

## Using it
Nothing runs until you press **START**. Memory, CPU and the 3D test start at Moderate, the SSD test is off, and the run time is 10 minutes.
Plug the Mac into power for a long test.

- **CPU**: every thread works out sums with a known answer, and every answer is checked. Moderate is busy half of the time, High all of the time, Max adds the heaviest math of the chip (NEON on Apple silicon, AVX2 or AVX-512 on Intel).
- **Memory**: fills free memory (half of it unless you change that) with six patterns and reads every byte back. It stops at 92% in use.
- **3D GPU**: draws the ray-traced printer on Metal and shows it in the drawer. Louie and the raccoons have their own scenes. A few times a second the chip also draws a small test picture, out of sight, that has one right answer; any wrong point in it is an error.
- **Video memory** (off unless you turn it on): runs the same six patterns through about 80% of the graphics card's free memory, on the card itself. One wrong bit is a FAIL. On Apple silicon and Intel graphics the video memory is the Mac's own RAM, which the memory test covers, so it says "uses system RAM" and is skipped. It works on Macs with an AMD graphics card.
- **Power swing test** (off unless you turn it on, at the top of the **Power** drawer): the CPU and 3D tests jump between idle and full load together for about 10 minutes, to catch a weak power supply. **Save your work first: a weak Mac can shut off.** If that happens, the app says so the next time you open it. It never runs together with the SSD test.
- **SSD**: writes a test file, reads it back and checks every byte. It only tests the Mac's own drive. Moderate writes 4 GB, High at most 100 GB and Max at most 500 GB per run. Writing wears a drive a little, so it is off unless you turn it on.
- **STABLE** means that everything you chose ran and made no error. **FAIL** means a wrong result. **INCOMPLETE** means that something did not get to run. Each part shows its own OK or FAIL.
- **HEAT** in amber means a chip is at 100°C or more, or that heat is slowing it down. The test carries on, and the box goes back to STABLE when it recovers. **HEAT** in red is a result: 10 seconds of slowdown in a row, or 3 seconds at the limit (105°C, or 85°C for the SSD while it is tested). The app goes by what macOS says and by the signs: at least 12% slower than earlier in the run while the chip is close to its limit and has not cooled down. That is why it says "possible".
- **Drawers** on the right: Settings, Power, Fans and the 3D test. Esc closes them.
- **SSD card**: the arrows step through every drive, with its SMART health where the drive or its enclosure gives it. Most USB enclosures do not.
- **Refresh** looks for sensors and drives again. **Pin** keeps the window on top; it is off at first.
- **Skins** (HP Inkjet, Graphite, Dark Mode (pure black with orange, and a black printer), Original Purple, Christmas, Billiam Mode, Raccoon, Louie Mode, Neuralese (a glowing neural network with every word in dots), Neuralese English (the same look in English), Pepe and Soyjak), **Export Specs**, **Credits** and the history charts are in Settings.

## Moderate, High or Max?
All three levels check every result in the same way. The difference is how hard they push the Mac.

| | Moderate (default) | High | Max |
|---|---|---|---|
| **Best for** | A first look, or a quick check after a repair | A real stress test of an hour or more | The worst case for heat and power |
| **CPU** | Works about half the time | Works all the time | Works all the time on the math that draws the most power (NEON on Apple silicon, AVX2 or AVX-512 on Intel) |
| **3D GPU** | 1536 x 1536, 2 rays per pixel, textures up to 4K, up to about 10% of the free video memory | 2560 x 2560, 4 rays, up to 8K, up to about 40% | 3840 x 3840, 8 rays, up to 16K, up to about 75% |
| **SSD** (off by default) | A 4 GB file, writes at most 4 GB | A 16 GB file, writes at most 100 GB | A 32 GB file, writes at most 500 GB |

- **A simple plan for a new or repaired Mac:** Moderate for a first look, then High for an hour. Use Max to prove the cooling, and expect a HEAT warning on small coolers and laptops.
- **Moderate still works the graphics card hard.** The 3D test always draws as fast as it can, so the card can sit near 100% at any level. Higher levels make each picture heavier and use more video memory.
- **Memory has no levels.** It is on or off, and fills half of the free memory unless you change that in Settings.

## Languages
The drop-down next to **Refresh**: English (default), Español, Français, Deutsch, Português, Русский, 中文 (simplified Chinese), 日本語 and العربية. The app remembers it. The last entry, in dots, is Neuralese, a joke language; the other names in the list stay readable.
Saved logs, Export Specs and sensor names stay in English so that support can read them.
The translations were made by Claude.Ai. If a word is wrong or odd in your language, please write to support@logisticsct.com.

## What is different from Windows
- Macs run hot by design and slow themselves down at about 100 to 105°C, so the warning starts at 100°C and the limits for the CPU and the graphics chip at 105°C. You can set each from 60 to 115°C.
- Laptops show the battery in the Power drawer: charge, health, cycles, and the watts of the whole Mac where it can be read.
- macOS decides which core a worker runs on. On M-series chips with fast and small cores, some workers are slower than others. That is normal.
- What can be read differs by model. Apple publishes no list of its sensors, so some may be missing or carry a general name such as "CPU hottest". A MacBook Air has no fan, so its Fans drawer is empty.

## Logs
`~/Library/Logs/PC Load Letter` (the **Logs** button opens it): a `.log` and a `.csv` for each run.

## Bug reports
Write to **support@logisticsct.com** with the newest `.log`, the Mac's model and its macOS version. The log lists which sensors were found.

## Remove it
Drag the app to the Trash. Leftovers: `~/Library/Logs/PC Load Letter` and `~/Library/Application Support/PC Load Letter`.

## Credits
- [agentglass](https://github.com/SirAllap/agentglass) by David Pallares (SirAllap): the look of the dashboard (MIT)
- [macmon](https://github.com/vladkens/macmon) by vladkens: how to read Apple silicon: temperatures, power and speeds (MIT)
- [mactop](https://github.com/metaspartan/mactop) by Carsen Klock: power readings on the newest macOS, by way of macmon (MIT)
- [Stats](https://github.com/exelban/stats) by Serhiy Mytrovtsiy (exelban): what each Mac sensor is called, and how to read it (MIT)
- [smartmontools](https://github.com/smartmontools/smartmontools) by Bruce Allen, Christian Franke, Geoffrey Keating, Alex Samorukov and others: how to read drive health (SMART) on a Mac (GPL-2.0)
- [Avalonia](https://github.com/AvaloniaUI/Avalonia) by AvaloniaUI and contributors: the Mac window (MIT)
- [SkiaSharp](https://github.com/mono/SkiaSharp) by Microsoft and contributors: everything drawn on the dashboard (MIT)
- [Skia](https://skia.org) by Google and contributors: the drawing engine inside SkiaSharp (BSD)
- [HarfBuzz](https://github.com/harfbuzz/harfbuzz) by Behdad Esfahbod and contributors: text shaping, such as joined Arabic letters (MIT)
- [MicroCom](https://github.com/kekekeks/MicroCom) by Nikita Tsukanov: how Avalonia talks to macOS (MIT)
- [Tmds.DBus](https://github.com/tmds/Tmds.DBus) by Tom Deseyn, Alp Toker and contributors: comes with Avalonia (MIT)
- [Silk.NET](https://github.com/dotnet/Silk.NET) by .NET Foundation and contributors: the bridge to the graphics for the 3D test (MIT)
- [wgpu](https://github.com/gfx-rs/wgpu) by The gfx-rs developers: runs the 3D test on Metal, with [wgpu-native](https://github.com/gfx-rs/wgpu-native) and the Rust libraries listed in `THIRD-PARTY.txt` (MIT or Apache-2.0)
- [DirectXShaderCompiler](https://github.com/microsoft/DirectXShaderCompiler) by Microsoft and contributors: prepared the 3D scenes for the Mac (LLVM)
- [Cascadia Code](https://github.com/microsoft/cascadia-code) by Aaron Bell and Microsoft: the dashboard's typeface (SIL Open Font License)
- [DejaVu Sans](https://github.com/dejavu-fonts/dejavu-fonts) by the DejaVu fonts team, based on Bitstream's Vera: the dots and math signs of Neuralese (Bitstream Vera license)
- [Selawik](https://github.com/microsoft/Selawik) by Aaron Bell and Microsoft: the typeface of the titles (SIL Open Font License)
- [apple-codesign](https://github.com/indygreg/apple-platform-rs) by Gregory Szorc: seals the app so that macOS will run it (MPL-2.0)
- [.NET](https://github.com/dotnet/dotnet) by Microsoft and contributors: what the app is built with (MIT)
- Billiam: Creator of Billy 11 - the most advanced Windows 11 installer
- Office Space (1999), written and directed by Mike Judge, 20th Century Fox: where the app's name comes from

Languages: translations by Claude.Ai Opus 5.6. Arabic letters are joined with HarfBuzz; Chinese, Japanese and Arabic use the fonts in macOS.
The license texts are in `THIRD-PARTY.txt`; PC Load Letter itself is GPL-3.0 (`LICENSE`).
Not affiliated with or endorsed by Apple, HP or any project above. The printer model is hand-made and carries no HP logo.

Constructed by Claude.Ai Opus 5.6  
Ben@LogisticsCT // [@LogisticsCT](https://x.com/LogisticsCT)
