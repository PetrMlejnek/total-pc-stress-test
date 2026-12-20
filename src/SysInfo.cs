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

        static volatile string modulesCs, modulesEn;

        /// <summary>Popis paměťových modulů. Načítá se na pozadí, do té doby null.</summary>
        public static string Modules { get { return L.Czech ? modulesCs : modulesEn; } }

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
                    int b;
                    if (int.TryParse(build, out b) && b >= 22000) product = product.Replace("Windows 10", "Windows 11");   // Windows 11 se v registru hlásí jako 10
                    OsName = product + (display.Length > 0 ? " " + display : "") + (build.Length > 0 ? " (build " + build + ")" : "");
                }
            }
            catch (Exception) { OsName = Environment.OSVersion.VersionString; }

            Thread t = new Thread(ReadModules);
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
                                    for (int g = 0; g < groups; g++)
                                    {
                                        ulong mask = (ulong)Marshal.ReadInt64(buf, off + 32 + 16 * g);
                                        ushort group = (ushort)Marshal.ReadInt16(buf, off + 40 + 16 * g);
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

        static string MemoryType(int smbios)
        {
            switch (smbios)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 34: return "DDR5";
                case 30: return "LPDDR4";
                case 35: return "LPDDR5";
                default: return "";
            }
        }

        /// <summary>Paměťové moduly z WMI. Trvá to chvíli, proto běží na pozadí.</summary>
        static void ReadModules()
        {
            try
            {
                List<string> cs = new List<string>(), en = new List<string>();
                List<int> counts = new List<int>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT * FROM Win32_PhysicalMemory"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementBaseObject o in col)
                    {
                        long cap = Convert.ToInt64(o["Capacity"] ?? 0);
                        int type = 0, speed = 0, conf = 0;
                        try { type = Convert.ToInt32(o["SMBIOSMemoryType"] ?? 0); } catch (Exception) { }
                        try { speed = Convert.ToInt32(o["Speed"] ?? 0); } catch (Exception) { }
                        try { conf = Convert.ToInt32(o["ConfiguredClockSpeed"] ?? 0); } catch (Exception) { }
                        string part = Convert.ToString(o["PartNumber"] ?? "").Trim();
                        string head = (cap / (double)Fmt.GB).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " GB";
                        string t = MemoryType(type);
                        if (t.Length > 0) head += " " + t;
                        int run = conf > 0 ? conf : speed;
                        string c = head, e = head;
                        if (run > 0) { c += ", nastaveno " + run + " MHz"; e += ", set to " + run + " MHz"; }
                        if (conf > 0 && speed > 0 && speed != conf) { c += " (modul uvádí " + speed + " MHz)"; e += " (module reports " + speed + " MHz)"; }
                        if (part.Length > 0) { c += ", " + part; e += ", " + part; }
                        int i = cs.IndexOf(c);
                        if (i < 0) { cs.Add(c); en.Add(e); counts.Add(1); } else counts[i]++;
                    }
                }
                for (int i = 0; i < cs.Count; i++) { cs[i] = counts[i] + "× " + cs[i]; en[i] = counts[i] + "× " + en[i]; }
                modulesCs = string.Join("; ", cs.ToArray());
                modulesEn = string.Join("; ", en.ToArray());
            }
            catch (Exception) { modulesCs = ""; modulesEn = ""; }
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
