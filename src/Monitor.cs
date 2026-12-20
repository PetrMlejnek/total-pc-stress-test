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
            return L.T("nabíječka připojena", "charger connected") + (p >= 0 ? L.T(" (baterie ", " (battery ") + p + " %)" : "");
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

        volatile bool stop;
        volatile Sample latest;
        Thread thread;
        long[] prevIdle, prevTotal;
        IntPtr query, perfCounter, tempCounter;
        bool tempInTenths;

        public Sample Latest { get { return latest; } }

        public void Start()
        {
            thread = new Thread(Loop);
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
                if (Native.PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out perfCounter) != 0) perfCounter = IntPtr.Zero;
                if (Native.PdhAddEnglishCounter(query, @"\Thermal Zone Information(*)\High Precision Temperature", IntPtr.Zero, out tempCounter) == 0) tempInTenths = true;
                else if (Native.PdhAddEnglishCounter(query, @"\Thermal Zone Information(*)\Temperature", IntPtr.Zero, out tempCounter) != 0) tempCounter = IntPtr.Zero;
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
                    if (Native.PdhGetFormattedCounterValue(perfCounter, Native.PDH_FMT_DOUBLE | Native.PDH_FMT_NOCAP100, out type, out v) == 0 && v.CStatus == 0 && v.DoubleValue > 0)
                        s.Mhz = SysInfo.NominalMhz * v.DoubleValue / 100.0;
                }
                if (tempCounter != IntPtr.Zero) ReadTemperature(s);
            }
            catch (Exception) { }
        }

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
                    if (Marshal.ReadInt32(buf, off + 8) != 0) continue;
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

        public string Describe()
        {
            string kind;
            if (IsWhea) kind = L.T("hardwarová chyba (WHEA-Logger, událost ", "hardware error (WHEA-Logger, event ") + Id + ")";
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

        /// <summary>Události od zadaného času. Při chybě čtení vrací null.</summary>
        public static List<EventNote> Query(DateTime since, bool withCrashes, bool withText)
        {
            List<EventNote> list = new List<EventNote>();
            try
            {
                string q = "*[System[(" + Whea + (withCrashes ? " or " + Crashes : "") + ") and TimeCreated[@SystemTime>='" +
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
                                try
                                {
                                    string d = r.FormatDescription();
                                    if (!string.IsNullOrEmpty(d))
                                    {
                                        d = d.Replace("\r", " ").Replace("\n", " ").Trim();
                                        while (d.Contains("  ")) d = d.Replace("  ", " ");
                                        n.Text = d.Length > 300 ? d.Substring(0, 300) + "…" : d;
                                    }
                                }
                                catch (Exception) { }       // popis události nejde vždy sestavit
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
    }
}
