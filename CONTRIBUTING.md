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

No development tools are needed. `build.cmd` uses the C# compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, or the one in `Framework` on 32-bit Windows) and produces two files from the same sources:

- `TotalPcStressTest.exe` for .NET Framework 4.x (Windows 10 and 11).
- `TotalPcStressTest-Win7.exe` for .NET Framework 3.5, which Windows 7 has built in. This step needs the .NET Framework 3.5 files on the build computer (the Windows feature ".NET Framework 3.5") and is skipped without them.

Both are built for any processor (`/platform:anycpu`): they run as 64-bit programs on 64-bit Windows and as 32-bit programs on 32-bit Windows.

That compiler only understands **C# 5**. These newer features do not compile: string interpolation (`$"..."`), `?.`, `nameof`, expression-bodied members, `out var`, auto-property initializers. Please keep it that way, so that anyone can build the tool on a plain Windows installation.

Because of the second file, the code may use only what **.NET Framework 3.5** has. Missing there, among others: `System.Collections.Concurrent` (use `SafeQueue` in `src/Native.cs`), `Stopwatch.Restart` (`Native.Restart`), `FileStream.Flush(true)` (`Native.FlushToDisk`), `Buffer.MemoryCopy` (`Native.CopyMemory`), `CultureInfo.DefaultThreadCurrentCulture` (call `L.Apply(thread)` on every thread you create), `Environment.Is64BitProcess` (`IntPtr.Size == 8`), `string.IsNullOrWhiteSpace`, `Enum.HasFlag`, `Tuple`, `Task`, and `string.Join` or `Path.Combine` with more than the classic arguments. The second step of `build.cmd` catches such a slip as a compile error.

Because the program also runs as a **32-bit process**, mind the pointer size:

- Structures that Windows fills in differ between 32 and 64 bits wherever they hold a pointer or a processor mask, for example `GROUP_AFFINITY` in the output of `GetLogicalProcessorInformationEx`. Read them by `IntPtr.Size`, as `SysInfo.ReadTopology` does.
- A 32-bit process has 2 GB of addresses. The memory test asks for its memory in 64 MB pieces; `MainForm.ProbeAddressSpace` measures how many pieces fit before the amount is offered. Do not allocate large blocks elsewhere without accounting for them there.
- A Windows function that clean Windows 7 does not have must be called inside `try` with a fallback for `EntryPointNotFoundException`, as with `GetEnabledXStateFeatures`. Counters and WMI properties that Windows 7 lacks must end in "not available", never in an error.

Other ground rules:

- **One exe per target, no dependencies.** No NuGet packages, no extra DLLs, no installer, no driver.
- **No administrator rights.** The manifest asks for `asInvoker`, and it should stay that way.
- Windows Forms. The build uses `/unsafe` because the tests work with raw memory.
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
| `src/Native.cs` | Windows API declarations and number formatting |
| `src/Theme.cs` | Colours of the light and the dark look, fonts, and the controls the program paints itself in the dark look |
| `src/Lang.cs` | Program name, language handling (`L.T`, reading the translations) and the saved settings |
| `lang/*.po` | Translations into the other languages, see [Translations](#translations) |
| `tools/LangTool.cs`, `tools/make-lang.cmd` | Lists the program's texts for translators and checks the translations |
| `tools/MakeIcon.cs`, `tools/make-icon.cmd` | Draws the icon file `app.ico` |
| `app.ico` | The program's icon, see [Icon](#icon) |

## The known results in `Kernels.cs`

The CPU test compares every result with a constant: `ExpectedInt`, `ExpectedFp` and `ExpectedAvx`. The calculations use only operations that give the same result on every processor (integer arithmetic, and IEEE floating-point addition, subtraction, multiplication, division and square root).

- If you change a calculation, its expected value changes too. Run `TotalPcStressTest.exe --selftest out.txt` and take the new value from the file.
- The value must be identical on every processor, in both files, and in a 32-bit process as well as a 64-bit one. A 32-bit process computes floating point with the older x87 instructions, which give the same results as long as the numbers stay in the normal range of a `double`; keep the calculations away from overflow and from denormal numbers. If the self-test reports a different value on your computer with unchanged code, that is either a bug in the calculation or a faulty computer. Please report it either way.
- A calculation must not let a small error fade. The scalar floating-point task folds every intermediate value into its result. Each of the 64 series of the AVX task must be chaotic, so that one wrong bit grows until it changes the result; a series that settles into a cycle would hide errors. The `weak AVX lanes` line of the `--selftest` file counts the series in which a flipped bit can vanish and must say 0. Check it whenever you change the constants of the series.

The AVX loop is not written in C#, because the compiler that ships with Windows has no access to vector instructions. `Kernels.cs` assembles a few hundred bytes of machine code at start-up and calls them. There are two versions: `BuildAvxCode` for a 64-bit process (16 registers) and `BuildAvxCode32` for a 32-bit one, which has only 8 vector registers and computes the 64 series in two halves; both must give `ExpectedAvx`. If you touch that part, comment every instruction, keep both versions and the managed reference implementation (`AvxBlockReference`) in step, and never load code from a file or from the network.

## Texts and languages

- Every text the user sees is written as a pair: `L.T("česky", "English")`. Always provide both, as plain text constants: `tools\make-lang.cmd` reads them from the compiled program and stops when it finds one that is not.
- Write whole sentences with placeholders, `string.Format(L.T("Test běžel {0}.", "The test ran for {0}."), time)`, not sentences glued from pieces: the word order differs between languages. For the same reason never choose words by `L.Czech` inside a sentence.
- Singular and plural are two separate `L.T` calls. A word that follows a number goes through `L.ByCount`, as in `Fmt.Threads`, because Slavic languages have a third form.
- The program name lives in one place: `App.Name` in `src/Lang.cs`. The version (`App.Version`), the author and the project's addresses are next to it. The version is shown in the window title, in the bottom line of the window, at the top of reports and logs, and in the file's properties. Raise it in the commit that prepares a release, and tag the release `v` plus that number, for example `v1.0.0`. The last number rises for small changes, the middle one for larger ones, and the first one when the program is reworked. Newly checked hardware without a change to the program gets no new version: it is only added to the Project status in the README, with the date.
- The program must never connect to the internet by itself: no automatic update check, no telemetry. The links in the bottom line only hand an address to the default browser when the user clicks them.
- The address for voluntary contributions is `App.Donate`, next to the version; the repository's Sponsor button takes it from `.github/FUNDING.yml`. It stays a plain link: no pop-ups, no reminders, nothing locked behind a payment. Contributions made through it go to the maintainer.
- Texts must be honest about what a result means. A passed test raises confidence, it does not prove stability, and the texts say so.
- Existing code comments are in Czech. New comments may be in English or Czech.
- Other languages are translations of the English text and need no change to the code: see [Translations](#translations) below.
- The window must fit texts of any length. Rows of controls wrap (`FitFlowRow`), text rows grow with their content, drop-down lists are as wide as their longest item (`FitCombo`), chart headings and tile lines fall back to a shorter wording, and the dialog before a test is sized from the measured text. Do not add a control with a fixed width that depends on the length of a text.

## Translations

Czech and English live in the source code, as the pairs described above. Every other language is a translation of the English texts in a gettext `.po` file in the `lang` folder: `lang\de.po`, `lang\pt-br.po` and so on. `build.cmd` puts all of them inside both exe files. These translations were made by machine and have not been reviewed by a native speaker, so corrections are very welcome.

To correct or add a language:

1. Take `lang\<code>.po` of the language you want to correct. For a new language, copy `lang\TotalPcStressTest.pot` to `lang\<code>.po` (the code is the usual one: `de`, `fr`, `pt-br`…) and fill in `Language` and `X-Native-Name` (the name of the language in that language) in the header. Any gettext editor such as Poedit can open the file; so can a text editor.
2. Translate the `msgstr` lines. The `#. cs:` comment shows the Czech text and `#:` the place in the code, which helps with short texts.
3. Try it without building: put the file into a folder named `lang` next to `TotalPcStressTest.exe` and start the program. A file there adds a language or replaces the built-in translation of the same code.
4. Run `tools\make-lang.cmd` (after `build.cmd`). It rewrites the template from the current program and reports what is missing or unusable in each translation.

Rules the program depends on:

- Placeholders such as `{0}` must stay exactly as they are; their order may change. A translation whose placeholders differ from the English text is ignored and the English text is shown.
- Some texts are pieces that the program joins with a value, for example `"Memory modules: "` and the list of modules. Keep a piece a piece. Spaces you write at the start or end of a text are kept, so a piece may begin differently when your language needs it (with punctuation instead of a space, for example). Where you write none, the program adds the spaces of the English text, because a space at the end of a line is easily lost.
- Keep the symbol at the start of a text (`✖`, `⚠`, `▼`, `▲`, `✔`) and the `   ·   ` separators of the status lines.
- A word that follows a number comes in three texts: `thread`, `threads` and `threads (form for 2 to 4, if the language has one)`. The third is the form that Slavic languages use after 2, 3 and 4 (Russian потока, Polish wątki); translate it as the bare word in that form, or as the ordinary plural where the language has no such form. Which number takes which form is decided by `L.ByCount` in `src/Lang.cs`; a new language with rules of its own needs a line there.
- Do not translate names and units: Total PC Stress Test, WHEA, AVX, XMP/EXPO, BIOS, GB, MHz and the like.
- Keep buttons, tab titles and the texts on the tiles short. The bottom line of a tile has room for about 26 characters on a 1024-pixel screen.
- Stay as careful as the English text. "No errors found in this test" must not become "the computer is stable".
- A text with no translation is shown in English, so an unfinished file is still usable.

When you change or add a text in the source, the other languages show the English text until someone translates it; `tools\make-lang.cmd` lists such texts as missing.

To see whether a translation fits the window, run `TotalPcStressTest.exe --lang <code> --workarea 1024x728 --shot shot.png --exit`. Next to the screenshot the program writes `shot.png.fit.txt`, which ends its first line with `FITS` or lists every text that did not fit. `--dialogshot dialog.png` does the same for the dialog shown before a test.

## Light and dark look

- Colours come only from `Theme` in `src/Theme.cs`, which holds both palettes (`Theme.Use`). Do not write a fixed colour or a `SystemColors` value in the window code.
- In the light look Windows draws its own controls. In the dark look the program paints what Windows cannot paint dark on Windows 7 to 11: buttons, radio buttons, check boxes, closed drop-down lists, tab headers, the progress bar and the arrows of the number box. Create controls through the helpers (`NewButton`, `NewRadio`, `NewCombo`) or as `ThemedButton`, `ThemedRadio`, `ThemedCheck`, `ThemedCombo`, `ThemedTabs`, `ThemedProgress` and `ThemedNumber`, never as a plain `Button` or `ComboBox`.
- Changing the look rebuilds the window the same way a change of language does (`Rebuild`). Whatever must survive it belongs in `SessionState`.
- A new colour needs a light and a dark value. In the dark look keep the contrast: main text at least 7:1 on every background it is drawn on, muted text and status colours at least 4.5:1, marks such as bars, ticks and arrows at least 3:1.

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

To see how the window looks on an old PC with Windows 7 (no AVX, no temperature, frequency without turbo, a 1024×768 screen):

```powershell
.\TotalPcStressTest-Win7.exe --datadir .\testdata --noavx --oldcounters --workarea 1024x728 --autostart both --seconds 20 --threads 2 --mb 256
```

### The four combinations

A change to the tests, to `Native.cs` or to anything that depends on the pointer size should be tried in all four combinations: each of the two files as a 64-bit and as a 32-bit process. On 64-bit Windows both files run as 64-bit, so for the 32-bit half make test builds with `/platform:x86` instead of `/platform:anycpu`, outside the repository folder. In each combination run `--selftest`, a short test, and a run with `--inject`. The first line of the `--selftest` file and the `Program:` line of every log say how the program ran: 32 or 64 bits and the runtime version, which starts with `2.0.50727` for the Windows 7 file and with `4.0.30319` for the other one.

Development options. The ones used are named in the log, at program start and again at the start of every test (`DEVELOPMENT SWITCHES at program start: …`), so that a log or a report made with them can be told from a real one:

| Option | What it does |
|---|---|
| `--datadir <folder>` | Keeps settings, logs and the "test is running" marker in the given folder instead of `%LOCALAPPDATA%\TotalPcStressTest` |
| `--autostart cpu\|ram\|both` | Starts a test right after launch, without the warning dialog |
| `--seconds <N>` | Test duration in seconds |
| `--threads <N>` | Number of processor threads the CPU test loads |
| `--ramthreads <N>` | Number of threads of the RAM test (default: one per core) |
| `--mb <N>` | Amount of memory to test, in MB |
| `--cpuload mixed\|heat\|big\|light` | Kind of CPU load. `light` switches the test to CPU only; with `--autostart both` the load goes back to `mixed`. |
| `--stoponerror` | Turns on the "Stop at the first error" setting |
| `--inject <N>` | After N seconds corrupts one CPU result and flips one bit in one memory cell. Both must be detected and reported, marked as injected. |
| `--stopafter <N>` | Presses Stop after N seconds and logs how long stopping took |
| `--noavx` | Does not use the AVX load |
| `--oldcounters` | Does not use the performance counters that Windows 7 lacks: the temperature and the performance limit stay unknown and the frequency is read as a share of the maximum |
| `--nofreqcounter missing\|zero\|gap N` | Imitates a computer where Windows does not report the processor frequency through its performance counter: with `missing` the counter is not opened, with `zero` its value is ignored. The program then takes the frequency from the Windows power information and says so in the log. With `gap N` the counter works at first and stops giving a value N seconds after the start of a test (6 if no number is given): the program keeps the last measured frequency for about 5 seconds and shows it as unknown after that |
| `--simbattery` | Pretends the computer runs on battery |
| `--simthrottle <N>` | After N seconds of a test imitates an overheated, throttled processor: the frequency and the performance limit read 60 %, the temperature reads above 90 °C and one firmware-limit record (event 37) is made up |
| `--workarea <W>x<H>` | Pretends the screen's work area has this size, to try small screens |
| `--zoom <factor>` | Imitates Windows display scaling, for example `1.5` for 150 % |
| `--selftest <file>` | Writes to the file how the program runs (32 or 64 bits, runtime version, processor, address space) and the results of the CPU calculations, and exits |
| `--offscreen` | Opens the window off screen and without taking focus |
| `--tab <N>` | Opens tab N (0 = test, 1 = log, 2 = what the test can and cannot do) |
| `--shot <file.png>` | Saves a screenshot of the window after `--shotdelay <ms>` (default 4000). Next to it go the log text (`.txt`) and a layout check (`.fit.txt`) that lists every text that did not fit in the window. |
| `--doneshot <file.png>` | Saves a screenshot, a report and the same layout check when the test finishes |
| `--dialogshot <file.png>` | Saves a screenshot of the dialog shown before a test, with a `.fit.txt` that says whether its texts fit, and exits |
| `--exit`, `--exitdone` | Closes the program after the screenshot, or when the test finishes |
| `--switchlang [code]` | Switches the language after the delay, to the given one or else between Czech and English, to test switching |
| `--theme <light\|dark\|system>` | Uses the given look for this run without saving it |
| `--switchtheme` | Switches between the light and the dark look after the delay (once a test started with `--autostart` has finished), to test switching |
| `--thememenu <light\|dark\|system>` | After the delay picks the given look in the menu of the look button, the way a click does, so the choice is saved. A picture of the menu goes next to the `--shot` file as `.menu.png`; the menu is drawn without being opened on screen. |
| `--systemtheme <file>` | Reads the light or dark setting of Windows from the file (`light` or `dark`) instead of the registry, to test how the program follows a change of that setting without changing Windows |

## Icon

`app.ico` is the program's icon: the maintainer's mark in orange on a transparent background. `build.cmd` puts it into the exe, and the window takes it from there, so it is stored only once. The drawing is in `tools/MakeIcon.cs`; `tools\make-icon.cmd` makes `app.ico` from it, in the sizes from 16 to 256 pixels. The mark has the same shape as in [Total Disk Test](https://github.com/PetrMlejnek/total-disk-test), whose icon is green: the colour is what tells the two programs apart. The mark is based on the maintainer's trademark and is not covered by the MIT license, see [TRADEMARK.md](TRADEMARK.md). Please do not change it in a pull request.

## Checklist before a public release

- [ ] The branch that is published holds the sources the release is built from, and `build.cmd` built both files from a clean checkout of it
- [ ] `App.Version` in `src/Lang.cs` and the version in `app.manifest` are the same number, and the tag is `v` plus that number
- [ ] `--selftest` gives the expected values in [the four combinations](#the-four-combinations) and reports `weak AVX lanes: 0`
- [ ] `tools\make-lang.cmd` reports nothing missing and nothing unusable in any translation
- [ ] A test with the default settings (all threads, nearly all free memory) ran from start to end at least once
- [ ] Both files were run on a real Windows 7, and at least one of them on real 32-bit Windows
- [ ] The Project status table in both READMEs says what was really checked for this version, and nothing more
- [ ] Both files were scanned with Microsoft Defender, and the README still says that they are not signed
- [ ] No personal data and no local paths are in the repository files, in the screenshots or in the sample logs

## Checklist for a pull request

- [ ] `build.cmd` finishes without errors or new warnings and builds both files
- [ ] `--selftest` still reports the expected values, or the description explains why they changed
- [ ] A run with `--inject` still detects and reports both injected faults
- [ ] A change that touches the tests or the Windows API was tried in [the four combinations](#the-four-combinations)
- [ ] All new texts are in Czech and English, and `tools\make-lang.cmd` runs without errors (texts that the other languages now lack are fine: they show in English)
- [ ] The window still fits with `--workarea 1366x728` and `--workarea 1024x728`: the `.fit.txt` file written next to a `--shot` screenshot says `FITS`, also in a language with long texts such as `--lang de` or `--lang ru`
- [ ] A change to the window was looked at in both looks, `--theme light` and `--theme dark`
- [ ] The change was tried out, and the description says how and on what
- [ ] The README is updated if behaviour visible to users changed
