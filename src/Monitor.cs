using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;
using System.Threading;

namespace TotalPcStressTest
{
    /// <summary>Napájení počítače: ze sítě, nebo z baterie (notebooky).</summary>
    internal static class Power
    {
        /// <summary>Vývojový přepínač --simbattery: tvářit se, že počítač běží na baterii.</summary>
        public static bool Simulate;

        public static bool HasBattery
        {
            get
            {
                if (Simulate) return true;
                try { return (System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0; }
                catch (Exception) { return false; }
            }
        }

        /// <summary>Počítač právě běží na baterii (nabíječka není připojená).</summary>
        public static bool OnBattery
        {
            get
            {
                if (Simulate) return true;
                try { return HasBattery && System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline; }
                catch (Exception) { return false; }
            }
        }

        /// <summary>Nabití baterie v procentech, −1 když není známo.</summary>
        public static int Percent
        {
            get
            {
                if (Simulate) return 62;
                try
                {
                    float p = System.Windows.Forms.SystemInformation.PowerStatus.BatteryLifePercent;
                    return p >= 0f && p <= 1f ? (int)Math.Round(p * 100) : -1;
                }
                catch (Exception) { return -1; }
            }
        }

        public static string PercentText
        {
            get { int p = Percent; return p >= 0 ? " (" + p + " %)" : ""; }
        }

        /// <summary>Stav napájení jednou větou do protokolu.</summary>
        public static string Describe()
        {
            int p = Percent;
            if (OnBattery) return L.T("počítač běží na baterii", "the computer runs on battery") + PercentText;
            return L.T("nabíječka připojena", "charger connected") + (p >= 0 ? " " + string.Format(L.T("(baterie {0} %)", "(battery {0} %)"), p) : "");
        }
    }

    /// <summary>Jedno měření stavu počítače.</summary>
    internal sealed class Sample
    {
        public int Seq;
        public float Total;                 // vytížení procesoru celkem, %
        public float[] Core;                // vytížení jednotlivých logických procesorů, %
        public double Mhz = double.NaN;     // skutečná frekvence procesoru (není-li známa, NaN)
        public double TempC = double.NaN;   // teplota z tepelné zóny ACPI (není-li žádná, NaN)
        public double PerfLimit = double.NaN;   // kolik procent jmenovitého výkonu smí procesor právě nejvýš podat (Windows údaj nemá: NaN)
        public string TempZone = "";
        public long MemTotal, MemAvail;

        public float MemPercent { get { return MemTotal > 0 ? 100f * (MemTotal - MemAvail) / MemTotal : 0f; } }
    }

    /// <summary>
    /// Jednou za sekundu měří vytížení procesoru (celkem i po vláknech), frekvenci, teplotu a obsazení paměti.
    /// Nic z toho nevyžaduje oprávnění správce ani ovladač.
    /// </summary>
    internal sealed class SystemMonitor
    {
        const int SystemProcessorPerformanceInformation = 8;
        const int Record = 48;      // velikost jednoho záznamu SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION

        /// <summary>
        /// Vývojový přepínač --oldcounters: nepoužít čítače, které Windows 7 nemá (výkon procesoru v procentech
        /// jmenovité frekvence a tepelné zóny), aby šlo na novějších Windows vyzkoušet, jak se program zachová tam.
        /// </summary>
        public static bool OldCounters;

        volatile bool stop;
        volatile Sample latest;
        Thread thread;
        long[] prevIdle, prevTotal;
        IntPtr query, perfCounter, tempCounter, limitCounter;
        bool tempInTenths;

        public Sample Latest { get { return latest; } }

        public void Start()
        {
            thread = new Thread(Loop);
            L.Apply(thread);
            thread.IsBackground = true;
            thread.Name = "Sledování počítače";
            thread.Priority = ThreadPriority.AboveNormal;     // aby měření běželo i při plné zátěži
            thread.Start();
        }

        public void Stop() { stop = true; }

        void OpenCounters()
        {
            try
            {
                if (Native.PdhOpenQuery(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
                // Frekvence: čítač výkonu v procentech jmenovité frekvence (vidí i turbo) mají Windows 8 a novější.
                // Windows 7 znají jen podíl nejvyšší frekvence – z něj je vidět aspoň to, že procesor zpomalil.
                if (OldCounters || Native.PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out perfCounter) != 0)
                {
                    if (Native.PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% of Maximum Frequency", IntPtr.Zero, out perfCounter) != 0) perfCounter = IntPtr.Zero;
                }
                // Teplota: tepelné zóny mají jako čítač až Windows 8; jinde zůstane teplota neznámá.
                if (OldCounters) tempCounter = IntPtr.Zero;
                else if (Native.PdhAddEnglishCounter(query, @"\Thermal Zone Information(*)\High Precision Temperature", IntPtr.Zero, out tempCounter) == 0) tempInTenths = true;
                else if (Native.PdhAddEnglishCounter(query, @"\Thermal Zone Information(*)\Temperature", IntPtr.Zero, out tempCounter) != 0) tempCounter = IntPtr.Zero;
                // Limit výkonu: pod 100 % ho sráží firmware počítače (teplota, napájení) nebo plán napájení Windows.
                // Čítač mají Windows 8 a novější; kde chybí, údaj se prostě vynechá.
                if (OldCounters || Native.PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% Performance Limit", IntPtr.Zero, out limitCounter) != 0) limitCounter = IntPtr.Zero;
                Native.PdhCollectQueryData(query);
            }
            catch (Exception) { query = IntPtr.Zero; }       // čítače výkonu nejsou k dispozici
        }

        void Loop()
        {
            OpenCounters();
            int n = SysInfo.Cpus.Length, seq = 0;
            prevIdle = new long[n]; prevTotal = new long[n];
            long[] idle = new long[n], total = new long[n];
            bool have = ReadTimes(prevIdle, prevTotal);
            while (!stop)
            {
                for (int w = 0; w < 10 && !stop; w++) Thread.Sleep(100);
                if (stop) break;
                try
                {
                    Sample s = new Sample();
                    s.Seq = ++seq;
                    s.Core = new float[n];
                    if (ReadTimes(idle, total))
                    {
                        if (have)
                        {
                            double sum = 0;
                            for (int i = 0; i < n; i++)
                            {
                                long dt = total[i] - prevTotal[i], di = idle[i] - prevIdle[i];
                                float p = dt > 0 ? 100f * (dt - di) / dt : 0f;
                                if (p < 0) p = 0; if (p > 100) p = 100;
                                s.Core[i] = p;
                                sum += p;
                            }
                            s.Total = n > 0 ? (float)(sum / n) : 0f;
                        }
                        Array.Copy(idle, prevIdle, n);
                        Array.Copy(total, prevTotal, n);
                        have = true;
                    }
                    ReadCounters(s);
                    Native.MEMORYSTATUSEX m = Native.MemoryStatus();
                    s.MemTotal = (long)m.ullTotalPhys;
                    s.MemAvail = (long)m.ullAvailPhys;
                    latest = s;
                }
                catch (Exception) { }       // měření se nepovedlo (při testu paměti nemusí být kde vzít paměť): zkusí se za sekundu znovu, program kvůli tomu nespadne
            }
            if (query != IntPtr.Zero) Native.PdhCloseQuery(query);
        }

        /// <summary>Čas nečinnosti a celkový čas každého logického procesoru (po skupinách procesorů).</summary>
        bool ReadTimes(long[] idle, long[] total)
        {
            int pos = 0;
            int groups = Math.Max(1, (int)Native.GetActiveProcessorGroupCount());
            for (ushort g = 0; g < groups; g++)
            {
                int cnt = (int)Native.GetActiveProcessorCount(g);
                if (cnt <= 0 || pos + cnt > idle.Length) return false;
                IntPtr buf = Marshal.AllocHGlobal(cnt * Record);
                try
                {
                    int ret, st;
                    ushort grp = g;
                    try { st = Native.NtQuerySystemInformationEx(SystemProcessorPerformanceInformation, ref grp, 2, buf, cnt * Record, out ret); }
                    catch (EntryPointNotFoundException) { st = -1; }
                    if (st != 0 && groups == 1) st = Native.NtQuerySystemInformation(SystemProcessorPerformanceInformation, buf, cnt * Record, out ret);
                    if (st != 0) return false;
                    for (int i = 0; i < cnt; i++)
                    {
                        long id = Marshal.ReadInt64(buf, i * Record), kernel = Marshal.ReadInt64(buf, i * Record + 8), user = Marshal.ReadInt64(buf, i * Record + 16);
                        idle[pos] = id;
                        total[pos] = kernel + user;      // čas jádra systému v sobě zahrnuje i nečinnost
                        pos++;
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            return pos == idle.Length;
        }

        void ReadCounters(Sample s)
        {
            if (query == IntPtr.Zero) return;
            try
            {
                if (Native.PdhCollectQueryData(query) != 0) return;
                if (perfCounter != IntPtr.Zero && SysInfo.NominalMhz > 0)
                {
                    uint type;
                    Native.PDH_FMT_COUNTERVALUE v;
                    if (Native.PdhGetFormattedCounterValue(perfCounter, Native.PDH_FMT_DOUBLE | Native.PDH_FMT_NOCAP100, out type, out v) == 0 && ValidStatus(v.CStatus) && v.DoubleValue > 0)
                        s.Mhz = SysInfo.NominalMhz * v.DoubleValue / 100.0;
                }
                if (limitCounter != IntPtr.Zero)
                {
                    uint limitType;
                    Native.PDH_FMT_COUNTERVALUE limit;
                    if (Native.PdhGetFormattedCounterValue(limitCounter, Native.PDH_FMT_DOUBLE | Native.PDH_FMT_NOCAP100, out limitType, out limit) == 0 && ValidStatus(limit.CStatus) &&
                        limit.DoubleValue > 0 && limit.DoubleValue <= 1000)
                        s.PerfLimit = limit.DoubleValue;
                }
                if (tempCounter != IntPtr.Zero) ReadTemperature(s);
            }
            catch (Exception) { }
        }

        /// <summary>Stav hodnoty čítače: 0 = platná, 1 = platná a jiná než minule. Obojí je v pořádku.</summary>
        static bool ValidStatus(uint status) { return status == 0 || status == 1; }

        /// <summary>Nejvyšší teplota ze všech tepelných zón ACPI, které Windows zná.</summary>
        void ReadTemperature(Sample s)
        {
            uint size = 0, count;
            uint st = Native.PdhGetFormattedCounterArray(tempCounter, Native.PDH_FMT_DOUBLE, ref size, out count, IntPtr.Zero);
            if (st != Native.PDH_MORE_DATA || size == 0) return;
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (Native.PdhGetFormattedCounterArray(tempCounter, Native.PDH_FMT_DOUBLE, ref size, out count, buf) != 0) return;
                for (int i = 0; i < count; i++)
                {
                    int off = i * 24;       // PDH_FMT_COUNTERVALUE_ITEM: ukazatel na název, stav, hodnota
                    if (!ValidStatus((uint)Marshal.ReadInt32(buf, off + 8))) continue;
                    double raw = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(buf, off + 16));
                    double c = (tempInTenths ? raw / 10.0 : raw) - 273.15;
                    if (c < -50 || c > 150) continue;       // nesmyslná hodnota
                    if (double.IsNaN(s.TempC) || c > s.TempC)
                    {
                        s.TempC = c;
                        s.TempZone = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buf, off)) ?? "";
                    }
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }

    /// <summary>Záznam z protokolu událostí Windows.</summary>
    internal sealed class EventNote
    {
        public long RecordId;
        public DateTime Time;
        public string Provider = "";
        public int Id;
        public int Level;           // 1 kritická, 2 chyba, 3 upozornění, 4 informace
        public string Text = "";

        public bool IsWhea { get { return Provider.IndexOf("WHEA", StringComparison.OrdinalIgnoreCase) >= 0; } }

        /// <summary>Záznam WHEA, který hlásí chybu (kritická, chyba, upozornění), ne jen informaci.</summary>
        public bool IsHardwareError { get { return IsWhea && Level <= 3; } }

        /// <summary>Záznam, že firmware počítače omezuje rychlost procesoru (Kernel-Processor-Power, událost 37).</summary>
        public bool IsFirmwareLimit { get { return Id == 37 && Provider.IndexOf("Kernel-Processor-Power", StringComparison.OrdinalIgnoreCase) >= 0; } }

        /// <summary>
        /// Kdo chybu WHEA hlásí, podle čísla události. Záznam nemusí patřit procesoru ani paměti:
        /// událost 17 bývá opravená chyba na sběrnici PCI Express (grafická karta, disk NVMe, síťová karta).
        /// </summary>
        string WheaSource
        {
            get
            {
                switch (Id)
                {
                    case 18:
                    case 19: return L.T("hlásí procesor (kontrola stroje)", "reported by the processor (machine check)");
                    case 47: return L.T("paměť", "memory");
                    case 17: return L.T("obvykle sběrnice PCI Express nebo zařízení na ní, ne procesor ani paměť", "usually the PCI Express bus or a device on it, not the processor or the memory");
                    default: return "";
                }
            }
        }

        public string Describe()
        {
            string kind;
            string source = WheaSource;
            if (IsWhea) kind = string.Format(L.T("hardwarová chyba (WHEA-Logger, událost {0})", "hardware error (WHEA-Logger, event {0})"), source.Length > 0 ? Id + ": " + source : Id.ToString());
            else if (IsFirmwareLimit) kind = L.T("firmware počítače omezuje rychlost procesoru (Kernel-Processor-Power 37)", "the computer's firmware is limiting the processor speed (Kernel-Processor-Power 37)");
            else if (Id == 41) kind = L.T("počítač se restartoval bez řádného vypnutí (Kernel-Power 41)", "the computer restarted without a clean shutdown (Kernel-Power 41)");
            else if (Id == 1001) kind = L.T("pád systému – modrá obrazovka (BugCheck 1001)", "system crash – blue screen (BugCheck 1001)");
            else if (Id == 6008) kind = L.T("předchozí vypnutí systému bylo neočekávané (EventLog 6008)", "the previous system shutdown was unexpected (EventLog 6008)");
            else kind = Provider + " " + Id;
            string t = Time.ToString(L.DateTimeFormat) + "  " + kind;
            if (Text.Length > 0) t += ": " + Text;
            return t;
        }
    }

    /// <summary>Čte ze systémového protokolu Windows hardwarové chyby (WHEA) a záznamy o pádech a nečekaných restartech.</summary>
    internal static class EventWatch
    {
        const string Whea = "(Provider[@Name='Microsoft-Windows-WHEA-Logger'])";
        const string Crashes = "(Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41) or " +
                               "(Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001) or " +
                               "(Provider[@Name='EventLog'] and EventID=6008)";

        const string FirmwareLimit = "(Provider[@Name='Microsoft-Windows-Kernel-Processor-Power'] and EventID=37)";

        /// <summary>Události od zadaného času. Při chybě čtení vrací null.</summary>
        public static List<EventNote> Query(DateTime since, bool withCrashes, bool withText)
        {
            return Run("(" + Whea + (withCrashes ? " or " + Crashes : "") + ")", since, withText);
        }

        /// <summary>
        /// Záznamy od zadaného času, že firmware počítače omezuje rychlost procesoru – typicky kvůli přehřívání
        /// nebo slabému napájení. Při chybě čtení vrací null.
        /// </summary>
        public static List<EventNote> QueryFirmwareLimit(DateTime since)
        {
            return Run(FirmwareLimit, since, true);
        }

        static List<EventNote> Run(string filter, DateTime since, bool withText)
        {
            List<EventNote> list = new List<EventNote>();
            try
            {
                string q = "*[System[" + filter + " and TimeCreated[@SystemTime>='" +
                           since.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + "Z']]]";
                EventLogQuery query = new EventLogQuery("System", PathType.LogName, q);
                using (EventLogReader reader = new EventLogReader(query))
                {
                    EventRecord r;
                    while ((r = reader.ReadEvent()) != null)
                    {
                        using (r)
                        {
                            EventNote n = new EventNote();
                            n.RecordId = r.RecordId ?? 0;
                            n.Time = (r.TimeCreated ?? DateTime.Now);
                            n.Provider = r.ProviderName ?? "";
                            n.Id = r.Id;
                            n.Level = r.Level ?? 0;
                            if (withText)
                            {
                                string d = Description(r);
                                if (!string.IsNullOrEmpty(d))
                                {
                                    d = d.Replace("\r", " ").Replace("\n", " ").Trim();
                                    while (d.Contains("  ")) d = d.Replace("  ", " ");
                                    n.Text = d.Length > 300 ? d.Substring(0, 300) + "…" : d;
                                }
                            }
                            list.Add(n);
                            if (list.Count >= 500) break;
                        }
                    }
                }
            }
            catch (Exception) { return null; }
            return list;
        }

        /// <summary>
        /// Popis události slovy. Windows ho umí sestavit jen v jazyce, který mají nainstalovaný, a program si
        /// jazyk vlákna nastavuje podle své volby (čeština nebo angličtina). Když v něm popis nevznikne, zkusí se
        /// ještě jazyk, ve kterém byly Windows nainstalovány – ten texty má vždy.
        /// </summary>
        static string Description(EventRecord r)
        {
            string d = null;
            try { d = r.FormatDescription(); }
            catch (Exception) { }       // popis události nejde vždy sestavit
            if (!string.IsNullOrEmpty(d)) return d;
            Thread thread = Thread.CurrentThread;
            System.Globalization.CultureInfo before = thread.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo installed = System.Globalization.CultureInfo.InstalledUICulture;
                if (installed.Equals(before)) return d;
                thread.CurrentCulture = installed;
                d = r.FormatDescription();
            }
            catch (Exception) { }
            finally
            {
                try { thread.CurrentCulture = before; }
                catch (Exception) { }
            }
            return d;
        }
    }
}
