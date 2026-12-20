# Total PC Stress Test

A small Windows tool that loads the processor and memory of a desktop or laptop and tells you in plain language whether the computer stayed stable.

**English** · [Česky](README.cs.md)

![Total PC Stress Test during a combined CPU and RAM test](docs/screenshot-stress-test.png)

*A short demonstration run that loads 3 of 12 processor threads and 1 GB of memory. By default the test loads every thread and nearly all free memory.*

Use it after fitting new or second-hand memory or a processor, after enabling XMP/EXPO or overclocking, or when a computer freezes or restarts for no clear reason. It is a single small program with nothing to install, and it does not need administrator rights. The interface is in English and Czech.

> **Save your work before you start.** An unstable computer can freeze or restart during the test, and anything unsaved in other programs would be lost. The test also heats the processor as much as it can, so make sure the cooling works.

## What it does

- **CPU test**: every processor thread keeps computing tasks whose correct result is known in advance, and every result is checked. Each test thread is pinned to its own logical processor, so an error is reported for a specific core. The load combines AVX floating point, integer and scalar floating-point work on small data, which produces the most heat, with work on large blocks of data, which exercises the processor, the memory controller and the RAM together.
- **RAM test**: takes the free memory, locks it so that Windows cannot page it out to disk, and keeps writing patterns and reading them back on several threads: random data, all zeros and all ones, checkerboard, walking bit, and address as data. One pass is 27 sweeps over the memory. Every error is reported with its address, the value written and the value read.
- **Three modes**: CPU and RAM together, CPU only, or RAM only. Pick one, pick a duration (10 minutes to 8 hours, or until stopped) and press **Start test**. **Stop** ends the test within a moment.
- **Charts** like Windows Task Manager: total CPU load, the load of every processor thread, and memory in use, each with a percentage. The processor's clock frequency is shown as a number and as a second line in the CPU chart.
- **Hardware errors logged by Windows** during the test (WHEA-Logger events) are counted and written to the log.
- **A log saved to disk line by line.** If the computer freezes or restarts in the middle of a test, the next start tells you that the previous test did not finish and when it broke off.
- **Temperature**, but only if Windows provides one without a driver (an ACPI thermal zone). Many computers do not, desktops in particular, and the program then says so.

## Desktops and laptops

The tool works on both. On a laptop:

- **Plug in the charger.** On battery the processor does not run at full power, so the test is lighter, and the battery drains quickly. The program shows a notice while the computer runs on battery, repeats it in the dialog before the test, writes it to the log and mentions it in the result.
- **A drop in frequency is normal.** Under full load a laptop commonly lowers the processor frequency to keep its temperature and power draw in check. That is not an error, but the load is then lighter. The program shows the drop above the CPU chart, on the CPU tile and as the orange line in the chart, writes it to the log and mentions it in the result.
- **Small screens.** On a low window, for example on a 1366×768 screen or with display scaling, the two big charts shrink or hide so that the per-thread charts still fit.
- Put the laptop on a hard surface so that its vents stay clear.

## Download and run

1. Download `TotalPcStressTest.exe` from the [Releases](https://github.com/PetrMlejnek/total-pc-stress-test/releases) page. If no release has been published yet, build it yourself, see [Building from source](#building-from-source).
2. Run it. No administrator rights are needed.
3. Choose what to test and for how long, and press **Start test**.

Requirements: 64-bit Windows 10 or 11. The program uses .NET Framework 4.x, which is part of Windows, so there is nothing to install. On a processor without AVX the program leaves the AVX part of the load out and says so.

The bottom line of the window shows the program's version and author. **Download updates** there opens the Releases page in your browser. To update, download the newer `TotalPcStressTest.exe` and replace the old file; your language setting and the logs are kept. The program itself never connects to the internet: it does not check for updates and sends nothing anywhere. The version is also written at the top of every saved report and of every log.

## How to test a computer

1. Save your work and close other programs.
2. Leave **CPU and RAM** selected. Choose 10 minutes for a first look. Before you trust new memory or a new BIOS setting, choose an hour or more.
3. Press **Start test** and confirm the warning.
4. Watch the **Result** and **Errors found** tiles. The test runs at a lower priority so that the computer stays usable, but expect it to respond slowly.
5. When the test ends, read the verdict under the progress bar. **Save report…** on the **Log** tab writes a text report with the computer's details, the result and the log.

Settings on the **Test** tab:

| Setting | What it does |
|---|---|
| **CPU load** | *Alternating* (recommended) switches between 20 seconds of maximum heat and 10 seconds of large data. The other two choices run only one of them. |
| **Threads to load** | All of them by default. A lower number loads one thread on each core first. |
| **Memory to test** | By default all free memory minus a reserve, and the program shows what share of the installed memory that is. You can enter a different amount. **Maximum** returns to the default. |

The reserve stays free so that Windows and other programs keep responding during the test. It is 5 % of the memory, at least 1 GB and at most 4 GB (512 MB on computers with 4 GB or less).

## Understanding the result

| Result | What it means |
|---|---|
| **Errors** | An error found is a reliable finding: a sound computer always gets these calculations and memory writes right. The computer is not stable. Turn off XMP/EXPO and overclocking in the BIOS, check the cooling and the seating of the modules, and test the memory modules one at a time. |
| **No errors** | The computer worked correctly in this test. That raises confidence, but it does not prove stability. The longer the test runs, the more it tells. |
| **Caution** | The calculations were correct, but Windows logged hardware errors (WHEA) during the test. The processor or memory caught and corrected them. It is a sign that the computer runs on the edge. |
| **Stopped** | A test that was stopped early guarantees nothing. |
| **Failed** | The memory test could not start because Windows did not provide the memory, or the program itself failed. This says nothing about the computer. |

The log lists every error. For the CPU it gives the thread and core, the expected value and the value computed. For RAM it gives the address, the value written, the value read and the bits that differ. The first 50 CPU errors per thread and the first 200 RAM errors are listed in detail; the rest are only counted.

If the computer freezes, restarts or shows a blue screen during the test, that is a result too: it is not stable. On its next start the program reports that the previous test did not finish, when it started, when it last showed a sign of life, and what Windows recorded about it (an unexpected shutdown, a blue screen).

![The window after a test that found errors](docs/screenshot-errors.png)

*Errors in this picture were injected on purpose with a development switch, to show how they are reported.*

## What a test under Windows cannot prove

- **Memory that Windows and running programs are using cannot be tested.** The program checks only the free part and shows what share of the installed memory that is. For a definite verdict on a memory module, use a tester that boots from a USB stick outside Windows, such as MemTest86 or Memtest86+. It sees all of the memory.
- **A pass is not proof.** Some faults show only after hours, at a certain temperature, or in a workload that no test reproduces.
- **The address of a memory error is an address inside the program.** Windows does not tell which module it lies on without a driver. Test the modules one at a time.
- **Core temperatures are not available** to a program without a driver. Watch them with the tool from the maker of your motherboard, laptop or processor.
- **The load uses AVX, but not AVX2, FMA or AVX-512.** A processor may draw more power, and get hotter, with those instructions than with this test.
- The graphics card, the disks and the power supply under graphics load are not tested.

## Language

The language selector is in the top right corner. On first start the program follows the Windows display language: Czech for Czech and Slovak, English otherwise. Your choice is saved.

## Files the program writes

Everything is in `%LOCALAPPDATA%\TotalPcStressTest`:

| File | Contents |
|---|---|
| `settings.ini` | The chosen language |
| `logs\` | One log per test, named by the date and time it started |
| `running.state` | Exists only while a test runs. It is how the next start recognises a test that did not finish. |

## Command line

| Option | What it does |
|---|---|
| `--lang en` or `--lang cs` | Uses the given language for this run. |

Other options exist for development and testing. They are listed in [CONTRIBUTING.md](CONTRIBUTING.md).

## Building from source

No development tools are needed. The build uses the C# compiler that ships with Windows.

```
build.cmd
```

This produces `TotalPcStressTest.exe` next to the script.

## Project status

This is an early version. All checks so far were made on one desktop PC (AMD Ryzen 5 5600X, 32 GB DDR4, Windows 11) with short runs: at most 20 seconds, at most half of the processor threads and at most 1 GB of memory. What has been checked, and what has not:

| Area | Status |
|---|---|
| CPU test, RAM test and both together | Checked with short runs on one PC |
| Full load on all threads, and runs of minutes to hours | Not checked yet |
| Testing nearly all free memory (many GB), including locking it | Not checked yet |
| Detecting and reporting errors | Checked with deliberately injected faults (one wrong result, one flipped memory bit), not on a truly unstable computer |
| Notice about a test that did not finish | Checked by ending the program by force in the middle of a test. The "computer restarted" case was checked only with a made-up marker file, not with a real crash. |
| Stop | Took 0.3 s with 1 GB under test. Not measured with a large amount of memory. |
| Laptops: battery notice, display of frequency drops | Only simulated on a desktop, not checked on a real laptop |
| Small screens (1366×768, 1280×720, 1024×768) and display scaling of 125 to 175 % | Only simulated with a smaller window and larger fonts, not on real displays |
| Links in the bottom line of the window (updates, project page, support) | Appearance checked. Opening them in a browser has not been tried yet. |
| Temperature from an ACPI thermal zone | Not checked: the test PC has none |
| A WHEA event appearing during a test | Not checked: none occurred |
| Intel processors, hybrid P and E cores, more than 64 threads | Not checked yet |
| Processors without AVX | Only the fallback path was run, by switch, on a processor with AVX |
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
