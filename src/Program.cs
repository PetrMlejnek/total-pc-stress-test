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
        public string Lang;           // --lang cs|en: jazyk rozhraní pro toto spuštění (jinak uložená volba nebo jazyk Windows)
        public bool SwitchLang;       // --switchlang: po prodlevě --shotdelay přepnout jazyk (zkouška přepínání)
        public string AutoStart;      // --autostart cpu|ram|both: spustit test hned, bez dotazu
        public int Seconds;           // --seconds N: délka testu v sekundách
        public int Threads;           // --threads N: počet zatížených vláken procesoru
        public int RamThreads;        // --ramthreads N: počet vláken testu paměti
        public int Mb;                // --mb N: množství testované paměti v MB
        public string CpuLoad;        // --cpuload mixed|heat|big
        public int Inject = -1;       // --inject N: po N sekundách vložit chybu do jednoho výsledku a jedné paměťové buňky
        public int StopAfter = -1;    // --stopafter N: po N sekundách testu stisknout Zastavit a změřit, za jak dlouho test skončí
        public bool NoAvx;            // --noavx: nepoužít zátěž AVX
        public int WorkW, WorkH;      // --workarea ŠxV: tvářit se, že pracovní plocha obrazovky má tuto velikost (zkouška malých obrazovek)
        public float Zoom = 1f;       // --zoom 1.5: napodobit zvětšené zobrazení Windows (měřítko 150 %)
        public bool SimBattery;       // --simbattery: tvářit se, že počítač běží na baterii
        public int SimThrottle = -1;  // --simthrottle N: po N sekundách testu hlásit frekvenci procesoru sníženou na 60 %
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

        public static Options Parse(string[] a)
        {
            Options o = new Options();
            for (int i = 0; i < a.Length; i++)
            {
                string s = a[i].ToLowerInvariant();
                string next = i + 1 < a.Length ? a[i + 1] : null;
                int n;
                switch (s)
                {
                    case "--switchlang": o.SwitchLang = true; break;
                    case "--noavx": o.NoAvx = true; break;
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

    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Options opt = Options.Parse(args);
            if (!string.IsNullOrEmpty(opt.DataDir)) App.DataDir = Path.GetFullPath(opt.DataDir);
            L.Init(opt.Lang);
            Theme.Zoom = opt.Zoom;
            Power.Simulate = opt.SimBattery;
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

        public int CpuThreads;
        public CpuLoad Load;
        public bool Avx;
        public long CpuBlocks, CpuErrors;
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
        public double MaxTemp = double.NaN, MaxMhz = double.NaN, MinMhz = double.NaN;

        public bool HasErrors { get { return CpuErrors > 0 || RamErrors > 0; } }

        /// <summary>Frekvence procesoru během testu klesla pod 80 % nejvyšší hodnoty.</summary>
        public bool FreqDropped { get { return UseCpu && !double.IsNaN(MinMhz) && !double.IsNaN(MaxMhz) && MaxMhz > 0 && MinMhz < 0.8 * MaxMhz; } }
        public int FreqPercent { get { return FreqDropped ? (int)Math.Round(100.0 * MinMhz / MaxMhz) : 100; } }

        /// <summary>Podmínky, které test zmírnily: běh na baterii, snížená frekvence procesoru.</summary>
        public string Conditions
        {
            get
            {
                string s = "";
                if (OnBattery)
                    s += L.T(" Test běžel na baterii, kdy procesor nejede naplno – zopakujte jej s připojenou nabíječkou.",
                             " The test ran on battery, when the processor does not run at full power – repeat it with the charger plugged in.");
                if (FreqDropped)
                    s += L.T(" Frekvence procesoru během testu klesla až na ", " During the test the processor frequency fell to ") + FreqPercent +
                         L.T(" % nejvyšší hodnoty: procesor snižoval výkon podle teploty a napájení, takže zátěž byla menší. U notebooků je to běžné.",
                             " % of its highest value: the processor reduced its power according to temperature and power supply, so the load was lighter. This is common on laptops.");
                return s;
            }
        }
        public bool RamNotStarted { get { return UseRam && RamBytes == 0; } }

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
                    s = L.T("✖  Test paměti se nepodařilo spustit: Windows nepřidělil žádnou paměť", "✖  The memory test could not start: Windows did not provide any memory") +
                        (RamAllocError != 0 ? " – " + Native.ErrorText(RamAllocError) : "") + ".";
                else if (HasErrors)
                {
                    s = L.T("✖  Test našel chyby", "✖  The test found errors") + " – ";
                    if (UseCpu) s += L.T("procesor: ", "CPU: ") + CpuErrors.ToString("N0");
                    if (UseCpu && UseRam) s += ", ";
                    if (UseRam) s += L.T("paměť: ", "RAM: ") + RamErrors.ToString("N0");
                    s += L.T(". Počítač není stabilní.", ". The computer is not stable.");
                }
                else if (WheaEvents > 0)
                    s = L.T("⚠  Výpočty vyšly správně, ale Windows během testu zaznamenal hardwarové chyby (WHEA): ", "⚠  The calculations were correct, but Windows logged hardware errors (WHEA) during the test: ") + WheaEvents + ".";
                else if (Completed)
                    s = L.T("✔  Test doběhl bez chyb (", "✔  The test finished without errors (") + ModeName + ", " + time + ").";
                else
                    s = L.T("■  Test zastaven po ", "■  Test stopped after ") + time + L.T("; do té doby bez chyb.", "; no errors until then.");
                if (Injected) s += L.T("  Chyby byly vloženy uměle přepínačem --inject.", "  The errors were injected artificially with the --inject switch.");
                return s;
            }
        }

        /// <summary>Co verdikt znamená a co dělat dál.</summary>
        public string Advice
        {
            get
            {
                if (Failure != null) return L.T("To je chyba programu, ne počítače. Podrobnosti jsou v protokolu.", "This is a fault of the program, not of the computer. Details are in the log.");
                if (RamNotStarted && !HasErrors)
                    return L.T("Zavřete ostatní programy nebo zadejte menší množství paměti a spusťte test znovu.", "Close other programs or enter a smaller amount of memory and start the test again.");
                if (HasErrors)
                    return L.T("Nalezená chyba je spolehlivý nález – bezchybný počítač tyto výpočty a zápisy zvládne vždy. Zkuste v BIOSu vypnout XMP/EXPO a přetaktování, zkontrolujte chlazení a usazení modulů a paměťové moduly otestujte po jednom. Podrobnosti jsou v protokolu.",
                               "An error found is a reliable finding – a sound computer always gets these calculations and writes right. Try turning off XMP/EXPO and overclocking in the BIOS, check the cooling and the seating of the modules, and test the memory modules one at a time. Details are in the log.");
                if (WheaEvents > 0)
                    return L.T("Procesor nebo paměť chybu samy zachytily a opravily, proto se ve výsledcích neprojevila. Je to ale známka, že počítač pracuje na hraně – typicky při přetaktování nebo příliš nízkém napětí. Podrobnosti jsou v protokolu a v Prohlížeči událostí Windows.",
                               "The processor or memory caught and corrected the error by itself, so it did not show in the results. It is still a sign that the computer runs on the edge – typically with overclocking or too low a voltage. Details are in the log and in the Windows Event Viewer.");
                if (!Completed)
                    return L.T("Zastavený test nic nezaručuje. Pro spolehlivější výsledek jej nechte doběhnout – aspoň hodinu, u nových modulů nebo po zapnutí XMP/EXPO raději několik hodin.",
                               "A stopped test guarantees nothing. For a more reliable result let it run to the end – at least an hour, and preferably several hours for new modules or after enabling XMP/EXPO.") + Conditions;
                string a = L.T("Počítač v tomto testu pracoval správně. Zvyšuje to jistotu, ale stabilitu to nedokazuje: některé závady se projeví až po hodinách", "The computer worked correctly in this test. That raises confidence but does not prove stability: some faults show only after hours");
                a += UseRam ? L.T(" nebo jen v paměti, kterou právě používá Windows.", " or only in memory that Windows is using at the moment.") : ".";
                if (Elapsed.TotalMinutes < 50) a += L.T(" Krátký test odhalí jen hrubé závady – pro větší jistotu jej nechte běžet aspoň hodinu.", " A short test reveals only gross faults – to be more certain, let it run for at least an hour.");
                else if (UseRam) a += L.T(" Pro konečný verdikt o paměti použijte i tester spouštěný z USB mimo Windows.", " For a definite verdict on the memory, also use a tester that boots from USB outside Windows.");
                return a + Conditions;
            }
        }
    }

    /// <summary>Textová zpráva o počítači a posledním testu.</summary>
    internal static class Report
    {
        static string Lbl(string cs, string en)
        {
            return ("  " + L.T(cs, en) + ":").PadRight(26);
        }

        public static void AppendSystem(StringBuilder sb)
        {
            sb.AppendLine(Lbl("Procesor", "Processor") + SysInfo.CpuName);
            sb.AppendLine(Lbl("Jádra a vlákna", "Cores and threads") + SysInfo.CoreCount + " / " + SysInfo.Cpus.Length +
                          (SysInfo.L3 > 0 ? "   (L1 " + Fmt.Mem(SysInfo.L1Data) + ", L2 " + Fmt.Mem(SysInfo.L2) + ", L3 " + Fmt.Mem(SysInfo.L3) + ")" : ""));
            sb.AppendLine(Lbl("Zátěž AVX", "AVX load") + (Kernels.AvxAvailable ? L.T("ano", "yes") : L.T("ne – ", "no – ") + Kernels.AvxProblem));
            sb.AppendLine(Lbl("Paměť RAM", "RAM") + Fmt.Mem(SysInfo.InstalledBytes) + L.T(" instalováno, ", " installed, ") + Fmt.Mem(SysInfo.VisibleBytes) + L.T(" dostupno pro Windows", " usable by Windows"));
            string m = SysInfo.Modules;
            if (!string.IsNullOrEmpty(m)) sb.AppendLine(Lbl("Paměťové moduly", "Memory modules") + m);
            sb.AppendLine(Lbl("Systém", "System") + SysInfo.OsName);
        }

        public static string Build(RunSummary r, string log)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(App.NameVersion + L.T(" – zpráva", " – report"));
            sb.AppendLine(L.T("Vytvořeno: ", "Created: ") + DateTime.Now.ToString(L.DateTimeFormat));
            sb.AppendLine();
            string head = L.T("Počítač", "Computer");
            sb.AppendLine(head);
            sb.AppendLine(new string('-', head.Length));
            AppendSystem(sb);
            sb.AppendLine();
            if (r != null)
            {
                head = L.T("Poslední test", "Last test");
                sb.AppendLine(head);
                sb.AppendLine(new string('-', head.Length));
                sb.AppendLine(Lbl("Výsledek", "Result") + r.Headline);
                sb.AppendLine(Lbl("Co to znamená", "What it means") + r.Advice);
                sb.AppendLine(Lbl("Testováno", "Tested") + r.ModeName);
                sb.AppendLine(Lbl("Spuštěn", "Started") + r.Started.ToString(L.DateTimeFormat));
                sb.AppendLine(Lbl("Trvání", "Duration") + Fmt.Duration(r.Elapsed) +
                              (r.Limit.Ticks > 0 ? L.T(" z nastavených ", " of the ") + Fmt.Duration(r.Limit) + L.T("", " set") : L.T(" (bez časového omezení)", " (no time limit)")));
                if (r.UseCpu)
                {
                    sb.AppendLine(Lbl("Test procesoru", "CPU test") + Fmt.Threads(r.CpuThreads) + L.T(" z ", " of ") + SysInfo.Cpus.Length + ", " + RunSummary.LoadName(r.Load) +
                                  (r.Avx ? L.T(", s AVX", ", with AVX") : L.T(", bez AVX", ", without AVX")));
                    sb.AppendLine(Lbl("Ověřené výpočty", "Verified calculations") + r.CpuBlocks.ToString("N0"));
                    sb.AppendLine(Lbl("Chyby procesoru", "CPU errors") + r.CpuErrors.ToString("N0") + (r.BadCpus.Length > 0 ? "  (" + r.BadCpus + ")" : ""));
                }
                if (r.UseRam)
                {
                    sb.AppendLine(Lbl("Test paměti", "RAM test") + Fmt.Mem(r.RamBytes) + " = " + (100.0 * r.RamBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0") +
                                  L.T(" % instalované paměti, ", " % of installed memory, ") + Fmt.Threads(r.RamThreads) + L.T(", zamknuto v RAM: ", ", locked in RAM: ") + Fmt.Mem(r.RamLocked));
                    sb.AppendLine(Lbl("Průchody", "Passes") + r.RamPasses + L.T(" úplných; zapsáno a ověřeno celkem ", " complete; written and verified in total ") + Fmt.Mem(r.RamSwept));
                    sb.AppendLine(Lbl("Chyby paměti", "RAM errors") + r.RamErrors.ToString("N0") + (r.RamErrors > 0 ? L.T("  (lišící se bity: ", "  (differing bits: ") + BitList(r.RamBadBits) + ")" : ""));
                }
                sb.AppendLine(Lbl("Události WHEA", "WHEA events") + r.WheaEvents);
                sb.AppendLine(Lbl("Vytížení procesoru", "CPU load") + L.T("průměrně ", "average ") + r.AvgLoad.ToString("0") + " %" +
                              (!double.IsNaN(r.MaxMhz) ? L.T(", frekvence ", ", frequency ") + Fmt.Ghz(r.MinMhz) + " – " + Fmt.Ghz(r.MaxMhz) : "") +
                              (r.FreqDropped ? L.T(" (pokles na ", " (fell to ") + r.FreqPercent + L.T(" % nejvyšší hodnoty)", " % of the highest value)") : ""));
                if (r.HasBattery)
                    sb.AppendLine(Lbl("Napájení", "Power") + (r.OnBattery ? L.T("aspoň část testu běžela na baterii", "at least part of the test ran on battery")
                                                                        : L.T("nabíječka připojena po celý test", "charger connected for the whole test")));
                sb.AppendLine(Lbl("Teplota", "Temperature") + (double.IsNaN(r.MaxTemp) ? L.T("Windows ji bez ovladače neposkytuje", "Windows does not provide it without a driver")
                              : L.T("nejvýše ", "at most ") + r.MaxTemp.ToString("0.0") + L.T(" °C (tepelná zóna ACPI – nemusí to být teplota jader)", " °C (ACPI thermal zone – not necessarily the core temperature)")));
                if (r.LogPath.Length > 0) sb.AppendLine(Lbl("Protokol na disku", "Log on disk") + r.LogPath);
                sb.AppendLine();
            }
            if (!string.IsNullOrEmpty(log))
            {
                head = L.T("Protokol", "Log");
                sb.AppendLine(head);
                sb.AppendLine(new string('-', head.Length));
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
