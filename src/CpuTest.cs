using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;

namespace TotalPcStressTest
{
    /// <summary>Druh zátěže procesoru.</summary>
    internal enum CpuLoad
    {
        Mixed = 0,      // střídá obojí
        Heat = 1,       // malá data v mezipaměti, největší příkon
        Big = 2         // velké bloky dat – mezipaměti, řadič paměti, RAM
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
    }

    /// <summary>
    /// Test procesoru: na každém vybraném logickém procesoru běží jedno vlákno, které je k němu
    /// připoutané, takže chybný výsledek jde připsat konkrétnímu jádru. Vlákno pořád dokola počítá
    /// úlohy se známým výsledkem a každý výsledek kontroluje.
    /// </summary>
    internal sealed unsafe class CpuTest
    {
        const int MixedPeriodMs = 30000, MixedHeatMs = 20000;      // 20 s zahřívání, 10 s velká data

        public readonly LogicalCpu[] Cpus;
        public readonly CpuLoad Load;
        public readonly long BigBytes;
        public readonly long[] Blocks;      // ověřené výpočty každého vlákna
        public readonly int[] Errors;       // chyby každého vlákna
        public readonly ConcurrentQueue<CpuError> NewErrors = new ConcurrentQueue<CpuError>();
        public int InjectAfterMs = -1;      // vývojový přepínač: po této době vložit chybu do jednoho výsledku
        public volatile bool PinFailed;     // vlákno se nepodařilo připoutat k procesoru
        public volatile bool BigFailed;     // nepodařilo se získat paměť pro velká data
        public volatile string Failure;     // vlákno testu skončilo výjimkou

        volatile bool stop;
        readonly Thread[] threads;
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
        }

        public void Start()
        {
            clock.Start();
            running = Cpus.Length;
            for (int i = 0; i < Cpus.Length; i++)
            {
                int index = i;
                Thread t = new Thread(delegate() { Worker(index); });
                t.IsBackground = true;
                t.Name = "Test procesoru " + Cpus[i].Index;
                t.Priority = ThreadPriority.BelowNormal;      // okno programu i zbytek systému zůstanou použitelné
                threads[i] = t;
                t.Start();
            }
        }

        public void Stop() { stop = true; }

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

        void Report(int worker, string kernel, ulong expected, ulong actual, long index, long count, bool injected)
        {
            int n = Interlocked.Increment(ref Errors[worker]);
            if (n > 50) return;         // do protokolu jen prvních 50 chyb každého vlákna, počítají se všechny
            CpuError e = new CpuError();
            e.Cpu = Cpus[worker]; e.Kernel = kernel; e.Expected = expected; e.Actual = actual;
            e.Index = index; e.Count = count; e.Injected = injected;
            NewErrors.Enqueue(e);
        }

        void Worker(int w)
        {
            LogicalCpu cpu = Cpus[w];
            KernelMem mem = null;
            IntPtr big = IntPtr.Zero;
            Thread.BeginThreadAffinity();
            try
            {
                Native.GROUP_AFFINITY ga = new Native.GROUP_AFFINITY();
                ga.Mask = (UIntPtr)(1UL << cpu.Number);
                ga.Group = cpu.Group;
                if (!Native.SetThreadGroupAffinity(Native.GetCurrentThread(), ref ga, IntPtr.Zero)) PinFailed = true;

                mem = new KernelMem();
                long words = BigBytes / 8;
                if (Load != CpuLoad.Heat && words > 0)
                {
                    big = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(ulong)BigBytes, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                    if (big == IntPtr.Zero) BigFailed = true;
                }

                bool injected = InjectAfterMs < 0 || w != 0;
                ulong seed = ((ulong)(uint)cpu.Index << 40) + 1;
                long k = 0;
                while (!stop)
                {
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
                        int sel = (int)(k & 15);
                        ulong expected, actual;
                        string kernel;
                        if (Kernels.AvxAvailable ? sel == 7 : (sel & 1) == 0)
                        {
                            actual = Kernels.IntBlock(mem.Table); expected = Kernels.ExpectedInt;
                            kernel = L.T("celá čísla", "integer");
                        }
                        else if (Kernels.AvxAvailable ? sel == 15 : (sel & 1) == 1)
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
