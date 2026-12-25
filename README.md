# Total PC Stress Test

A small Windows tool that loads the processor and memory of a desktop or laptop and tells you in plain language whether the computer stayed stable.

**English** · [Česky](README.cs.md)

![Total PC Stress Test during a combined CPU and RAM test](docs/screenshot-stress-test.png)

*A short demonstration run that loads 3 of 12 processor threads and 1 GB of memory. By default the test loads every thread and nearly all free memory.*

Use it after fitting new or second-hand memory or a processor, after enabling XMP/EXPO or overclocking, or when a computer freezes or restarts for no clear reason. It is a single small program with nothing to install, and it does not need administrator rights. The interface comes in 14 languages, see [Language](#language).

> **Save your work before you start.** An unstable computer can freeze or restart during the test, and anything unsaved in other programs would be lost. The test also heats the processor strongly, so make sure the cooling works. The program has no temperature cut-off: it does not stop the test when the computer gets too hot, and on many computers it cannot even read the temperature. Protection against overheating is left to the processor and the BIOS, which slow the processor down or switch the computer off.

## What it does

- **CPU test**: every processor thread keeps computing tasks whose correct result is known in advance, and every result is checked. Each test thread is pinned to its own logical processor, so a wrong calculation is reported for a specific core. The load combines AVX floating point, integer and scalar floating-point work on small data, which produces the most heat, with work on large blocks of data, which exercises the processor, the memory controller and the RAM together. An error in the large data is reported separately, because its cause may be the core, the memory controller or the RAM.
- **RAM test**: takes the free memory, asks Windows to lock it so that it cannot be paged out to disk, and keeps writing patterns and reading them back on several threads: random data, all zeros and all ones, checkerboard, walking bit, and address as data. One pass is 27 sweeps over the memory. Every error is reported with its address, the value written and the value read. If Windows refuses to lock part of the memory, the log and the result say that the memory test was weaker.
- **Three modes**: CPU and RAM together, CPU only, or RAM only. Pick one, pick a duration (10 minutes to 8 hours, or until stopped) and press **Start test**. **Stop** ends the test early.
- **Light load**, one of the CPU load settings: the processor threads compute one after another, with pauses in between when nothing computes. A computer that is unstable only under a light, changing load, typically after undervolting the processor, often passes a full load and shows the error only here. The same calculations are checked and errors are reported the same way. This load does not heat the processor and does not replace the full load, and it runs without the RAM test.
- **Charts** like Windows Task Manager: total CPU load, the load of every processor thread, and memory in use, each with a percentage. The processor's clock frequency is shown as a number and as a second line in the CPU chart. If Windows gives no frequency for a moment, the last measured value stays for about 5 seconds.
- **Hardware errors logged by Windows** during the test (WHEA-Logger events) are counted and written to the log, with a note on what reported them where the event number tells: the processor, the memory, or the PCI Express bus. Records that are only informational are not counted.
- **Notes on heat and throttling.** During a test the program watches what Windows tells without a driver: the processor performance limit (the "% Performance Limit" counter; older Windows such as Windows 7 may not have it), Windows records that the computer's firmware is limiting the processor speed (Kernel-Processor-Power event 37), and a thermal zone that reports 90 °C or more. None of this is an error and none of it changes the verdict. It is a note beside the result: the load was lighter than it should be, or the cooling needs a check. Where Windows does not provide a figure, the note is left out.
- **A log saved to disk line by line.** An error is written to disk the moment the test finds it, so it is kept even if the computer freezes right after. If the computer freezes or restarts in the middle of a test, the next start tells you that the previous test did not finish and when it broke off.
- **Temperature**, but only if Windows provides one without a driver (an ACPI thermal zone). Many computers do not, desktops in particular, and the program then says so.

## Desktops and laptops

The tool works on both. On a laptop:

- **Plug in the charger.** On battery the processor does not run at full power, so the test is lighter, and the battery drains quickly. The program shows a notice while the computer runs on battery, repeats it in the dialog before the test, writes it to the log and mentions it in the result.
- **Sleep.** During a test the program asks Windows not to put the computer to sleep by itself. If the computer sleeps anyway, for example when the lid is closed, the time asleep is not counted in the test time, and the log and the result mention it.
- **A drop in frequency is normal.** Under full load a laptop commonly lowers the processor frequency to keep its temperature and power draw in check. That is not an error, but the load is then lighter. The program shows the drop above the CPU chart, on the CPU tile and as the orange line in the chart, writes it to the log and mentions it in the result.
- **Small screens.** On a low window, for example on a 1366×768 screen or with display scaling, the two big charts shrink or hide so that the per-thread charts still fit.
- Put the laptop on a hard surface so that its vents stay clear.

## Download and run

1. Download the file for your Windows from the [Releases](https://github.com/PetrMlejnek/total-pc-stress-test/releases) page: `TotalPcStressTest.exe` for Windows 10 and 11, `TotalPcStressTest-Win7.exe` for Windows 7.
2. Run it. No administrator rights are needed.
3. Choose what to test and for how long, and press **Start test**.

The files are not digitally signed. When you run a downloaded file, Windows may therefore show the warning "Windows protected your PC" (Microsoft Defender SmartScreen); **More info** and then **Run anyway** start the program. Smart App Control in Windows 11, where it is turned on, can block an unsigned program outright, and an antivirus program may warn about it too. If you would rather not run a downloaded file, build the program from the source, see [Building from source](#building-from-source).

Requirements: Windows 7 or newer, 64-bit or 32-bit. With the right file there is nothing to install: each file uses the .NET Framework that its Windows already has. There are two files, and each serves both 64-bit and 32-bit Windows:

- `TotalPcStressTest.exe` for Windows 10 and 11. It uses .NET Framework 4.x.
- `TotalPcStressTest-Win7.exe` for Windows 7. It is the same program built for .NET Framework 3.5, which Windows 7 has built in, so it is meant to run on a freshly installed Windows 7 without updates and without an internet connection.

`TotalPcStressTest.exe` should run on Windows 7 too, but only after .NET Framework 4.8 is installed there. The Windows 7 file in turn runs on Windows 10 and 11 only where the optional Windows feature ".NET Framework 3.5" is turned on; elsewhere Windows offers to install it. The Windows 7 file has been run on one real PC with 32-bit Windows 7. `TotalPcStressTest.exe` has not been tried on Windows 7 or on 32-bit Windows yet; see [Project status](#project-status).

On a processor without AVX the program leaves the AVX part of the load out and says so.

### On 32-bit Windows and on Windows 7

On 32-bit Windows the program runs as a 32-bit program. It does the same tests and checks the same results, with these limits:

- **At most about 1 GB of memory is tested at once**, however much is installed. A 32-bit program has only 2 GB of addresses for itself and for the memory it tests. The program measures how much fits, offers no more than that, and says so under the memory setting. On the development PC the limit came out between 1.0 and 1.2 GB.
- **The load is lighter.** Calculations with 64-bit numbers take a 32-bit program several steps each. In the checks the memory test moved between a third and a half as much data per second as the 64-bit program, and the large-data part of the CPU test roughly a sixth to a quarter. The AVX part works with 8 registers at a time instead of 16.
- A found error is as reliable as on 64-bit Windows: the expected results are the same and came out identical bit for bit.

Windows 7 offers a program less than newer Windows does:

- **No temperature.** Windows 7 has no thermal-zone counter, so the Temperature tile says that Windows does not provide it.
- **Frequency without turbo.** Windows 7 only tells what share of its maximum frequency the processor runs at, so the program shows the nominal frequency at most. A drop in frequency is still visible. On some computers Windows does not tell even that: on the one Windows 7 PC tried so far (a Pentium D), version 1.0.0 showed the frequency as unknown. From version 1.0.1 the program then takes the frequency from the Windows power information and says so in the log; changes in frequency may not show in that figure. On that Pentium D, version 1.0.1 showed 3.38 GHz this way.

The bottom line of the window shows the program's version and author. **Download updates** there opens the Releases page in your browser. To update, download the newer file and replace the old one; your settings and the logs are kept. The program itself never connects to the internet: it does not check for updates and sends nothing anywhere. The version is also written at the top of every saved report and of every log.

## How to test a computer

1. Save your work and close other programs.
2. Leave **CPU and RAM** selected. Choose 10 minutes for a first look. Before you trust new memory or a new BIOS setting, choose an hour or more.
3. Press **Start test** and confirm the warning.
4. Watch the **Result** and **Errors found** tiles. The test runs at a lower priority so that the computer stays usable, but expect it to respond slowly.
5. When the test ends, read the verdict under the progress bar. **Save report…** on the **Log** tab writes a text report with the computer's details, the result and the log.

Settings on the **Test** tab:

| Setting | What it does |
|---|---|
| **CPU load** | *Alternating* (recommended) switches between 20 seconds of maximum heat and 10 seconds of large data. Two other choices run only one of them. *Light load* lets one thread compute at a time, with pauses: work of 0.15 to 3 seconds, then a pause of 0.1 to 0.75 seconds, then the next thread. Choosing it switches the test to **CPU only**. |
| **Threads to load** | All of them by default. A lower number loads one thread on each core first. |
| **Stop at the first error** | Off by default. When on, the test ends as soon as it finds the first CPU or RAM error, and the result says so. Useful when tuning settings. |
| **Memory to test** | By default all free memory minus a reserve, and the program shows what share of the installed memory that is. You can enter a different amount. **Maximum** returns to the default. |

The reserve is left free so that Windows and other programs have memory to work with during the test; it does not guarantee that they keep responding. It is 5 % of the memory, at least 1 GB and at most 4 GB (512 MB on computers with 4 GB or less). On a computer with 1 or 2 GB of memory that leaves only a small part to test.

Because of the reserve, the memory chart and the **RAM in use** tile stay below 100 % during a test. They show how much memory is occupied in the whole computer, not how hard the test works: the part under test is written and verified in full, over and over.

## Understanding the result

| Result | What it means |
|---|---|
| **Errors** | An error found is a reliable finding: a sound computer always gets these calculations and memory writes right. The computer is not stable. Turn off XMP/EXPO and overclocking in the BIOS, check the cooling and the seating of the modules, and test the memory modules one at a time. An error in the large data of the CPU test may come from the processor, the memory controller or the RAM. |
| **No errors** | The verdict reads "No errors found in this test", and the line under it states the scope the test really had: how long it ran, how many processor threads it loaded and with which load, and how much memory it checked. Within that scope the computer worked correctly. That raises confidence, but it does not prove stability, and a test shorter than about an hour says in its result that it is too short to prove it. The result also names what the test did not cover: memory in use by Windows, threads left unloaded, the part that was not tested at all. The longer the test runs, the more it tells. The result also says when the test was lighter than it should be: on battery, with a lowered processor frequency, with memory that could not be locked, or when the computer slept. |
| **Caution** | The calculations were correct, but Windows logged hardware errors (WHEA) during the test. The hardware caught them by itself and as a rule corrected them. They may be reported by the processor or the memory, but also by the PCI Express bus or a device on it; the log says which for each record. Errors of the processor or the memory are a sign that the computer runs on the edge. |
| **Stopped** | The test was stopped before its time was up, with no error found until then. It tells less than a test that ran to the end. |
| **Failed** | The memory test could not start because Windows did not provide the memory, or the program itself failed. Most likely this is not a fault of the computer, although an unstable computer can also make a program fail. |

The log lists every error. For the CPU it gives the thread and core, the expected value and the value computed. For RAM it gives the address, the value written, the value read and the bits that differ. The first 50 CPU errors per thread and the first 200 RAM errors are listed in detail; the rest are only counted.

If the computer freezes, restarts or shows a blue screen during the test, that is a result too: it is not stable. On its next start the program reports that the previous test did not finish, when it started, when it last showed a sign of life, and what Windows recorded about it (an unexpected shutdown, a blue screen). The notice turns red and says that the computer is not stable only when Windows recorded an unexpected shutdown or a crash. A new start of Windows alone does not show that: the program may have been ended and the computer shut down properly afterwards.

![The window after a test that found errors](docs/screenshot-errors.png)

*Errors in this picture were injected on purpose with a development switch, to show how they are reported.*

## What a test under Windows cannot prove

- **Memory that Windows and running programs are using cannot be tested.** The program checks only the free part and shows what share of the installed memory that is. For a definite verdict on a memory module, use a tester that boots from a USB stick outside Windows, such as MemTest86 or Memtest86+. It sees all of the memory.
- **On 32-bit Windows at most about 1 GB is tested at once**, see [On 32-bit Windows and on Windows 7](#on-32-bit-windows-and-on-windows-7).
- **A pass is not proof.** Some faults show only after hours, at a certain temperature, or in a workload that no test reproduces.
- **The address of a memory error is an address inside the program.** Windows does not tell which module it lies on without a driver. Test the modules one at a time.
- **Core temperatures are not available** to a program without a driver. Watch them with the tool from the maker of your motherboard, laptop or processor.
- **The load uses AVX, but not AVX2, FMA or AVX-512.** A processor may draw more power, and get hotter, with those instructions than with this test.
- The graphics card, the disks and the power supply under graphics load are not tested.

## Language

The language selector is in the top right corner. The program comes in Czech, English, German, Spanish, French, Italian, Dutch, Polish, Brazilian Portuguese, Russian, Slovak, Ukrainian, Simplified Chinese and Japanese. On first start it follows the Windows display language; where it has no translation for that language, it uses English. Your choice is saved in `%LOCALAPPDATA%\TotalPcStressTest\settings.ini`.

Czech and English are written by the author. The other languages are machine translations that no native speaker has reviewed yet, so corrections are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md#translations). A text that a translation lacks is shown in English.

The log and the saved report are written in the language the program is set to.

## Light and dark look

The button with the half-filled circle in the top right corner, next to the language selector, switches between a light and a dark window. Its menu offers **Same as the system**, **Light** and **Dark**. Until you choose, the program follows the setting of Windows (Windows 10 and 11; older systems start light). Your choice is saved in the same `settings.ini`. The look cannot be changed while a test is running.

The dark title bar and dark scroll bars need Windows 10 version 1809 or newer; on older Windows these two parts stay light, because those systems have no dark version of them. Everything else in the window is dark there too.

## Files the program writes

Everything is in `%LOCALAPPDATA%\TotalPcStressTest`:

| File | Contents |
|---|---|
| `settings.ini` | The chosen language and look |
| `logs\` | One log per test, named by the date and time it started |
| `running.state` | Exists only while a test runs. It is how the next start recognises a test that did not finish. |

## Command line

| Option | What it does |
|---|---|
| `--lang <code>` | Uses the given language for this run, for example `--lang de`. |
| `--theme light`, `--theme dark` | Uses the given look for this run. |

Other options exist for development and testing. They are listed in [CONTRIBUTING.md](CONTRIBUTING.md).

## Building from source

No development tools are needed. The build uses the C# compiler that ships with Windows.

```
build.cmd
```

This produces `TotalPcStressTest.exe` next to the script, and `TotalPcStressTest-Win7.exe` as well if the computer has the .NET Framework 3.5 files (the Windows feature ".NET Framework 3.5"); without them the second file is skipped.

## Project status

Version 1.0.0 was the first release; version 1.0.1 adds a second source of the processor frequency for computers where Windows does not report it the usual way, and keeps the last measured frequency over a short gap. Nearly all checks were made on one desktop PC (AMD Ryzen 5 5600X, 32 GB DDR4, 64-bit Windows 11) with short runs: at most 20 seconds, at most half of the processor threads and at most about 1 GB of memory. On 2026-12-25 two computers also ran a full one-hour test of version 1.0.1, both without errors: that desktop PC, with all 12 threads and 19.7 GB of memory, and an old PC with 32-bit Windows 7 (Pentium D 3.40 GHz, 1.5 GB of memory, a 1024×768 screen), with the Windows 7 file. Both ran builds of version 1.0.1 made before its last changes to how the frequency is shown and written (on the old PC also before the change of the Czech wording); the tests themselves are the same in the released files. Earlier that day the old PC had run the last build before version 1.0.0 for about a minute, also without errors. What has been checked, and what has not:

| Area | Status |
|---|---|
| CPU test, RAM test and both together | Checked with short runs on one PC. CPU and RAM together also ran for an hour on two PCs (see the row about full load) |
| The two files, `TotalPcStressTest.exe` and `TotalPcStressTest-Win7.exe` | Both checked on that PC, where they run as 64-bit programs: the check calculation at start, a 10-second CPU and RAM test without errors, and a run with injected faults, which each of them found |
| Running as a 32-bit program | Checked only with 32-bit test builds of both files on 64-bit Windows 11: the same three checks passed and every calculation result was identical bit for bit. On real 32-bit Windows only the Windows 7 file was run, on one PC (see the next row). |
| Windows 7 | `TotalPcStressTest-Win7.exe` was run on one PC with Windows 7 Professional SP1 32-bit (Pentium D, 1.5 GB of memory, 1024×768 screen), on 2026-12-25; the window fits the screen. In the last build before version 1.0.0, a CPU and RAM test with both threads and 552 MB of memory, stopped by hand after 1 minute 13 seconds, found no errors (2 complete memory passes); the Temperature tile said that Windows does not provide it, and the frequency was shown as unknown. In version 1.0.1, a one-hour CPU and RAM test with both threads and 564 MB of memory (37 % of the installed memory) ran to the end without errors: 43,827 verified calculations, 97 complete memory passes, 1.46 TB written and verified, no WHEA events, and the computer neither froze nor restarted. The frequency was shown as 3.38 GHz for the whole hour; it came from the Windows power information, as the log said. That hour ran a build of version 1.0.1 made before its last changes (how the frequency is shown and written, and the Czech wording); the released `TotalPcStressTest-Win7.exe` has not been run on Windows 7 yet. On the Windows 11 PC that source was checked by switching the usual one off. `TotalPcStressTest.exe` has not been tried on Windows 7. |
| The memory limit of a 32-bit program | Measured as 1.0 to 1.2 GB on the test builds, and that amount was really allocated and tested. On real 32-bit Windows 7 (the Pentium D PC) the program measured 1.31 GB; that PC has too little free memory to test that much, so 564 MB was tested there. |
| Old processors (Pentium 4 and D, Core 2, Athlon 64) and computers with 1 to 2 GB of memory | One PC so far: the Pentium D with 1.5 GB of memory from the Windows 7 row, where the test took 36 to 37 % of the installed memory and a one-hour test ended without errors. Others not checked. |
| Full load on all threads, and runs of minutes to hours | Two one-hour CPU and RAM tests of version 1.0.1 on 2026-12-25, both to the end and without errors: on the Windows 11 PC (Ryzen 5 5600X) all 12 threads with the AVX load, 1,902,105 verified calculations, average load 100 %, frequency between 3.78 and 4.40 GHz, performance limit at 100 % throughout; on the Windows 7 PC (Pentium D) both threads without AVX. Runs longer than an hour not checked yet. |
| Testing nearly all free memory (many GB), including locking it | One run: on the Windows 11 PC, 19.7 GB (62 % of the installed 32 GB; 22.0 GB was free and 1.60 GB stayed as the reserve) was allocated and locked in 12.2 seconds and tested for an hour without errors: 85 complete passes, 44.78 TB written and verified. Memory in use stayed between 88 and 94 %. Other amounts and other computers not checked. |
| Detecting and reporting errors | Checked with deliberately injected faults (one wrong result, one flipped memory bit), not on a truly unstable computer |
| Notice about a test that did not finish | Checked by ending the program by force in the middle of a test. The "computer restarted" case was checked only with a made-up marker file, not with a real crash: with a time after which Windows had recorded an unexpected shutdown, the notice was red. A restart without such a record could not be tried on the test PC. |
| Stop | Took 0.3 s with 1 GB under test. Not measured with a large amount of memory. |
| The program limited to some processor threads (process affinity) | Checked by starting the program limited to 2 of 12 threads: the test loaded those 2 and the log said so |
| The computer going to sleep during a test | Not checked yet |
| A Windows shutdown that is cancelled during a test, and the message about an unexpected program error | Not checked yet |
| Light load (one thread at a time with pauses) | Checked on one PC: the selected threads took turns one at a time and the average processor load stayed near that of a single thread. An injected fault was found in all four combinations of file and 32/64-bit. Not tried on a computer that is really unstable under light load, so it is not proven that it catches such a fault. |
| Notes on heat and throttling | The performance limit was read on the test PC and stayed at 100 % in every run, the one-hour test included. A lower limit, a high temperature and the firmware record (event 37) were only imitated with a switch; the test PC has no thermal zone and no such record. Leaving the note out where the counter is missing was checked with a switch, not on Windows 7. |
| A short gap in the frequency reading | In the one-hour test on the Windows 11 PC, one status line of 65 in the log had no frequency (20 seconds into the test, just after 19.7 GB of memory had been locked), because Windows gave no value at that moment. The program now keeps the last measured frequency for about 5 seconds. Checked with a switch that stops the counter during a test: when it stopped 6 seconds into the test, the status line at 10 seconds still showed the frequency; when it stopped 2 seconds into the test, that line had none. Not seen yet on a real gap, and not tried on Windows 7. |
| Stop at the first error | Checked with an injected fault in all four combinations: a 20-second test ended after 3 seconds |
| Laptops: battery notice, display of frequency drops | Only simulated on a desktop, not checked on a real laptop |
| Small screens (1366×768, 1280×720, 1024×768) and display scaling of 125 to 175 % | Simulated with a smaller window and larger fonts; on a real display seen only at 1024×768 (the Windows 7 PC), where the window fits. At 1024 px wide with 125 % scaling everything can be reached, but the texts on the tiles are cut short. |
| Links in the bottom line of the window (updates, project page, support) | Appearance checked. Opening them in a browser has not been tried yet. |
| Temperature from an ACPI thermal zone | Not checked: the test PC has none |
| A WHEA event appearing during a test | Not checked: none occurred, so neither the counting nor the note on what reported the error was seen on a real record |
| Intel processors, hybrid P and E cores, more than 64 threads | Only the old Pentium D from the Windows 7 row. Current Intel processors, hybrid P and E cores and more than 64 threads not checked yet. |
| Processors without AVX | One real processor without AVX: the Pentium D from the Windows 7 row, where the test ran without errors. Otherwise the fallback path was run by switch on a processor with AVX. |
| Windows 10 | Not checked yet |
| Antivirus programs (the AVX load is a small piece of machine code that the program generates when it starts) | Microsoft Defender raised no alarm. Other products were not checked. |

Reports from other hardware are very welcome, see below.

## Contributing

Bug reports, ideas and pull requests are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md) first. The project is maintained by [Petr Mlejnek](https://github.com/PetrMlejnek), who decides what gets merged.

The tool aims to be a simple first check. It does not replace a bootable memory tester.

Its sister tool for disks is [Total Disk Test](https://github.com/PetrMlejnek/total-disk-test).

## Supporting the author

The program is free and stays free: nothing is locked and it never asks for money by itself. If it helped you, you can thank its author with a voluntary contribution at [ko-fi.com/petrmlejnek](https://ko-fi.com/petrmlejnek). The same link, **Support the author**, is in the bottom line of the window. A contribution is a thank-you; it does not buy support or a warranty.

## License

[MIT](LICENSE). The software is provided without warranty of any kind. You use it at your own risk: the test loads the computer heavily, and an unstable computer may crash during it and lose unsaved work.

The license does not cover the program's icon. The mark it shows is based on a trademark of Petr Mlejnek and may not be used anywhere else. Details are in [TRADEMARK.md](TRADEMARK.md).
