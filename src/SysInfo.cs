using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace TotalPcStressTest
{
    /// <summary>Jeden logický procesor (vlákno procesoru), jak jej vidí Windows.</summary>
    internal sealed class LogicalCpu
    {
        public int Index;          // pořadí ve Windows, stejné jako ve Správci úloh
        public ushort Group;       // skupina procesorů (počítače s více než 64 vlákny)
        public int Number;         // číslo ve skupině
        public int Core;           // fyzické jádro
        public int Smt;            // kolikáté vlákno téhož jádra (0 = první)
        public int Efficiency;     // třída výkonu u hybridních procesorů (vyšší = výkonnější jádro)

        public string Name { get { return "CPU " + Index; } }
    }

    /// <summary>Údaje o počítači: procesor, jádra, mezipaměti, paměť RAM.</summary>
    internal static class SysInfo
    {
        public static string CpuName = "";
        public static int NominalMhz;
        public static LogicalCpu[] Cpus = new LogicalCpu[0];
        public static int CoreCount = 1;
        public static long L1Data, L2, L3;
        public static long InstalledBytes, VisibleBytes;
        public static string OsName = "";

        /// <summary>Stejné paměťové moduly dohromady: typ a velikost, rychlost, označení a počet kusů.</summary>
        sealed class ModuleGroup
        {
            public long Cap;
            public string Type, Part;
            public int Conf, Speed, Count;
        }

        /// <summary>
        /// Velikost modulu: celé GB bez desetinných míst, menší moduly v MB (512 MB). Skládá se až při čtení,
        /// aby desetinný oddělovač odpovídal zvolenému jazyku jako u ostatních čísel v okně.
        /// </summary>
        static string ModuleSize(long bytes)
        {
            if (bytes < Fmt.GB) return (bytes / (double)Fmt.MB).ToString("0") + " MB";
            return (bytes / (double)Fmt.GB).ToString("0.##") + " GB";
        }

        // Zástupné texty, které výrobci desek nechávají v poli pro označení modulu (bez mezer, teček a pomlček).
        static readonly string[] EmptyParts = {
            "notspecified", "unknown", "none", "n/a", "undefined", "defaultstring", "tobefilledbyoem", "notavailable",
            "notprovided", "[empty]", "empty", "nodimm", "notinstalled", "oem", "null"
        };

        /// <summary>
        /// Označení modulu z BIOSu, nebo prázdný text, když v něm výrobce desky nechal jen zástupný text
        /// (PartNum0, Not Specified, samé nuly…) – ten o modulu nic neříká.
        /// </summary>
        internal static string CleanPart(string raw)
        {
            string p = (raw ?? "").Trim();
            string k = p.ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "").Replace(".", "");
            if (k.StartsWith("0x", StringComparison.Ordinal)) k = k.Substring(2);
            if (k.Length == 0) return "";
            // PartNum0, PartNumber1, Part Number, Array1_PartNumber0, Module Part Number
            int at = k.IndexOf("partnum", StringComparison.Ordinal);
            if (at >= 0)
            {
                string rest = k.Substring(at + 7);
                if (rest.StartsWith("ber", StringComparison.Ordinal)) rest = rest.Substring(3);
                bool digits = true;
                foreach (char c in rest) if (c < '0' || c > '9') digits = false;
                if (digits) return "";
            }
            if (Array.IndexOf(EmptyParts, k) >= 0) return "";
            // samé nuly, samá F, samé otazníky a podobně
            bool same = true;
            foreach (char c in k) if (c != k[0]) same = false;
            if (same && (k[0] == '0' || k[0] == 'f' || k[0] == 'x' || !char.IsLetterOrDigit(k[0]))) return "";
            return p;
        }

        static volatile ModuleGroup[] moduleGroups;     // null = ještě nenačteno

        /// <summary>Popis paměťových modulů. Načítá se na pozadí, do té doby null.</summary>
        public static string Modules
        {
            get
            {
                // Text se skládá až při čtení, aby byl vždy v právě zvoleném jazyce.
                ModuleGroup[] groups = moduleGroups;
                if (groups == null) return null;
                List<string> parts = new List<string>();
                foreach (ModuleGroup m in groups)
                {
                    string s = ModuleSize(m.Cap);
                    if (m.Type.Length > 0) s += " " + m.Type;
                    if (m.Conf > 0)
                    {
                        s += string.Format(L.T(", nastaveno {0} MHz", ", set to {0} MHz"), m.Conf);
                        if (m.Speed > 0 && m.Speed != m.Conf) s += string.Format(L.T(" (modul uvádí {0} MHz)", " (module reports {0} MHz)"), m.Speed);
                    }
                    else if (m.Speed > 0) s += ", " + m.Speed + " MHz";     // nastavenou rychlost starší Windows neznají
                    if (m.Part.Length > 0) s += ", " + m.Part;
                    parts.Add(m.Count + "× " + s);
                }
                return string.Join("; ", parts.ToArray());
            }
        }

        public static void Init()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (k != null)
                    {
                        CpuName = Convert.ToString(k.GetValue("ProcessorNameString", "")).Trim();
                        NominalMhz = Convert.ToInt32(k.GetValue("~MHz", 0));
                    }
                }
            }
            catch (Exception) { }
            while (CpuName.Contains("  ")) CpuName = CpuName.Replace("  ", " ");
            if (CpuName.Length == 0) CpuName = L.T("neznámý procesor", "unknown processor");

            ReadTopology();
            ReadCaches();

            Native.MEMORYSTATUSEX m = Native.MemoryStatus();
            VisibleBytes = (long)m.ullTotalPhys;
            ulong kb;
            InstalledBytes = Native.GetPhysicallyInstalledSystemMemory(out kb) && kb > 0 ? (long)kb * 1024 : VisibleBytes;
            if (InstalledBytes < VisibleBytes) InstalledBytes = VisibleBytes;

            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    string product = Convert.ToString(k.GetValue("ProductName", "Windows"));
                    string build = Convert.ToString(k.GetValue("CurrentBuildNumber", ""));
                    string display = Convert.ToString(k.GetValue("DisplayVersion", ""));
                    string pack = Convert.ToString(k.GetValue("CSDVersion", ""));       // „Service Pack 1“ u Windows 7, novější Windows ji nemají
                    int b;
                    if (int.TryParse(build, out b) && b >= 22000) product = product.Replace("Windows 10", "Windows 11");   // Windows 11 se v registru hlásí jako 10
                    OsName = product + (display.Length > 0 ? " " + display : "") + (pack.Length > 0 ? " " + pack : "") + (build.Length > 0 ? " (build " + build + ")" : "");
                }
            }
            catch (Exception) { OsName = Environment.OSVersion.VersionString; }
            // Proměnnou PROCESSOR_ARCHITEW6432 mají jen 32bitové programy spuštěné v 64bitových Windows.
            bool os64 = IntPtr.Size == 8 || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432"));
            OsName += os64 ? ", 64-bit" : ", 32-bit";

            Thread t = new Thread(ReadModules);
            L.Apply(t);
            t.IsBackground = true;
            t.Name = "Paměťové moduly";
            t.Start();
        }

        static void ReadTopology()
        {
            List<LogicalCpu> list = new List<LogicalCpu>();
            int cores = 0;
            try
            {
                uint len = 0;
                Native.GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref len);       // 0 = RelationProcessorCore
                if (len > 0)
                {
                    IntPtr buf = Marshal.AllocHGlobal((int)len);
                    try
                    {
                        if (Native.GetLogicalProcessorInformationEx(0, buf, ref len))
                        {
                            int off = 0;
                            while (off + 8 <= len)
                            {
                                int rel = Marshal.ReadInt32(buf, off), size = Marshal.ReadInt32(buf, off + 4);
                                if (size <= 0) break;
                                if (rel == 0)
                                {
                                    int eff = Marshal.ReadByte(buf, off + 9);
                                    int groups = Marshal.ReadInt16(buf, off + 30);
                                    int smt = 0;
                                    // GROUP_AFFINITY: maska velikosti ukazatele, číslo skupiny, tři rezervovaná slova.
                                    // V 64bitovém procesu má 16 bajtů, v 32bitovém 12.
                                    int step = IntPtr.Size == 8 ? 16 : 12;
                                    for (int g = 0; g < groups; g++)
                                    {
                                        int at = off + 32 + step * g;
                                        ulong mask = IntPtr.Size == 8 ? (ulong)Marshal.ReadInt64(buf, at) : (uint)Marshal.ReadInt32(buf, at);
                                        ushort group = (ushort)Marshal.ReadInt16(buf, at + IntPtr.Size);
                                        for (int bit = 0; bit < 64; bit++)
                                        {
                                            if ((mask >> bit & 1) == 0) continue;
                                            LogicalCpu c = new LogicalCpu();
                                            c.Group = group; c.Number = bit; c.Core = cores; c.Smt = smt++; c.Efficiency = eff;
                                            list.Add(c);
                                        }
                                    }
                                    cores++;
                                }
                                off += size;
                            }
                        }
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            catch (Exception) { list.Clear(); }

            if (list.Count == 0)
            {
                // Nouzová cesta: jen výčet vláken bez znalosti jader.
                cores = 0;
                int groupCount = Math.Max(1, (int)Native.GetActiveProcessorGroupCount());
                for (ushort g = 0; g < groupCount; g++)
                {
                    int n = (int)Native.GetActiveProcessorCount(g);
                    for (int i = 0; i < n; i++)
                    {
                        LogicalCpu c = new LogicalCpu();
                        c.Group = g; c.Number = i; c.Core = cores++;
                        list.Add(c);
                    }
                }
            }
            list.Sort(delegate(LogicalCpu a, LogicalCpu b) { return a.Group != b.Group ? a.Group.CompareTo(b.Group) : a.Number.CompareTo(b.Number); });
            for (int i = 0; i < list.Count; i++) list[i].Index = i;
            Cpus = list.ToArray();
            CoreCount = Math.Max(1, cores);
        }

        static void ReadCaches()
        {
            try
            {
                uint len = 0;
                Native.GetLogicalProcessorInformationEx(2, IntPtr.Zero, ref len);       // 2 = RelationCache
                if (len == 0) return;
                IntPtr buf = Marshal.AllocHGlobal((int)len);
                try
                {
                    if (!Native.GetLogicalProcessorInformationEx(2, buf, ref len)) return;
                    int off = 0;
                    while (off + 20 <= len)
                    {
                        int rel = Marshal.ReadInt32(buf, off), size = Marshal.ReadInt32(buf, off + 4);
                        if (size <= 0) break;
                        if (rel == 2)
                        {
                            int level = Marshal.ReadByte(buf, off + 8);
                            long bytes = (uint)Marshal.ReadInt32(buf, off + 12);
                            int type = Marshal.ReadInt32(buf, off + 16);        // 0 společná, 1 instrukce, 2 data
                            if (level == 1 && type != 1) L1Data = Math.Max(L1Data, bytes);
                            else if (level == 2) L2 = Math.Max(L2, bytes);
                            else if (level == 3) L3 += bytes;
                        }
                        off += size;
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch (Exception) { }
        }

        /// <summary>Druh paměti podle kódu ze SMBIOS (vlastnost SMBIOSMemoryType, Windows 10 a novější).</summary>
        static string MemoryType(int smbios)
        {
            switch (smbios)
            {
                case 18: return "DDR";
                case 19: case 20: return "DDR2";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 34: return "DDR5";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 35: return "LPDDR5";
                default: return "";
            }
        }

        /// <summary>Druh paměti podle starší vlastnosti MemoryType s jiným číslováním (Windows 7 a 8, kde SMBIOSMemoryType není).</summary>
        static string OldMemoryType(int code)
        {
            switch (code)
            {
                case 20: return "DDR";
                case 21: case 22: return "DDR2";
                case 24: return "DDR3";
                default: return "";
            }
        }

        /// <summary>Jak program právě běží: 32, nebo 64 bitů a verze běhového prostředí .NET. Pomáhá při hledání potíží.</summary>
        public static string Runtime
        {
            get { return (IntPtr.Size == 8 ? L.T("64bitový proces", "64-bit process") : L.T("32bitový proces", "32-bit process")) + ", .NET CLR " + Environment.Version; }
        }

        /// <summary>
        /// Kolik paměti lze v tomto procesu ještě přidělit po kusech dané velikosti. Adresy si jen zamluví
        /// a hned je vrátí, žádnou paměť při tom nezabere. Smysl to má jen v 32bitovém procesu, který má
        /// pro sebe, své knihovny i testovanou paměť dohromady jen 2 GB adres – 64bitový proces omezený není.
        /// </summary>
        public static long ReservableBytes(long chunk, int firstBlocks, long firstBlockBytes)
        {
            if (IntPtr.Size == 8) return long.MaxValue;
            List<IntPtr> held = new List<IntPtr>(256), first = new List<IntPtr>(64);
            int count = 0;
            try
            {
                // Nejdřív bloky, které si program vezme ještě před testovanou pamětí (velká data testu procesoru).
                for (int i = 0; i < firstBlocks && firstBlockBytes > 0; i++)
                {
                    IntPtr p = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(ulong)firstBlockBytes, Native.MEM_RESERVE, Native.PAGE_NOACCESS);
                    if (p == IntPtr.Zero) break;
                    first.Add(p);
                }
                while (held.Count < 128)
                {
                    IntPtr p = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(ulong)chunk, Native.MEM_RESERVE, Native.PAGE_NOACCESS);
                    if (p == IntPtr.Zero) break;
                    held.Add(p);
                }
                count = held.Count;
            }
            finally
            {
                foreach (IntPtr p in held) Native.VirtualFree(p, UIntPtr.Zero, Native.MEM_RELEASE);
                foreach (IntPtr p in first) Native.VirtualFree(p, UIntPtr.Zero, Native.MEM_RELEASE);
            }
            return count * chunk;
        }

        /// <summary>Vývojová pomůcka (--selftest): adresní prostor procesu.</summary>
        public static string AddressSpaceReport()
        {
            Native.MEMORYSTATUSEX m = Native.MemoryStatus();
            string s = "total " + (m.ullTotalVirtual / (ulong)Fmt.MB) + " MB, free " + (m.ullAvailVirtual / (ulong)Fmt.MB) + " MB";
            if (IntPtr.Size == 4) s += ", reservable in 64 MB pieces " + (ReservableBytes(64 * Fmt.MB, 0, 0) / Fmt.MB) + " MB";
            return s;
        }

        /// <summary>Přidá modul do seznamu; stejné moduly sloučí do jedné položky s počtem kusů.</summary>
        static void AddModule(List<ModuleGroup> groups, long cap, string type, string rawPart, int conf, int speed)
        {
            string part = CleanPart(rawPart);
            foreach (ModuleGroup g in groups)
                if (g.Cap == cap && g.Type == type && g.Part == part && g.Conf == conf && g.Speed == speed) { g.Count++; return; }
            ModuleGroup m = new ModuleGroup();
            m.Cap = cap; m.Type = type; m.Part = part; m.Conf = conf; m.Speed = speed; m.Count = 1;
            groups.Add(m);
        }

        /// <summary>Paměťové moduly z WMI. Trvá to chvíli, proto běží na pozadí.</summary>
        static void ReadModules()
        {
            try
            {
                List<ModuleGroup> groups = new List<ModuleGroup>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT * FROM Win32_PhysicalMemory"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementBaseObject o in col)
                    {
                        long cap = Convert.ToInt64(o["Capacity"] ?? 0);
                        // Vlastnosti SMBIOSMemoryType a ConfiguredClockSpeed mají až Windows 10; starší Windows
                        // při dotazu na ně vyhodí výjimku a zůstane nula.
                        int type = 0, oldType = 0, speed = 0, conf = 0;
                        try { type = Convert.ToInt32(o["SMBIOSMemoryType"] ?? 0); } catch (Exception) { }
                        try { oldType = Convert.ToInt32(o["MemoryType"] ?? 0); } catch (Exception) { }
                        try { speed = Convert.ToInt32(o["Speed"] ?? 0); } catch (Exception) { }
                        try { conf = Convert.ToInt32(o["ConfiguredClockSpeed"] ?? 0); } catch (Exception) { }
                        string t = MemoryType(type);
                        if (t.Length == 0) t = OldMemoryType(oldType);
                        AddModule(groups, cap, t, Convert.ToString(o["PartNumber"] ?? ""), conf, speed);
                    }
                }
                moduleGroups = groups.ToArray();
            }
            catch (Exception) { moduleGroups = new ModuleGroup[0]; }
        }

        /// <summary>
        /// Pořadí, v jakém se vlákna zatěžují, když se nemají vytížit všechna: nejdřív po jednom vlákně
        /// z každého jádra (výkonná jádra napřed), teprve potom druhá vlákna týchž jader.
        /// </summary>
        public static LogicalCpu[] LoadOrder()
        {
            List<LogicalCpu> list = new List<LogicalCpu>(Cpus);
            list.Sort(delegate(LogicalCpu a, LogicalCpu b)
            {
                if (a.Smt != b.Smt) return a.Smt.CompareTo(b.Smt);
                if (a.Efficiency != b.Efficiency) return b.Efficiency.CompareTo(a.Efficiency);
                return a.Index.CompareTo(b.Index);
            });
            return list.ToArray();
        }

        public static string CpuSummary
        {
            get
            {
                string s = CpuName + "  ·  " + Fmt.Cores(CoreCount) + " / " + Fmt.Threads(Cpus.Length);
                if (L3 > 0) s += "  ·  L3 " + Fmt.Mem(L3);
                return s;
            }
        }

        public static string RamSummary
        {
            get
            {
                string s = Fmt.Mem(InstalledBytes) + " RAM";
                string m = Modules;
                if (!string.IsNullOrEmpty(m)) s += " (" + m + ")";
                return s;
            }
        }
    }
}
