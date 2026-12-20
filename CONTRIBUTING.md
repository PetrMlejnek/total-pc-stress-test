# Contributing to Total PC Stress Test

Thank you for your interest. Bug reports, test results from your hardware, ideas and pull requests are all welcome. The project is maintained by Petr Mlejnek, who reviews contributions and decides what gets merged.

Issues and pull requests can be written in English or Czech.

## Reporting a problem

Open an issue and include:

- what you did and what happened, and what you expected instead
- the report from **Save report…** on the **Log** tab
- whether the computer is a desktop or a laptop, and for a laptop whether the charger was plugged in
- whether XMP/EXPO or overclocking is enabled
- your Windows version

The report contains the processor model, the amount of memory and the part numbers of the memory modules. It contains no serial numbers, and the path of the log file is written with `%LOCALAPPDATA%` instead of your user name.

Reports from hardware listed as "not checked yet" in the [README](README.md#project-status) are especially useful, also when everything works. A report from a computer that really is unstable is the most valuable of all.

## Proposing a change

1. For anything larger than a small fix, open an issue first and describe the idea, so nobody builds something that will not be merged.
2. Fork the repository, make the change on a branch, and open a pull request against `main`.
3. In the pull request say what you changed, why, and how you tested it (which computer, how long, how many threads and how much memory).

By submitting a contribution you agree that it is licensed under the project's [MIT license](LICENSE).

## Building

No development tools are needed. `build.cmd` uses the C# compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) and produces `TotalPcStressTest.exe`.

That compiler only understands **C# 5**. These newer features do not compile: string interpolation (`$"..."`), `?.`, `nameof`, expression-bodied members, `out var`, auto-property initializers. Please keep it that way, so that anyone can build the tool on a plain Windows installation.

Other ground rules:

- **One exe, no dependencies.** No NuGet packages, no extra DLLs, no installer, no driver.
- **No administrator rights.** The manifest asks for `asInvoker`, and it should stay that way.
- **x64 only**, .NET Framework 4.x, Windows Forms. The build uses `/unsafe` because the tests work with raw memory.
- The build must finish without errors and without new warnings.

## Source layout

| File | Contents |
|---|---|
| `src/Program.cs` | Entry point, command-line options, the verdict texts (`RunSummary`) and the text report |
| `src/MainForm.cs` | Main window and its logic: starting and stopping a test, the log, notices |
| `src/Controls.cs` | Tiles, charts, the grid of per-thread charts, the dialog shown before a test |
| `src/CpuTest.cs` | CPU test: one pinned thread per logical processor, checking of results |
| `src/RamTest.cs` | RAM test: allocating and locking memory, the patterns, error reports |
| `src/Kernels.cs` | The calculations of the CPU test, their known results, and the AVX loop |
| `src/Monitor.cs` | Measuring load, frequency, temperature and memory; power status; reading Windows events |
| `src/SysInfo.cs` | Processor topology, caches, memory modules, Windows version |
| `src/RunLog.cs` | The log on disk and the marker that reveals a test that did not finish |
| `src/Native.cs` | Windows API declarations, number formatting, colours and fonts |
| `src/Lang.cs` | Program name and language handling |
| `app.ico` | The program's icon, see [Icon](#icon) |

## The known results in `Kernels.cs`

The CPU test compares every result with a constant: `ExpectedInt`, `ExpectedFp` and `ExpectedAvx`. The calculations use only operations that give the same result on every processor (integer arithmetic, and IEEE floating-point addition, subtraction, multiplication, division and square root).

- If you change a calculation, its expected value changes too. Run `TotalPcStressTest.exe --selftest out.txt` and take the new value from the file.
- The value must be identical on every processor. If the self-test reports a different value on your computer with unchanged code, that is either a bug in the calculation or a faulty computer. Please report it either way.

The AVX loop is not written in C#, because the compiler that ships with Windows has no access to vector instructions. `Kernels.cs` assembles a few dozen bytes of machine code at start-up and calls them. If you touch that part, comment every instruction, keep the managed reference implementation (`AvxBlockReference`) in step with it, and never load code from a file or from the network.

## Texts and languages

- Every text the user sees is written as a pair: `L.T("česky", "English")`. Always provide both.
- The program name lives in one place: `App.Name` in `src/Lang.cs`. The version (`App.Version`), the author and the project's addresses are next to it. The version is shown in the window title, in the bottom line of the window, at the top of reports and logs, and in the file's properties. Raise it in the commit that prepares a release, and tag the release `v` plus that number, for example `v0.1.0`.
- The program must never connect to the internet by itself: no automatic update check, no telemetry. The links in the bottom line only hand an address to the default browser when the user clicks them.
- The address for voluntary contributions is `App.Donate`, next to the version; the repository's Sponsor button takes it from `.github/FUNDING.yml`. It stays a plain link: no pop-ups, no reminders, nothing locked behind a payment. Contributions made through it go to the maintainer.
- Texts must be honest about what a result means. A passed test raises confidence, it does not prove stability, and the texts say so.
- Existing code comments are in Czech. New comments may be in English or Czech.
- Adding a third language would need a change to how `L.T` works. Please open an issue to discuss it first.

## Testing safely

A stress test can crash an unstable computer, and on any computer it takes the processor and the memory away from whatever else is running. While developing, keep the runs short and small, and keep the test data out of your real folder:

```powershell
.\TotalPcStressTest.exe --datadir .\testdata --autostart both --seconds 20 --threads 4 --mb 1024
```

To see how errors are reported without an unstable computer:

```powershell
.\TotalPcStressTest.exe --datadir .\testdata --autostart both --seconds 15 --threads 4 --mb 1024 --inject 3
```

To see the laptop notices on a desktop, in a window sized for a small laptop screen:

```powershell
.\TotalPcStressTest.exe --datadir .\testdata --simbattery --simthrottle 6 --workarea 1366x728 --autostart cpu --seconds 20 --threads 4
```

Development options:

| Option | What it does |
|---|---|
| `--datadir <folder>` | Keeps settings, logs and the "test is running" marker in the given folder instead of `%LOCALAPPDATA%\TotalPcStressTest` |
| `--autostart cpu\|ram\|both` | Starts a test right after launch, without the warning dialog |
| `--seconds <N>` | Test duration in seconds |
| `--threads <N>` | Number of processor threads the CPU test loads |
| `--ramthreads <N>` | Number of threads of the RAM test (default: one per core) |
| `--mb <N>` | Amount of memory to test, in MB |
| `--cpuload mixed\|heat\|big` | Kind of CPU load |
| `--inject <N>` | After N seconds corrupts one CPU result and flips one bit in one memory cell. Both must be detected and reported, marked as injected. |
| `--stopafter <N>` | Presses Stop after N seconds and logs how long stopping took |
| `--noavx` | Does not use the AVX load |
| `--simbattery` | Pretends the computer runs on battery |
| `--simthrottle <N>` | After N seconds of a test reports the processor frequency lowered to 60 % |
| `--workarea <W>x<H>` | Pretends the screen's work area has this size, to try small screens |
| `--zoom <factor>` | Imitates Windows display scaling, for example `1.5` for 150 % |
| `--selftest <file>` | Writes the results of the CPU calculations to the file and exits |
| `--offscreen` | Opens the window off screen and without taking focus |
| `--tab <N>` | Opens tab N (0 = test, 1 = log, 2 = what the test can and cannot do) |
| `--shot <file.png>` | Saves a screenshot of the window after `--shotdelay <ms>` (default 4000), and the log text next to it |
| `--doneshot <file.png>` | Saves a screenshot and a report when the test finishes |
| `--dialogshot <file.png>` | Saves a screenshot of the dialog shown before a test, and exits |
| `--exit`, `--exitdone` | Closes the program after the screenshot, or when the test finishes |
| `--switchlang` | Switches the language after the delay, to test switching |

## Icon

`app.ico` is the program's icon: the maintainer's mark in green on a transparent background. `build.cmd` puts it into the exe, and the window takes it from there, so it is stored only once. The file is the same one as in [Total Disk Test](https://github.com/PetrMlejnek/total-disk-test), where the tool that draws it lives (`tools/MakeIcon.cs`, run with `tools\make-icon.cmd`); to change the icon, make it there and copy the file here. The mark is based on the maintainer's trademark and is not covered by the MIT license, see [TRADEMARK.md](TRADEMARK.md). Please do not change it in a pull request.

## Checklist for a pull request

- [ ] `build.cmd` finishes without errors or new warnings
- [ ] `--selftest` still reports the expected values, or the description explains why they changed
- [ ] A run with `--inject` still detects and reports both injected faults
- [ ] All new texts are in both languages and fit in the window in both, also with `--workarea 1366x728`
- [ ] The change was tried out, and the description says how and on what
- [ ] The README is updated if behaviour visible to users changed
