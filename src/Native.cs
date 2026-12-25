using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace TotalPcStressTest
{
    /// <summary>Volání Windows API: paměť, vlákna a procesory, čítače výkonu.</summary>
    internal static class Native
    {
        public const uint MEM_COMMIT = 0x1000;
        public const uint MEM_RESERVE = 0x2000;
        public const uint MEM_RELEASE = 0x8000;
        public const uint PAGE_NOACCESS = 0x01;
        public const uint PAGE_READWRITE = 0x04;
        public const uint PAGE_EXECUTE_READ = 0x20;

        public const uint ES_CONTINUOUS = 0x80000000;
        public const uint ES_SYSTEM_REQUIRED = 0x00000001;

        public const uint QUOTA_LIMITS_HARDWS_MIN_DISABLE = 0x2;
        public const uint QUOTA_LIMITS_HARDWS_MAX_DISABLE = 0x8;

        public const uint PDH_FMT_DOUBLE = 0x00000200;
        public const uint PDH_FMT_NOCAP100 = 0x00008000;
        public const uint PDH_MORE_DATA = 0x800007D2;

        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct GROUP_AFFINITY
        {
            public UIntPtr Mask;
            public ushort Group, Reserved0, Reserved1, Reserved2;
        }

        [StructLayout(LayoutKind.Explicit, Size = 16)]
        public struct PDH_FMT_COUNTERVALUE
        {
            [FieldOffset(0)] public uint CStatus;
            [FieldOffset(8)] public double DoubleValue;
        }

        // ---- paměť

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualAlloc(IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool VirtualFree(IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool VirtualProtect(IntPtr lpAddress, UIntPtr dwSize, uint flNewProtect, out uint lpflOldProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool VirtualLock(IntPtr lpAddress, UIntPtr dwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetProcessWorkingSetSizeEx(IntPtr hProcess, UIntPtr dwMinimumWorkingSetSize, UIntPtr dwMaximumWorkingSetSize, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetProcessWorkingSetSizeEx(IntPtr hProcess, out UIntPtr lpMinimumWorkingSetSize, out UIntPtr lpMaximumWorkingSetSize, out uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalMemoryInKilobytes);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FlushInstructionCache(IntPtr hProcess, IntPtr lpBaseAddress, UIntPtr dwSize);

        /// <summary>Zkopíruje blok paměti. Náhrada za Buffer.MemoryCopy, které .NET Framework 3.5 (varianta pro Windows 7) nemá.</summary>
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory"), System.Security.SuppressUnmanagedCodeSecurity]
        public static extern unsafe void CopyMemory(void* destination, void* source, UIntPtr length);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool FlushFileBuffers(Microsoft.Win32.SafeHandles.SafeFileHandle hFile);

        /// <summary>
        /// Zapíše obsah souboru až na disk, aby řádek protokolu přežil i zamrznutí počítače.
        /// Náhrada za FileStream.Flush(true), které .NET Framework 3.5 nemá.
        /// </summary>
        public static void FlushToDisk(System.IO.FileStream file)
        {
            file.Flush();
            FlushFileBuffers(file.SafeFileHandle);
        }

        /// <summary>Vynuluje stopky a znovu je spustí. Náhrada za Stopwatch.Restart, které .NET Framework 3.5 nemá.</summary>
        public static void Restart(System.Diagnostics.Stopwatch sw)
        {
            sw.Reset();
            sw.Start();
        }

        // ---- procesory a vlákna

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll")]
        public static extern ushort GetActiveProcessorGroupCount();

        [DllImport("kernel32.dll")]
        public static extern uint GetActiveProcessorCount(ushort groupNumber);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetThreadGroupAffinity(IntPtr hThread, ref GROUP_AFFINITY groupAffinity, IntPtr previous);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetLogicalProcessorInformationEx(int relationshipType, IntPtr buffer, ref uint returnedLength);

        /// <summary>Které rozšířené stavy procesoru (AVX…) má systém zapnuté. Bit 2 = AVX.</summary>
        [DllImport("kernel32.dll")]
        public static extern ulong GetEnabledXStateFeatures();

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool QueryUnbiasedInterruptTime(out ulong unbiasedTime);

        /// <summary>
        /// Čas od startu Windows v milisekundách, do kterého se nepočítá doba, kdy počítač spal nebo byl
        /// hibernovaný. Když ho Windows neposkytují, vrací −1.
        /// </summary>
        public static long AwakeMilliseconds()
        {
            try
            {
                ulong t;
                return QueryUnbiasedInterruptTime(out t) ? (long)(t / 10000) : -1;
            }
            catch (EntryPointNotFoundException) { return -1; }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetProcessAffinityMask(IntPtr hProcess, out UIntPtr processAffinityMask, out UIntPtr systemAffinityMask);

        public const int PROCESSOR_ARCHITECTURE_INTEL = 0;      // x86
        public const int PROCESSOR_ARCHITECTURE_AMD64 = 9;      // x64

        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_INFO
        {
            public ushort wProcessorArchitecture, wReserved;
            public uint dwPageSize;
            public IntPtr lpMinimumApplicationAddress, lpMaximumApplicationAddress;
            public UIntPtr dwActiveProcessorMask;
            public uint dwNumberOfProcessors, dwProcessorType, dwAllocationGranularity;
            public ushort wProcessorLevel, wProcessorRevision;
        }

        [DllImport("kernel32.dll")]
        static extern void GetSystemInfo(out SYSTEM_INFO info);

        /// <summary>Pro jaký procesor tento proces běží (jak to vidí sám proces): 0 = x86, 9 = x64, jiné = něco jiného.</summary>
        public static int ProcessArchitecture()
        {
            SYSTEM_INFO si;
            GetSystemInfo(out si);
            return si.wProcessorArchitecture;
        }

        [DllImport("kernel32.dll")]
        public static extern uint SetThreadExecutionState(uint esFlags);

        [DllImport("ntdll.dll")]
        public static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);

        [DllImport("ntdll.dll")]
        public static extern int NtQuerySystemInformationEx(int infoClass, ref ushort group, int inputLength, IntPtr buffer, int length, out int returnLength);

        // ---- čítače výkonu (PDH). Anglické názvy fungují v každé jazykové verzi Windows.

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        public static extern uint PdhOpenQuery(string dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        public static extern uint PdhAddEnglishCounter(IntPtr query, string counterPath, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        public static extern uint PdhCollectQueryData(IntPtr query);

        /// <summary>
        /// Informace Windows o napájení. Úroveň ProcessorInformation vrací pro každý logický procesor záznam
        /// PROCESSOR_POWER_INFORMATION: šest čísel po 4 bajtech (Number, MaxMhz, CurrentMhz, MhzLimit,
        /// MaxIdleState, CurrentIdleState). Vrací 0, když se zdařilo.
        /// </summary>
        [DllImport("powrprof.dll")]
        public static extern uint CallNtPowerInformation(int informationLevel, IntPtr inputBuffer, uint inputLength, IntPtr outputBuffer, uint outputLength);

        public const int ProcessorInformation = 11;

        [DllImport("pdh.dll")]
        public static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out PDH_FMT_COUNTERVALUE value);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        public static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr itemBuffer);

        [DllImport("pdh.dll")]
        public static extern uint PdhCloseQuery(IntPtr query);

        // ---- ikona okna

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadImage(IntPtr hInstance, IntPtr name, uint type, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public static string ErrorText(int code)
        {
            return new Win32Exception(code).Message + " " + string.Format(L.T("(kód {0})", "(code {0})"), code);
        }

        public static MEMORYSTATUSEX MemoryStatus()
        {
            MEMORYSTATUSEX m = new MEMORYSTATUSEX();
            m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            GlobalMemoryStatusEx(ref m);
            return m;
        }
    }

    /// <summary>
    /// Fronta, do které smí zapisovat i z ní číst více vláken najednou. Náhrada za ConcurrentQueue,
    /// kterou .NET Framework 3.5 (varianta pro Windows 7) nemá.
    /// </summary>
    internal sealed class SafeQueue<T>
    {
        readonly System.Collections.Generic.Queue<T> items = new System.Collections.Generic.Queue<T>();

        public void Enqueue(T item)
        {
            lock (items) items.Enqueue(item);
        }

        public bool TryDequeue(out T item)
        {
            lock (items)
            {
                if (items.Count == 0) { item = default(T); return false; }
                item = items.Dequeue();
                return true;
            }
        }
    }

    /// <summary>
    /// Ikona programu v okně. Bere se z ikony vložené do souboru exe (app.ico), aby v něm nebyla dvakrát.
    /// Windows ji načtou zvlášť v malé velikosti (záhlaví okna) a ve velké (hlavní panel, přepínání oken),
    /// takže se nikde nezmenšuje a zůstává ostrá.
    /// </summary>
    internal static class AppIcon
    {
        static IntPtr small, big;
        static bool loaded;

        /// <summary>
        /// Nastaví oknu ikonu programu. Volá se až po vytvoření okna (po base.CreateHandle), protože Windows Forms
        /// při vytvoření nastavují svou výchozí ikonu. Když program ikonu vloženou nemá, nestane se nic.
        /// </summary>
        public static void Apply(IntPtr window)
        {
            if (!loaded)
            {
                loaded = true;
                IntPtr module = Native.GetModuleHandle(null);
                IntPtr id = new IntPtr(32512);      // pod tímto číslem ukládá překladač C# ikonu z přepínače /win32icon
                const uint ImageIcon = 1;
                small = Native.LoadImage(module, id, ImageIcon, Native.GetSystemMetrics(49), Native.GetSystemMetrics(50), 0);    // SM_CXSMICON, SM_CYSMICON
                big = Native.LoadImage(module, id, ImageIcon, Native.GetSystemMetrics(11), Native.GetSystemMetrics(12), 0);      // SM_CXICON, SM_CYICON
            }
            if (small == IntPtr.Zero || big == IntPtr.Zero || window == IntPtr.Zero) return;
            const int WmSetIcon = 0x0080;
            Native.SendMessage(window, WmSetIcon, IntPtr.Zero, small);      // ICON_SMALL
            Native.SendMessage(window, WmSetIcon, new IntPtr(1), big);      // ICON_BIG
        }
    }

    /// <summary>Formátování velikostí a časů.</summary>
    internal static class Fmt
    {
        public const long MB = 1024L * 1024L;
        public const long GB = 1024L * MB;

        /// <summary>Velikost paměti ve dvojkových jednotkách, jak je uvádí Windows (16 GB = 16 × 1024 MB).</summary>
        public static string Mem(double bytes)
        {
            if (bytes >= 1024.0 * GB) return (bytes / (1024.0 * GB)).ToString("0.00") + " TB";
            if (bytes >= 10.0 * GB) return (bytes / GB).ToString("0.0") + " GB";
            if (bytes >= GB) return (bytes / GB).ToString("0.00") + " GB";
            if (bytes >= MB) return (bytes / MB).ToString("0") + " MB";
            return (bytes / 1024.0).ToString("0") + " kB";
        }

        public static string Duration(TimeSpan t)
        {
            if (t.Ticks < 0) t = TimeSpan.Zero;
            int h = (int)t.TotalHours;
            return h + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
        }

        public static string Ghz(double mhz)
        {
            return (mhz / 1000.0).ToString("0.00") + " GHz";
        }

        /// <summary>
        /// Počet vláken se správným tvarem slova (1 vlákno, 2 vlákna, 5 vláken). Který tvar patří ke kterému počtu,
        /// určuje L.ByCount podle jazyka; tvar pro několik kusů má jen část jazyků (viz L.Few).
        /// </summary>
        public static string Threads(int n)
        {
            return n + " " + L.ByCount(n, L.T("vlákno", "thread"), L.Few(L.T("vláken", "threads"), "vlákna", "threads (form for 2 to 4, if the language has one)"), L.T("vláken", "threads"));
        }

        public static string Cores(int n)
        {
            return n + " " + L.ByCount(n, L.T("jádro", "core"), L.Few(L.T("jader", "cores"), "jádra", "cores (form for 2 to 4, if the language has one)"), L.T("jader", "cores"));
        }

        public static string Hex(ulong v)
        {
            return "0x" + v.ToString("X16");
        }
    }
}
