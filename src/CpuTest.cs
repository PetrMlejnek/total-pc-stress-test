using System;
using System.Diagnostics;
using System.Threading;

namespace TotalPcStressTest
{
    /// <summary>Druh zátěže procesoru.</summary>
    internal enum CpuLoad
    {
        Mixed = 0,      // střídá obojí
        Heat = 1,       // malá data v mezipaměti, největší příkon
        Big = 2,        // velké bloky dat – mezipaměti, řadič paměti, RAM
        Light = 3       // lehká zátěž: vlákna počítají jedno po druhém a mezi nimi jsou pauzy
    }

    /// <summary>Chybný výsledek výpočtu na jednom vlákně procesoru.</summary>
    internal sealed class CpuError
    {
        public DateTime Time = DateTime.Now;
        public LogicalCpu Cpu;
        public string Kernel;
        public ulong Expected, Actual;
        public long Index = -1;         // u velkých dat: pořadí chybného čísla v bloku
        public long Count = 1;          // u velkých dat: počet neshod v bloku
        public bool Injected;           // uměle vložená chyba (vývojový přepínač)
        public string Line;             // řádek protokolu, pokud už byl zapsán na disk
    }

    /// <summary>Volá se z vlákna testu hned, jak chybu najde.</summary>
    internal delegate void CpuErrorHandler(CpuError e);

    /// <summary>
    /// Test procesoru: na každém vybraném logickém procesoru běží jedno vlákno, které je k němu
    /// připoutané, takže chybný výsledek jde připsat konkrétnímu jádru. Vlákno pořád dokola počítá
    /// úlohy se známým výsledkem a každý výsledek kontroluje.
    /// </summary>
    internal sealed unsafe class CpuTest
    {
        const int MixedPeriodMs = 30000, MixedHeatMs = 20000;      // 20 s zahřívání, 10 s velká data

        // Lehká zátěž: v každém kole dostane každé vlákno popořadě jeden úsek práce a po něm je pauza, kdy
        // nepočítá nic. Kola se liší délkou práce i pauzy (v milisekundách), takže se střídá delší běh jednoho
        // jádra na nejvyšší frekvenci s rychlým přeskakováním mezi jádry. Počítač s příliš nízkým napětím
        // procesoru bývá nestabilní právě při takových přechodech, kdežto plnou zátěží projde.
        static readonly int[] LightWork = { 2000, 150, 500, 150, 3000, 150, 500, 150 };
        static readonly int[] LightGap = { 500, 150, 250, 100, 750, 300, 250, 150 };

        /// <summary>Zátěž používá velké bloky dat (pro každé vlákno se na ně zamlouvá paměť).</summary>
        public static bool UsesBigData(CpuLoad load) { return load == CpuLoad.Mixed || load == CpuLoad.Big; }

        public readonly LogicalCpu[] Cpus;
        public readonly CpuLoad Load;
        public readonly long BigBytes;
        public readonly long[] Blocks;      // ověřené výpočty každého vlákna
        public readonly int[] Errors;       // chyby každého vlákna
        public readonly SafeQueue<CpuError> NewErrors = new SafeQueue<CpuError>();

        /// <summary>
        /// Zápis chyby do protokolu na disku přímo z vlákna testu. Nestabilní počítač může po chybě zamrznout
        /// dřív, než si ji okno programu z fronty vyzvedne, a nález by se ztratil.
        /// </summary>
        public CpuErrorHandler OnError;
        public int InjectAfterMs = -1;      // vývojový přepínač: po této době vložit chybu do jednoho výsledku
        public volatile bool PinFailed;     // vlákno se nepodařilo připoutat k procesoru
        public volatile bool BigFailed;     // nepodařilo se získat paměť pro velká data
        public volatile string Failure;     // vlákno testu skončilo výjimkou

        long bigErrors;
        volatile bool stop;
        readonly ManualResetEvent stopEvent = new ManualResetEvent(false);     // probudí vlákna, která při lehké zátěži čekají na svůj úsek
        readonly Thread[] threads;
        readonly IntPtr[] bigMem;           // velká data jednotlivých vláken
        readonly Stopwatch clock = new Stopwatch();
        int running;

        public CpuTest(LogicalCpu[] cpus, CpuLoad load, long bigBytes)
        {
            Cpus = cpus;
            Load = load;
            BigBytes = bigBytes / 16 * 16;
            Blocks = new long[cpus.Length];
            Errors = new int[cpus.Length];
            threads = new Thread[cpus.Length];
            bigMem = new IntPtr[cpus.Length];
        }

        public void Start()
        {
            // Paměť pro velká data se zamlouvá už tady, popořadě a dřív, než si svou paměť začne brát test RAM:
            // v 32bitovém procesu je adres málo a takhle jde předem spočítat, kolik jich na test RAM zbude.
            // Skutečnou paměť dostane blok až ve chvíli, kdy do něj jeho vlákno poprvé zapíše.
            if (UsesBigData(Load) && BigBytes >= 16)
            {
                for (int i = 0; i < Cpus.Length; i++)
                {
                    bigMem[i] = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(ulong)BigBytes, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                    if (bigMem[i] == IntPtr.Zero) BigFailed = true;
                }
            }

            clock.Start();
            running = Cpus.Length;
            for (int i = 0; i < Cpus.Length; i++)
            {
                int index = i;
                Thread t = new Thread(delegate() { Worker(index); });
                L.Apply(t);
                t.IsBackground = true;
                t.Name = "Test procesoru " + Cpus[i].Index;
                t.Priority = ThreadPriority.BelowNormal;      // okno programu i zbytek systému zůstanou použitelné
                threads[i] = t;
                try { t.Start(); }
                catch (Exception ex)
                {
                    // Vlákno se nepodařilo spustit (typicky nedostatek paměti). Test s méně vlákny, než hlásí, by tvrdil víc, než udělal.
                    Failure = Cpus[i].Name + ": " + ex.Message;
                    if (bigMem[i] != IntPtr.Zero) { Native.VirtualFree(bigMem[i], UIntPtr.Zero, Native.MEM_RELEASE); bigMem[i] = IntPtr.Zero; }
                    Interlocked.Decrement(ref running);
                }
            }
        }

        public void Stop() { stop = true; stopEvent.Set(); }

        /// <summary>
        /// Lehká zátěž: kolik milisekund má vlákno testu ještě čekat na svůj úsek práce; 0 = má právě počítat.
        /// Rozvrh se počítá jen z času testu, takže se vlákna nemusí mezi sebou domlouvat.
        /// </summary>
        int LightWait(int worker, long time)
        {
            int n = Cpus.Length;
            long cycle = 0;
            for (int j = 0; j < LightWork.Length; j++) cycle += (long)n * (LightWork[j] + LightGap[j]);
            long pos = time % cycle, start = 0;
            for (int pass = 0; pass < 2; pass++)        // druhý průchod: úsek vlákna až v příštím opakování rozvrhu
            {
                for (int j = 0; j < LightWork.Length; j++)
                {
                    int slot = LightWork[j] + LightGap[j];
                    long mine = start + (long)worker * slot;
                    if (pos < mine) return (int)Math.Min(mine - pos, 60000);
                    if (pos < mine + LightWork[j]) return 0;
                    start += (long)n * slot;
                }
            }
            return 1;
        }

        /// <summary>Lehká zátěž: které vlákno testu má právě počítat; −1 = pauza nebo jiný druh zátěže.</summary>
        public int LightActive
        {
            get
            {
                if (Load != CpuLoad.Light) return -1;
                long time = clock.ElapsedMilliseconds;
                for (int w = 0; w < Cpus.Length; w++)
                    if (LightWait(w, time) == 0) return w;
                return -1;
            }
        }

        public bool Done { get { return Thread.VolatileRead(ref running) == 0; } }

        /// <summary>Právě běží část s velkými daty (při střídavé zátěži).</summary>
        public bool BigPhase
        {
            get { return Load == CpuLoad.Big || (Load == CpuLoad.Mixed && clock.ElapsedMilliseconds % MixedPeriodMs >= MixedHeatMs); }
        }

        public long TotalBlocks
        {
            get { long s = 0; for (int i = 0; i < Blocks.Length; i++) s += Blocks[i]; return s; }
        }

        public long TotalErrors
        {
            get { long s = 0; for (int i = 0; i < Errors.Length; i++) s += Errors[i]; return s; }
        }

        /// <summary>Kolik z chyb našla část s velkými daty: tam může být příčinou i paměť RAM nebo její řadič, ne jen jádro procesoru.</summary>
        public long BigErrors { get { return Interlocked.Read(ref bigErrors); } }

        void Report(int worker, string kernel, ulong expected, ulong actual, long index, long count, bool injected)
        {
            int n = Interlocked.Increment(ref Errors[worker]);
            if (index >= 0) Interlocked.Increment(ref bigErrors);
            if (n > 50) return;         // do protokolu jen prvních 50 chyb každého vlákna, počítají se všechny
            CpuError e = new CpuError();
            e.Cpu = Cpus[worker]; e.Kernel = kernel; e.Expected = expected; e.Actual = actual;
            e.Index = index; e.Count = count; e.Injected = injected;
            CpuErrorHandler h = OnError;
            if (h != null)
            {
                try { h(e); }
                catch (Exception) { }
            }
            NewErrors.Enqueue(e);
        }

        void Worker(int w)
        {
            LogicalCpu cpu = Cpus[w];
            KernelMem mem = null;
            IntPtr big = bigMem[w];
            Thread.BeginThreadAffinity();
            try
            {
                Native.GROUP_AFFINITY ga = new Native.GROUP_AFFINITY();
                ga.Mask = (UIntPtr)(1UL << cpu.Number);
                ga.Group = cpu.Group;
                if (!Native.SetThreadGroupAffinity(Native.GetCurrentThread(), ref ga, IntPtr.Zero)) PinFailed = true;

                mem = new KernelMem();
                long words = BigBytes / 8;

                bool injected = InjectAfterMs < 0 || w != 0;
                ulong seed = ((ulong)(uint)cpu.Index << 40) + 1;
                long k = 0;
                while (!stop)
                {
                    if (Load == CpuLoad.Light)
                    {
                        // Mimo svůj úsek vlákno spí, aby jeho jádro opravdu zahálelo.
                        int wait = LightWait(w, clock.ElapsedMilliseconds);
                        if (wait > 0) { stopEvent.WaitOne(wait, false); continue; }
                    }
                    bool inject = !injected && clock.ElapsedMilliseconds >= InjectAfterMs;
                    if (BigPhase && big != IntPtr.Zero)
                    {
                        long badIndex;
                        ulong expected, actual;
                        ulong* buf = (ulong*)big;
                        long bad = Kernels.BigBlock(buf, words, seed, out badIndex, out expected, out actual);
                        seed += (ulong)words;
                        if (bad != 0) Report(w, L.T("velká data v paměti", "large data in memory"), expected, actual, badIndex, bad, false);
                    }
                    else
                    {
                        int pick;       // 0 = celá čísla, 1 = plovoucí čárka, 2 = AVX
                        if (!Kernels.AvxAvailable) pick = (int)(k & 1);
                        else if (Load == CpuLoad.Light) pick = (int)(k % 3);     // lehká zátěž střídá všechny tři stejně: bez AVX běží jádro na vyšší frekvenci
                        else
                        {
                            int sel = (int)(k & 15);
                            pick = sel == 7 ? 0 : sel == 15 ? 1 : 2;
                        }
                        ulong expected, actual;
                        string kernel;
                        if (pick == 0)
                        {
                            actual = Kernels.IntBlock(mem.Table); expected = Kernels.ExpectedInt;
                            kernel = L.T("celá čísla", "integer");
                        }
                        else if (pick == 1)
                        {
                            actual = Kernels.FpBlock(); expected = Kernels.ExpectedFp;
                            kernel = L.T("plovoucí čárka", "floating point");
                        }
                        else
                        {
                            actual = Kernels.AvxBlock(mem); expected = Kernels.ExpectedAvx;
                            kernel = "AVX";
                        }
                        if (inject) { actual ^= 1UL << 21; injected = true; }
                        if (actual != expected) Report(w, kernel, expected, actual, -1, 1, inject);
                        k++;
                    }
                    Blocks[w]++;
                }
            }
            catch (Exception ex) { Failure = cpu.Name + ": " + ex.Message; }
            finally
            {
                if (big != IntPtr.Zero) Native.VirtualFree(big, UIntPtr.Zero, Native.MEM_RELEASE);
                if (mem != null) mem.Dispose();
                Thread.EndThreadAffinity();
                Interlocked.Decrement(ref running);
            }
        }
    }
}
