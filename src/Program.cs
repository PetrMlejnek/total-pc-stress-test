using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TotalPcStressTest
{
    /// <summary>Parametry příkazové řádky. Slouží jen ke zkoušení programu.</summary>
    internal sealed class Options
    {
        public string Lang;           // --lang <kód>: jazyk rozhraní pro toto spuštění (jinak uložená volba nebo jazyk Windows)
        public bool SwitchLang;       // --switchlang [kód]: po prodlevě --shotdelay přepnout jazyk (zkouška přepínání)
        public string SwitchTo;       // jazyk, na který --switchlang přepne; bez něj mezi češtinou a angličtinou
        public string Look;           // --theme light|dark|system: vzhled okna pro toto spuštění (neukládá se)
        public bool SwitchTheme;      // --switchtheme: po prodlevě --shotdelay přepnout vzhled (zkouška přepínání)
        public string SystemTheme;    // --systemtheme soubor: světlý nebo tmavý režim Windows číst ze souboru (zkouška sledování Windows)
        public string ThemeMenu;      // --thememenu light|dark|system: po prodlevě --shotdelay zvolit vzhled v nabídce (zkouška volby a jejího uložení)
        public string AutoStart;      // --autostart cpu|ram|both: spustit test hned, bez dotazu
        public int Seconds;           // --seconds N: délka testu v sekundách
        public int Threads;           // --threads N: počet zatížených vláken procesoru
        public int RamThreads;        // --ramthreads N: počet vláken testu paměti
        public int Mb;                // --mb N: množství testované paměti v MB
        public string CpuLoad;        // --cpuload mixed|heat|big|light
        public int Inject = -1;       // --inject N: po N sekundách vložit chybu do jednoho výsledku a jedné paměťové buňky
        public int StopAfter = -1;    // --stopafter N: po N sekundách testu stisknout Zastavit a změřit, za jak dlouho test skončí
        public bool NoAvx;            // --noavx: nepoužít zátěž AVX
        public bool StopOnError;      // --stoponerror: zapnout volbu „Zastavit při první chybě“
        public bool OldCounters;      // --oldcounters: nepoužít čítače, které Windows 7 nemá (zkouška chování na starých Windows)
        public int NoFreqCounter;     // --nofreqcounter missing|zero: čítač frekvence se neotevře, nebo dává nulu (zkouška náhradního zdroje frekvence)
        public int FreqGapAfter = 6;  // --nofreqcounter gap [N]: čítač přestane frekvenci dávat N sekund po začátku testu (zkouška výpadku čítače)
        public int WorkW, WorkH;      // --workarea ŠxV: tvářit se, že pracovní plocha obrazovky má tuto velikost (zkouška malých obrazovek)
        public float Zoom = 1f;       // --zoom 1.5: napodobit zvětšené zobrazení Windows (měřítko 150 %)
        public bool SimBattery;       // --simbattery: tvářit se, že počítač běží na baterii
        public int SimThrottle = -1;  // --simthrottle N: po N sekundách testu hlásit sníženou frekvenci a limit výkonu procesoru, vysokou teplotu a záznam o omezení firmwarem
        public string SelfTest;       // --selftest soubor: zapsat otisky výpočetních jader a skončit
        public string DataDir;        // --datadir složka: kam ukládat nastavení a protokoly
        public bool Offscreen;        // --offscreen: okno otevřít mimo obrazovku a nebrat fokus (nerušit při automatických zkouškách)
        public int Tab = -1;          // --tab N
        public string Shot;           // --shot soubor.png
        public int ShotDelayMs = 4000;
        public bool ExitAfterShot;    // --exit
        public bool ExitWhenDone;     // --exitdone
        public string DoneShot;       // --doneshot soubor.png: snímek a zpráva po dokončení testu
        public string DialogShot;     // --dialogshot soubor.png: snímek upozornění před spuštěním a konec
        public string Switches = "";  // které vývojové přepínače byly použity (jen názvy) – zapisuje se do protokolu, aby po nich zůstala stopa

        public static Options Parse(string[] a)
        {
            Options o = new Options();
            for (int i = 0; i < a.Length; i++)
            {
                string s = a[i].ToLowerInvariant();
                if (s.StartsWith("--") && s != "--lang" && s != "--theme") o.Switches += (o.Switches.Length > 0 ? " " : "") + s;
                string next = i + 1 < a.Length ? a[i + 1] : null;
                int n;
                switch (s)
                {
                    case "--switchlang":
                        o.SwitchLang = true;
                        if (next != null && !next.StartsWith("--")) { o.SwitchTo = next; i++; }
                        break;
                    case "--noavx": o.NoAvx = true; break;
                    case "--stoponerror": o.StopOnError = true; break;
                    case "--oldcounters": o.OldCounters = true; break;
                    case "--nofreqcounter":
                        if (next == "gap")
                        {
                            o.NoFreqCounter = 3; i++;
                            if (i + 1 < a.Length && int.TryParse(a[i + 1], out n)) { o.FreqGapAfter = n; i++; }
                        }
                        else { o.NoFreqCounter = next == "zero" ? 2 : 1; if (next == "zero" || next == "missing") i++; }
                        break;
                    case "--simbattery": o.SimBattery = true; break;
                    case "--simthrottle": if (int.TryParse(next, out n)) o.SimThrottle = n; i++; break;
                    case "--zoom":
                    {
                        float z;
                        if (next != null && float.TryParse(next, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z) && z >= 0.5f && z <= 4f) o.Zoom = z;
                        i++;
                        break;
                    }
                    case "--workarea":
                    {
                        string[] wh = (next ?? "").ToLowerInvariant().Split('x');
                        int w, h;
                        if (wh.Length == 2 && int.TryParse(wh[0], out w) && int.TryParse(wh[1], out h)) { o.WorkW = w; o.WorkH = h; }
                        i++;
                        break;
                    }
                    case "--offscreen": o.Offscreen = true; break;
                    case "--exit": o.ExitAfterShot = true; break;
                    case "--exitdone": o.ExitWhenDone = true; break;
                    case "--lang": o.Lang = next; i++; break;
                    case "--theme": o.Look = next; i++; break;
                    case "--switchtheme": o.SwitchTheme = true; break;
                    case "--systemtheme": o.SystemTheme = next; i++; break;
                    case "--thememenu": o.ThemeMenu = next; i++; break;
                    case "--autostart": o.AutoStart = next; i++; break;
                    case "--cpuload": o.CpuLoad = next; i++; break;
                    case "--selftest": o.SelfTest = next; i++; break;
                    case "--datadir": o.DataDir = next; i++; break;
                    case "--shot": o.Shot = next; i++; break;
                    case "--doneshot": o.DoneShot = next; i++; break;
                    case "--dialogshot": o.DialogShot = next; i++; break;
                    case "--seconds": if (int.TryParse(next, out n)) o.Seconds = n; i++; break;
                    case "--threads": if (int.TryParse(next, out n)) o.Threads = n; i++; break;
                    case "--ramthreads": if (int.TryParse(next, out n)) o.RamThreads = n; i++; break;
                    case "--mb": if (int.TryParse(next, out n)) o.Mb = n; i++; break;
                    case "--inject": if (int.TryParse(next, out n)) o.Inject = n; i++; break;
                    case "--stopafter": if (int.TryParse(next, out n)) o.StopAfter = n; i++; break;
                    case "--tab": if (int.TryParse(next, out n)) o.Tab = n; i++; break;
                    case "--shotdelay": if (int.TryParse(next, out n)) o.ShotDelayMs = n; i++; break;
                }
            }
            return o;
        }
    }

    /// <summary>Zapíše poslední řádek do protokolu běžícího testu, když program končí neočekávanou chybou.</summary>
    internal delegate void CrashWriter(string text);

    internal static class Program
    {
        /// <summary>Kam zapsat chybu programu (protokol běžícího testu). Nastavuje hlavní okno.</summary>
        public static CrashWriter CrashNote;
        static bool quiet;
        static int crashing;

        /// <summary>
        /// Poslední pojistka: chyba programu, kterou nic jiného nezachytilo. Zapíše se do protokolu testu,
        /// ukáže se srozumitelná zpráva a program skončí. Značka „test běží“ na disku zůstane, takže
        /// příští spuštění ohlásí, že test neskončil.
        /// </summary>
        static void Crash(Exception ex)
        {
            if (System.Threading.Interlocked.Exchange(ref crashing, 1) != 0) return;
            string what = ex != null ? ex.GetType().Name + ": " + ex.Message : "?";
            try
            {
                CrashWriter w = CrashNote;
                if (w != null) w(L.T("✖  CHYBA PROGRAMU – program končí: ", "✖  PROGRAM ERROR – the program is closing: ") + what + (ex != null ? "\r\n" + ex.StackTrace : ""));
            }
            catch (Exception) { }
            try
            {
                if (!quiet)
                    MessageBox.Show(L.T("V programu nastala neočekávaná chyba a program se ukončí.", "An unexpected error occurred in the program and it will close.") + "\r\n\r\n" + what + "\r\n\r\n" +
                        L.T("Nejspíš jde o chybu programu, ale způsobit ji může i nestabilní počítač. Pokud právě běžel test, jeho protokol zůstal na disku a program při příštím spuštění ohlásí, že test neskončil.",
                            "This is most likely a fault of the program, but an unstable computer can cause it too. If a test was running, its log stays on disk and the program will report at its next start that the test did not finish."),
                        App.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception) { }
            Environment.Exit(2);
        }

        [STAThread]
        static int Main(string[] args)
        {
            Options opt = Options.Parse(args);
            quiet = opt.Offscreen;          // při automatických zkouškách se na zprávu nečeká
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e) { Crash(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { Crash(e.ExceptionObject as Exception); };
            if (!string.IsNullOrEmpty(opt.DataDir)) App.DataDir = Path.GetFullPath(opt.DataDir);
            L.Init(opt.Lang);
            Theme.SystemFile = opt.SystemTheme;
            Theme.Init(opt.Look);
            Theme.Zoom = opt.Zoom;
            Power.Simulate = opt.SimBattery;
            SystemMonitor.OldCounters = opt.OldCounters;
            SystemMonitor.NoFreqCounter = opt.NoFreqCounter;
            SystemMonitor.FreqGapAfter = opt.FreqGapAfter;
            SysInfo.Init();
            Kernels.Init(opt.NoAvx);

            if (opt.SelfTest != null)
            {
                try
                {
                    File.WriteAllText(opt.SelfTest, Kernels.SelfTestReport(), new UTF8Encoding(true));
                    return 0;
                }
                catch (Exception) { return 1; }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            SessionState state = null;
            while (true)
            {
                MainForm form = new MainForm(opt, state);
                Application.Run(form);
                state = form.RestartState;      // vyplněno jen při přepnutí jazyka – okno se otevře znovu
                if (state == null) break;
            }
            return 0;
        }
    }

    /// <summary>Souhrn jednoho testu – z něj se skládá verdikt i zpráva (v právě zvoleném jazyce).</summary>
    internal sealed class RunSummary
    {
        public bool UseCpu, UseRam;
        public DateTime Started;
        public TimeSpan Elapsed, Limit;         // Limit nula = do zastavení
        public bool Completed;                  // doběhl celý nastavený čas
        public bool Injected;                   // chyby byly vloženy uměle (vývojový přepínač)
        public bool StoppedOnError;             // test se zastavil sám po první chybě (volba „Zastavit při první chybě“)

        public int CpuThreads;
        public CpuLoad Load;
        public bool Avx;
        public long CpuBlocks, CpuErrors;
        public long CpuBigErrors;               // kolik z chyb procesoru našla část s velkými daty (příčinou může být i RAM)
        public string BadCpus = "";             // která vlákna počítala špatně

        public int RamThreads;
        public long RamBytes, RamLocked, RamSwept, RamErrors, RamPasses;
        public ulong RamBadBits;
        public int RamAllocError;               // Windows nepřidělil žádnou paměť

        public int WheaEvents;
        public string Failure;                  // test skončil vnitřní chybou programu
        public string LogPath = "";
        public float AvgLoad;
        public bool HasBattery, OnBattery;      // počítač má baterii; aspoň část testu na ni běžel
        public double MaxTemp = double.NaN, MinTemp = double.NaN, MaxMhz = double.NaN, MinMhz = double.NaN;
        public TimeSpan Slept;                  // jak dlouho počítač během testu spal (do času testu se nepočítá)
        public double MinPerfLimit = double.NaN;    // nejnižší limit výkonu procesoru během testu v % jmenovitého (NaN = Windows údaj nemá)
        public int LimitSeconds;                // kolik sekund testu byl limit výkonu pod 100 %
        public int FirmwareLimitEvents;         // záznamy Windows během testu, že firmware omezuje rychlost procesoru (událost 37)

        /// <summary>Od této teploty tepelné zóny se v testu píše, že se počítač hodně zahřál.</summary>
        public const double HotTemp = 90;

        /// <summary>Windows během testu hlásil limit výkonu procesoru pod 100 %.</summary>
        public bool PerfLimited { get { return !double.IsNaN(MinPerfLimit) && MinPerfLimit < 99.5; } }

        /// <summary>Tepelná zóna hlásila vysokou teplotu. Čidlo, jehož hodnota se za test nepohnula, se nepočítá.</summary>
        public bool RanHot { get { return !double.IsNaN(MaxTemp) && MaxTemp >= HotTemp && MaxTemp > MinTemp; } }

        /// <summary>
        /// Teplo a škrcení procesoru během testu. Nikdy to není chyba: je to poznámka k výsledku, která říká,
        /// že zátěž byla menší, nebo napovídá, kde hledat příčinu.
        /// </summary>
        public string HeatNotes
        {
            get
            {
                string s = "";
                if (PerfLimited)
                    s = Add(s, string.Format(L.T("Výkon procesoru byl během testu omezen až na {0} % jmenovitého (asi {1} s): omezoval ho firmware počítače kvůli teplotě nebo napájení, případně plán napájení Windows, takže zátěž byla menší.",
                                                 "During the test the processor performance was limited to as little as {0} % of nominal (for about {1} s): it was limited by the computer's firmware because of temperature or power supply, or by the Windows power plan, so the load was lighter."),
                                             MinPerfLimit.ToString("0"), LimitSeconds));
                if (FirmwareLimitEvents > 0)
                    s = Add(s, string.Format(L.T("Windows během testu zapsala, že firmware počítače omezuje rychlost procesoru (záznamů: {0}) – typicky kvůli přehřívání nebo slabému napájení.",
                                                 "During the test Windows logged that the computer's firmware was limiting the processor speed (records: {0}) – typically because of overheating or a weak power supply."),
                                             FirmwareLimitEvents));
                if (RanHot)
                    s = Add(s, string.Format(L.T("Tepelná zóna počítače hlásila až {0} °C: počítač se při testu hodně zahřál, zkontrolujte chlazení.",
                                                 "The computer's thermal zone reported up to {0} °C: the computer got very hot during the test, check the cooling."),
                                             MaxTemp.ToString("0")));
                return s;
            }
        }

        /// <summary>Řádek zprávy o limitu výkonu procesoru; prázdný, když Windows žádný z údajů neposkytuje.</summary>
        public string LimitText
        {
            get
            {
                string s = "";
                if (PerfLimited)
                    s = string.Format(L.T("Windows hlásila limit výkonu procesoru až {0} % jmenovitého; pod 100 % byl asi {1} s.", "Windows reported a processor performance limit as low as {0} % of nominal; it was below 100 % for about {1} s."),
                                      MinPerfLimit.ToString("0"), LimitSeconds);
                else if (!double.IsNaN(MinPerfLimit))
                    s = L.T("Windows po celý test hlásila limit výkonu procesoru 100 %.", "Windows reported a processor performance limit of 100 % for the whole test.");
                if (s.Length > 0 || FirmwareLimitEvents > 0)
                    s = Add(s, string.Format(L.T("Záznamy Windows o omezení rychlosti procesoru firmwarem (událost 37): {0}.", "Windows records of the firmware limiting the processor speed (event 37): {0}."), FirmwareLimitEvents));
                return s;
            }
        }

        public bool HasErrors { get { return CpuErrors > 0 || RamErrors > 0; } }

        /// <summary>
        /// Tepelná zóna po celý (aspoň minutový) test procesoru hlásila tutéž hodnotu. Na mnoha stolních
        /// počítačích je to pevné číslo z BIOSu, ne skutečné čidlo.
        /// </summary>
        public bool TempFrozen { get { return UseCpu && !double.IsNaN(MaxTemp) && MaxTemp == MinTemp && Elapsed.TotalSeconds >= 60; } }

        /// <summary>Část testované paměti se nepodařilo zamknout v RAM.</summary>
        public bool RamUnlocked { get { return UseRam && RamBytes > 0 && RamLocked < RamBytes; } }

        /// <summary>Frekvence procesoru během testu klesla pod 80 % nejvyšší hodnoty.</summary>
        /// <remarks>Při lehké zátěži většina jader zahálí a průměrná frekvence kolísá sama od sebe, proto se tam pokles nehlásí.</remarks>
        public bool FreqDropped { get { return UseCpu && Load != CpuLoad.Light && !double.IsNaN(MinMhz) && !double.IsNaN(MaxMhz) && MaxMhz > 0 && MinMhz < 0.8 * MaxMhz; } }
        public int FreqPercent { get { return FreqDropped ? (int)Math.Round(100.0 * MinMhz / MaxMhz) : 100; } }

        /// <summary>Podmínky, které test zmírnily: spánek počítače, nezamčená paměť, běh na baterii, snížená frekvence procesoru.</summary>
        public string Conditions
        {
            get
            {
                string s = "";
                if (Slept.TotalSeconds >= 1)
                    s = Add(s, string.Format(L.T("Počítač během testu spal ({0}); tato doba se do času testu nepočítá.", "The computer was asleep during the test ({0}); that time is not counted in the test time."),
                                             Fmt.Duration(Slept)));
                if (RamUnlocked)
                    s = Add(s, string.Format(L.T("Část testované paměti ({0}) se nepodařilo zamknout v RAM, takže ji Windows mohla během testu odkládat na disk – test paměti byl slabší, než má být.",
                                                 "Part of the tested memory ({0}) could not be locked in RAM, so Windows may have paged it out to disk during the test – the memory test was weaker than it should be."),
                                             Fmt.Mem(RamBytes - RamLocked)));
                if (OnBattery)
                    s = Add(s, L.T("Test běžel na baterii, kdy procesor nejede naplno – zopakujte jej s připojenou nabíječkou.",
                                   "The test ran on battery, when the processor does not run at full power – repeat it with the charger plugged in."));
                if (FreqDropped)
                    s = Add(s, string.Format(L.T("Frekvence procesoru během testu klesla až na {0} % nejvyšší hodnoty: procesor snižoval výkon podle teploty a napájení, takže zátěž byla menší. U notebooků je to běžné.",
                                                 "During the test the processor frequency fell to {0} % of its highest value: the processor reduced its power according to temperature and power supply, so the load was lighter. This is common on laptops."),
                                             FreqPercent));
                return Add(s, HeatNotes);
            }
        }
        public bool RamNotStarted { get { return UseRam && RamBytes == 0; } }

        /// <summary>Poznámka k chybám ve velkých datech; v protokolu i ve zprávě zní stejně.</summary>
        public static string BigErrorsNote(long count)
        {
            return string.Format(L.T("z toho ve velkých datech {0} (příčinou může být i paměť RAM nebo její řadič)", "of these in the large data {0} (the cause may also be the RAM or the memory controller)"),
                                 count.ToString("N0"));
        }

        /// <summary>Rozsah frekvence procesoru během testu a její pokles. Začíná čárkou; prázdné, když frekvence není známa.</summary>
        public string FrequencyNote
        {
            get
            {
                if (double.IsNaN(MaxMhz)) return "";
                string lo = Fmt.Ghz(MinMhz), hi = Fmt.Ghz(MaxMhz);     // stejně vypsané krajní hodnoty se uvedou jednou, ne jako rozsah
                return ", " + (lo == hi ? string.Format(L.T("frekvence {0}", "frequency {0}"), hi)
                                        : string.Format(L.T("frekvence {0} – {1}", "frequency {0} – {1}"), lo, hi)) +
                       (FreqDropped ? " " + string.Format(L.T("(pokles na {0} % nejvyšší hodnoty)", "(fell to {0} % of the highest value)"), FreqPercent) : "");
            }
        }

        /// <summary>Poznámka k teplotě, která se za celý test nepohnula.</summary>
        public static string FrozenNote
        {
            get { return L.T("hodnota se za celý test nezměnila, nejspíš to není skutečné čidlo", "the value did not change during the whole test, so it is probably not a real sensor"); }
        }

        static string Add(string text, string sentence)
        {
            return sentence.Length == 0 ? text : text.Length == 0 ? sentence : text + " " + sentence;
        }

        /// <summary>Kolik procent instalované paměti test prověřil.</summary>
        int RamPercent { get { return (int)Math.Round(100.0 * RamBytes / Math.Max(1, SysInfo.InstalledBytes)); } }

        /// <summary>
        /// Co přesně v testu běželo: doba, vlákna, druh zátěže, množství paměti. Výsledek „bez chyb“ platí
        /// jen pro tento rozsah, proto se uvádí hned u něj.
        /// </summary>
        public string Scope
        {
            get
            {
                string time = Fmt.Duration(Elapsed);
                string s;
                if (Limit.Ticks <= 0) s = string.Format(L.T("Test běžel {0} (bez časového omezení).", "The test ran for {0} (no time limit)."), time);
                else if (Completed) s = string.Format(L.T("Test běžel celou nastavenou dobu {0}.", "The test ran for the whole set time of {0}."), time);
                else s = string.Format(L.T("Test běžel {0} z nastavených {1}.", "The test ran for {0} of the {1} set."), time, Fmt.Duration(Limit));
                if (StoppedOnError)
                    s = Add(s, L.T("Zastavil se sám hned po první chybě, protože byla zapnuta volba „Zastavit při první chybě“.", "It stopped by itself right after the first error, because the “Stop at the first error” option was on."));
                if (UseCpu)
                    s = Add(s, string.Format(Avx ? L.T("Procesor: zatíženo {0} z {1} vláken, zátěž: {2}, s instrukcemi AVX.", "Processor: {0} of {1} threads loaded, load: {2}, with AVX instructions.")
                                                 : L.T("Procesor: zatíženo {0} z {1} vláken, zátěž: {2}, bez instrukcí AVX.", "Processor: {0} of {1} threads loaded, load: {2}, without AVX instructions."),
                                             CpuThreads, SysInfo.Cpus.Length, LoadName(Load)));
                if (UseRam && RamBytes > 0)
                    s = Add(s, string.Format(L.T("Paměť: testováno {0}, tedy {1} % instalované paměti; úplných průchodů: {2}.", "Memory: {0} tested, that is {1} % of the installed memory; complete passes: {2}."),
                                             Fmt.Mem(RamBytes), RamPercent, RamPasses));
                return s;
            }
        }

        /// <summary>Co test neprověřil – aby výsledek „bez chyb“ netvrdil víc, než test udělal.</summary>
        public string NotCovered
        {
            get
            {
                string s = "";
                if (!UseRam) s = Add(s, L.T("Paměť RAM se netestovala.", "The RAM was not tested."));
                if (!UseCpu) s = Add(s, L.T("Procesor se zátěží netestoval.", "The processor was not tested under load."));
                int idle = SysInfo.Cpus.Length - CpuThreads;
                if (UseCpu && idle > 0)
                    s = Add(s, string.Format(L.T("Vlákna procesoru, která test nezatížil: {0}.", "Processor threads the test did not load: {0}."), idle));
                if (UseCpu && Load == CpuLoad.Light)
                    s = Add(s, L.T("Lehká zátěž procesor nezahřeje a nezatíží všechna jádra najednou; plnou zátěž vyzkoušejte zvlášť.",
                                   "The light load does not heat the processor or load all cores at once; test the full load separately."));
                else if (UseCpu)
                    s = Add(s, L.T("Nestabilitu, která se projeví jen při lehké, měnící se zátěži (typicky po snížení napětí procesoru), plná zátěž nenajde – na to je volba „Lehká zátěž“.",
                                   "Instability that shows only under a light, changing load (typically after undervolting the processor) is not found by a full load – the “Light load” setting is for that."));
                if (UseRam && RamBytes > 0)
                {
                    if (RamPercent < 100)
                        s = Add(s, string.Format(L.T("Zbylých {0} % instalované paměti test neprověřil: používají je Windows a ostatní programy nebo zůstala volná jako rezerva.",
                                                     "The remaining {0} % of the installed memory was not checked: it is used by Windows and other programs or was left free as a reserve."), 100 - RamPercent));
                    if (RamPasses == 0)
                        s = Add(s, L.T("Žádný průchod paměti nedoběhl celý, takže se na testované paměti nevystřídaly všechny vzory.", "No memory pass was completed, so not all patterns were applied to the tested memory."));
                }
                return s;
            }
        }

        /// <summary>Test neskončil chybou ani selháním: u takového výsledku se na obrazovce uvádí i rozsah testu.</summary>
        public bool Clean { get { return Failure == null && !RamNotStarted && !HasErrors; } }

        /// <summary>Text pod verdiktem v okně programu.</summary>
        public string ScreenAdvice { get { return Clean ? Scope + "\r\n" + Advice : Advice; } }

        public string ModeName
        {
            get { return UseCpu && UseRam ? L.T("procesor i paměť", "CPU and RAM") : UseCpu ? L.T("procesor", "CPU") : L.T("paměť RAM", "RAM"); }
        }

        public static string LoadName(CpuLoad load)
        {
            switch (load)
            {
                case CpuLoad.Heat: return L.T("největší zahřátí – malá data v mezipaměti procesoru", "maximum heat – small data in the CPU cache");
                case CpuLoad.Big: return L.T("velká data – procesor, řadič paměti a RAM", "large data – CPU, memory controller and RAM");
                case CpuLoad.Light: return L.T("lehká – jedno vlákno po druhém s pauzami", "light – one thread at a time with pauses");
                default: return L.T("střídavě největší zahřátí a velká data", "alternating maximum heat and large data");
            }
        }

        /// <summary>Barva a stručné slovo pro dlaždici s výsledkem.</summary>
        public Color Color
        {
            get
            {
                if (HasErrors || RamNotStarted || Failure != null) return Theme.Bad;
                if (WheaEvents > 0) return Theme.Warn;
                return Completed ? Theme.Good : Theme.Gray;
            }
        }

        public string Word
        {
            get
            {
                if (HasErrors) return L.T("Chyby", "Errors");
                if (RamNotStarted || Failure != null) return L.T("Selhal", "Failed");
                if (WheaEvents > 0) return L.T("Pozor", "Caution");
                return Completed ? L.T("Bez chyb", "No errors") : L.T("Zastaveno", "Stopped");
            }
        }

        /// <summary>Verdikt jednou větou.</summary>
        public string Headline
        {
            get
            {
                string time = Fmt.Duration(Elapsed);
                string s;
                if (Failure != null)
                    s = L.T("✖  Test skončil chybou programu: ", "✖  The test ended with a program error: ") + Failure;
                else if (RamNotStarted && !HasErrors)
                    s = L.T("✖  Test paměti se nepodařilo spustit: Windows nepřidělila žádnou paměť", "✖  The memory test could not start: Windows did not provide any memory") +
                        (RamAllocError != 0 ? " – " + Native.ErrorText(RamAllocError) : "") + ".";
                else if (HasErrors)
                {
                    string counts = UseCpu && UseRam ? string.Format(L.T("procesor: {0}, paměť: {1}", "CPU: {0}, RAM: {1}"), CpuErrors.ToString("N0"), RamErrors.ToString("N0"))
                                  : UseCpu ? string.Format(L.T("procesor: {0}", "CPU: {0}"), CpuErrors.ToString("N0"))
                                  : string.Format(L.T("paměť: {0}", "RAM: {0}"), RamErrors.ToString("N0"));
                    s = string.Format(L.T("✖  Test našel chyby – {0}. Počítač není stabilní.", "✖  The test found errors – {0}. The computer is not stable."), counts);
                }
                else if (WheaEvents > 0)
                    s = string.Format(L.T("⚠  Výpočty vyšly správně, ale Windows během testu zaznamenala hardwarové chyby (WHEA): {0}.",
                                          "⚠  The calculations were correct, but Windows logged hardware errors (WHEA) during the test: {0}."), WheaEvents);
                else if (Completed)
                    s = string.Format(L.T("✔  V tomto testu nebyly nalezeny chyby ({0}, {1}).", "✔  No errors found in this test ({0}, {1})."), ModeName, time);
                else
                    s = string.Format(L.T("■  Test zastaven po {0}; do té doby bez chyb.", "■  Test stopped after {0}; no errors until then."), time);
                if (Injected) s += "  " + L.T("Chyby byly vloženy uměle přepínačem --inject.", "The errors were injected artificially with the --inject switch.");
                return s;
            }
        }

        /// <summary>Co verdikt znamená a co dělat dál.</summary>
        public string Advice
        {
            get
            {
                if (Failure != null)
                    return L.T("Nejspíš jde o chybu programu, ne počítače – selhat ale program může i kvůli nestabilnímu počítači. Podrobnosti jsou v protokolu.",
                               "This is most likely a fault of the program, not of the computer – but an unstable computer can also make a program fail. Details are in the log.");
                if (RamNotStarted && !HasErrors)
                    return L.T("Zavřete ostatní programy nebo zadejte menší množství paměti a spusťte test znovu.", "Close other programs or enter a smaller amount of memory and start the test again.");
                if (HasErrors)
                    return L.T("Nalezená chyba je spolehlivý nález – bezchybný počítač tyto výpočty a zápisy zvládne vždy. Zkuste v BIOSu vypnout XMP/EXPO a přetaktování, zkontrolujte chlazení a usazení modulů a paměťové moduly otestujte po jednom. Podrobnosti jsou v protokolu.",
                               "An error found is a reliable finding – a sound computer always gets these calculations and writes right. Try turning off XMP/EXPO and overclocking in the BIOS, check the cooling and the seating of the modules, and test the memory modules one at a time. Details are in the log.") +
                           (CpuBigErrors > 0 ? " " + string.Format(L.T("Chyby ve velkých datech ({0}) může způsobit jádro procesoru, řadič paměti i sama paměť RAM.",
                                                                       "Errors in the large data ({0}) may come from the processor core, the memory controller or the RAM itself."), CpuBigErrors.ToString("N0")) : "") +
                           (HeatNotes.Length > 0 ? " " + HeatNotes : "");
                if (WheaEvents > 0)
                    return L.T("Hardware chybu sám zachytil a zpravidla i opravil, proto se ve výsledcích testu neprojevila. Hlásit ji může procesor nebo paměť, ale také sběrnice PCI Express či zařízení na ní – co to bylo, je u každého záznamu v protokolu a v Prohlížeči událostí Windows. Chyby procesoru nebo paměti jsou známka, že počítač pracuje na hraně, typicky při přetaktování nebo příliš nízkém napětí.",
                               "The hardware caught the error by itself and as a rule corrected it, so it did not show in the test results. It may be reported by the processor or the memory, but also by the PCI Express bus or a device on it – each record in the log and in the Windows Event Viewer says which. Errors of the processor or the memory are a sign that the computer runs on the edge, typically with overclocking or too low a voltage.");
                if (!Completed)
                    return L.T("Test byl zastaven dřív, než doběhl, takže vypovídá méně. Pro spolehlivější výsledek jej nechte doběhnout – aspoň hodinu, u nových modulů nebo po zapnutí XMP/EXPO raději několik hodin.",
                               "The test was stopped before it finished, so it tells less. For a more reliable result let it run to the end – at least an hour, and preferably several hours for new modules or after enabling XMP/EXPO.") +
                           (NotCovered.Length > 0 ? " " + NotCovered : "") + (Conditions.Length > 0 ? " " + Conditions : "");
                string a = L.T("Počítač v tomto testu pracoval správně.", "The computer worked correctly in this test.");
                if (Elapsed.TotalMinutes < 10)
                    a = Add(a, string.Format(L.T("Test ale trval jen {0}: tak krátký test odhalí jen hrubé závady a stabilitu nedokazuje. Nechte jej běžet aspoň hodinu.",
                                                 "But the test took only {0}: a test this short reveals only gross faults and does not prove stability. Let it run for at least an hour."), Fmt.Duration(Elapsed)));
                else if (Elapsed.TotalMinutes < 50)
                    a = Add(a, L.T("Na důkaz stability je ale příliš krátký: některé závady se projeví až po hodinách. Nechte jej běžet aspoň hodinu, u nových modulů nebo po zapnutí XMP/EXPO několik hodin.",
                                   "But it is too short to prove stability: some faults show only after hours. Let it run for at least an hour, and for several hours with new modules or after enabling XMP/EXPO."));
                else
                {
                    a = Add(a, L.T("Zvyšuje to jistotu, ale stabilitu to nedokazuje: některé závady se projeví až po mnoha hodinách nebo jen v situacích, které tento test nevyvolá.",
                                   "That raises confidence but does not prove stability: some faults show only after many hours or only in situations this test does not create."));
                    if (UseRam) a = Add(a, L.T("Pro konečný verdikt o paměti použijte i tester spouštěný z USB mimo Windows.", "For a definite verdict on the memory, also use a tester that boots from USB outside Windows."));
                }
                if (NotCovered.Length > 0) a = Add(a, NotCovered);
                return Add(a, Conditions);
            }
        }
    }

    /// <summary>Textová zpráva o počítači a posledním testu.</summary>
    internal static class Report
    {
        static string Lbl(string cs, string en)
        {
            // Popisky jsou v každém jazyce jinak dlouhé; za dvojtečkou je proto vždy aspoň jedna mezera.
            // Doplňuje se podle šířky, ne podle počtu znaků: čínské a japonské znaky zabírají v písmu
            // s pevnou šířkou dvě místa.
            string s = "  " + L.T(cs, en) + ":";
            return s + new string(' ', Math.Max(0, 25 - Width(s))) + " ";
        }

        /// <summary>Šířka textu v písmu s pevnou šířkou: znaky východoasijských písem se počítají dvakrát.</summary>
        static int Width(string s)
        {
            int w = 0;
            foreach (char c in s)
            {
                bool wide = c >= 0x1100 && (c <= 0x115F || (c >= 0x2E80 && c <= 0xA4CF) || (c >= 0xAC00 && c <= 0xD7A3) ||
                                            (c >= 0xF900 && c <= 0xFAFF) || (c >= 0xFE30 && c <= 0xFE4F) ||
                                            (c >= 0xFF00 && c <= 0xFF60) || (c >= 0xFFE0 && c <= 0xFFE6));
                w += wide ? 2 : 1;
            }
            return w;
        }

        public static void AppendSystem(StringBuilder sb)
        {
            sb.AppendLine(Lbl("Procesor", "Processor") + SysInfo.CpuName);
            sb.AppendLine(Lbl("Jádra a vlákna", "Cores and threads") + SysInfo.CoreCount + " / " + SysInfo.Cpus.Length +
                          (SysInfo.L3 > 0 ? "   (L1 " + Fmt.Mem(SysInfo.L1Data) + ", L2 " + Fmt.Mem(SysInfo.L2) + ", L3 " + Fmt.Mem(SysInfo.L3) + ")" : ""));
            sb.AppendLine(Lbl("Zátěž AVX", "AVX load") + (Kernels.AvxAvailable ? L.T("ano", "yes") : string.Format(L.T("ne – {0}", "no – {0}"), Kernels.AvxProblem)));
            sb.AppendLine(Lbl("Paměť RAM", "RAM") + string.Format(L.T("{0} instalováno, {1} dostupno pro Windows", "{0} installed, {1} usable by Windows"), Fmt.Mem(SysInfo.InstalledBytes), Fmt.Mem(SysInfo.VisibleBytes)));
            string m = SysInfo.Modules;
            if (!string.IsNullOrEmpty(m)) sb.AppendLine(Lbl("Paměťové moduly", "Memory modules") + m);
            sb.AppendLine(Lbl("Systém", "System") + SysInfo.OsName);
            sb.AppendLine(Lbl("Program", "Program") + SysInfo.Runtime);
        }

        public static string Build(RunSummary r, string log)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(App.NameVersion + L.T(" – zpráva", " – report"));
            sb.AppendLine(L.T("Vytvořeno: ", "Created: ") + DateTime.Now.ToString(L.DateTimeFormat));
            sb.AppendLine();
            string head = L.T("Počítač", "Computer");
            sb.AppendLine(head);
            sb.AppendLine(new string('-', Width(head)));
            AppendSystem(sb);
            sb.AppendLine();
            if (r != null)
            {
                head = L.T("Poslední test", "Last test");
                sb.AppendLine(head);
                sb.AppendLine(new string('-', Width(head)));
                sb.AppendLine(Lbl("Výsledek", "Result") + r.Headline);
                sb.AppendLine(Lbl("Rozsah testu", "Scope of the test") + r.Scope);
                sb.AppendLine(Lbl("Co to znamená", "What it means") + r.Advice);
                sb.AppendLine(Lbl("Testováno", "Tested") + r.ModeName);
                sb.AppendLine(Lbl("Spuštěn", "Started") + r.Started.ToString(L.DateTimeFormat));
                sb.AppendLine(Lbl("Trvání", "Duration") + (r.Limit.Ticks > 0 ? string.Format(L.T("{0} z nastavených {1}", "{0} of the {1} set"), Fmt.Duration(r.Elapsed), Fmt.Duration(r.Limit))
                                                                           : string.Format(L.T("{0} (bez časového omezení)", "{0} (no time limit)"), Fmt.Duration(r.Elapsed))));
                if (r.UseCpu)
                {
                    sb.AppendLine(Lbl("Test procesoru", "CPU test") + string.Format(L.T("{0} z {1}", "{0} of {1}"), Fmt.Threads(r.CpuThreads), SysInfo.Cpus.Length) + ", " + RunSummary.LoadName(r.Load) + ", " +
                                  (r.Avx ? L.T("s AVX", "with AVX") : L.T("bez AVX", "without AVX")));
                    sb.AppendLine(Lbl("Ověřené výpočty", "Verified calculations") + r.CpuBlocks.ToString("N0"));
                    sb.AppendLine(Lbl("Chyby procesoru", "CPU errors") + r.CpuErrors.ToString("N0") + (r.BadCpus.Length > 0 ? "  (" + r.BadCpus + ")" : "") +
                                  (r.CpuBigErrors > 0 ? "; " + RunSummary.BigErrorsNote(r.CpuBigErrors) : ""));
                }
                if (r.UseRam)
                {
                    sb.AppendLine(Lbl("Test paměti", "RAM test") + string.Format(L.T("{0} = {1} % instalované paměti, {2}, zamknuto v RAM: {3}", "{0} = {1} % of installed memory, {2}, locked in RAM: {3}"),
                                  Fmt.Mem(r.RamBytes), (100.0 * r.RamBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0"), Fmt.Threads(r.RamThreads), Fmt.Mem(r.RamLocked)));
                    sb.AppendLine(Lbl("Průchody", "Passes") + string.Format(L.T("{0} úplných; zapsáno a ověřeno celkem {1}", "{0} complete; written and verified in total {1}"), r.RamPasses, Fmt.Mem(r.RamSwept)));
                    sb.AppendLine(Lbl("Chyby paměti", "RAM errors") + r.RamErrors.ToString("N0") +
                                  (r.RamErrors > 0 ? "  (" + string.Format(L.T("lišící se bity: {0}", "differing bits: {0}"), BitList(r.RamBadBits)) + ")" : ""));
                }
                sb.AppendLine(Lbl("Události WHEA", "WHEA events") + r.WheaEvents);
                if (r.Slept.TotalSeconds >= 1)
                    sb.AppendLine(Lbl("Spánek počítače", "Computer sleep") + string.Format(L.T("{0} během testu; do času testu se nepočítá", "{0} during the test; not counted in the test time"), Fmt.Duration(r.Slept)));
                sb.AppendLine(Lbl("Vytížení procesoru", "CPU load") + string.Format(L.T("průměrně {0} %", "average {0} %"), r.AvgLoad.ToString("0")) + r.FrequencyNote);
                if (r.LimitText.Length > 0) sb.AppendLine(Lbl("Omezení výkonu", "Performance limit") + r.LimitText);
                if (r.HasBattery)
                    sb.AppendLine(Lbl("Napájení", "Power") + (r.OnBattery ? L.T("aspoň část testu běžela na baterii", "at least part of the test ran on battery")
                                                                        : L.T("nabíječka připojena po celý test", "charger connected for the whole test")));
                sb.AppendLine(Lbl("Teplota", "Temperature") + (double.IsNaN(r.MaxTemp) ? L.T("Windows ji bez ovladače neposkytují", "Windows does not provide it without a driver")
                              : string.Format(L.T("nejvýše {0} °C (tepelná zóna ACPI – nemusí to být teplota jader)", "at most {0} °C (ACPI thermal zone – not necessarily the core temperature)"), r.MaxTemp.ToString("0.0")) +
                                (r.TempFrozen ? "; " + RunSummary.FrozenNote : "")));
                if (r.LogPath.Length > 0) sb.AppendLine(Lbl("Protokol na disku", "Log on disk") + r.LogPath);
                sb.AppendLine();
            }
            if (!string.IsNullOrEmpty(log))
            {
                head = L.T("Protokol", "Log");
                sb.AppendLine(head);
                sb.AppendLine(new string('-', Width(head)));
                sb.AppendLine(log.TrimEnd());
            }
            return App.HideUserPaths(sb.ToString());     // zpráva se posílá dál: bez jména uživatele Windows v cestách
        }

        /// <summary>Čísla bitů nastavených v masce (0 = nejnižší).</summary>
        public static string BitList(ulong mask)
        {
            StringBuilder sb = new StringBuilder();
            int n = 0;
            for (int i = 0; i < 64; i++)
            {
                if ((mask >> i & 1) == 0) continue;
                if (++n > 12) { sb.Append("…"); break; }
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(i);
            }
            return sb.ToString();
        }
    }
}
