using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace TotalPcStressTest
{
    /// <summary>Chyba paměti: v buňce bylo něco jiného, než tam program zapsal.</summary>
    internal sealed class RamError
    {
        public DateTime Time = DateTime.Now;
        public int Thread;
        public long Pass;
        public string Pattern;
        public ulong Address;       // virtuální adresa v tomto programu
        public ulong Expected, Actual;
        public ulong Reread;        // co buňka vrátila při druhém čtení hned poté
        public bool Injected;       // uměle vložená chyba (vývojový přepínač)
        public string Line;         // řádek protokolu, pokud už byl zapsán na disk
    }

    /// <summary>Volá se z vlákna testu hned, jak chybu najde.</summary>
    internal delegate void RamErrorHandler(RamError e);

    /// <summary>
    /// Test paměti RAM. Zabere zadané množství paměti, zamkne ji, aby ji Windows neodložil na disk,
    /// a několik vláken do ní pořád dokola zapisuje vzory a čte je zpět. Každé vlákno má svou část paměti.
    /// </summary>
    internal sealed unsafe class RamTest
    {
        const long ChunkBytes = 64 * Fmt.MB;
        const int BlockWords = 2048;            // 16 kB: vzor se připraví v mezipaměti L1 a porovná s pamětí
        const int BlockBytes = BlockWords * 8;
        public const int SweepsPerPass = 27;
        const int MaxDetailedErrors = 200;

        enum Pat { Const, Alt, Walk, Addr, Rand }
        enum Op { Fill, Verify, VerifyInvert }

        sealed class Worker
        {
            public int Index;
            public long WantBytes, Bytes;
            public readonly List<IntPtr> Chunks = new List<IntPtr>();
            public readonly List<long> ChunkSize = new List<long>();
            public readonly List<long> ChunkFirstWord = new List<long>();
            public IntPtr ScratchMem;
            public ulong* Scratch;
            public long Swept;              // bajty zapsané nebo ověřené celkem
            public long SweepBytes;         // bajty hotové v právě běžícím kroku
            public long Passes;
            public int Sweep;
            public volatile string Pattern = "";
            public volatile bool Ready;     // paměť je přidělená
        }

        public readonly long RequestedBytes;
        public readonly int ThreadCount;
        public readonly SafeQueue<RamError> NewErrors = new SafeQueue<RamError>();
        public int InjectAfterMs = -1;      // vývojový přepínač: po této době změnit jeden bit v jedné buňce

        /// <summary>Zápis chyby do protokolu na disku přímo z vlákna testu, viz CpuTest.OnError.</summary>
        public RamErrorHandler OnError;

        long allocatedBytes, lockedBytes, errorCount;
        long badBits;
        int readyCount, running;
        volatile bool stop;
        public volatile int AllocError;     // kód chyby Windows, když paměť nešla přidělit
        public volatile int LockError;      // kód chyby Windows, když paměť nešla zamknout
        public volatile int QuotaError;     // kód chyby Windows při zvětšování pracovní sady
        public volatile string Failure;     // vlákno testu skončilo výjimkou
        volatile bool lockEnabled = true;
        bool injected;
        ulong injectedAddress;
        readonly Worker[] workers;
        readonly Stopwatch clock = new Stopwatch();
        UIntPtr oldMin, oldMax;
        bool haveOld;

        public RamTest(long bytes, int threads)
        {
            ThreadCount = Math.Max(1, threads);
            long per = bytes / ThreadCount / Fmt.MB * Fmt.MB;
            if (per < Fmt.MB) per = Fmt.MB;
            RequestedBytes = per * ThreadCount;
            workers = new Worker[ThreadCount];
            for (int i = 0; i < ThreadCount; i++)
            {
                workers[i] = new Worker();
                workers[i].Index = i;
                workers[i].WantBytes = per;
            }
        }

        public long AllocatedBytes { get { return Interlocked.Read(ref allocatedBytes); } }
        public long LockedBytes { get { return Interlocked.Read(ref lockedBytes); } }
        public long ErrorCount { get { return Interlocked.Read(ref errorCount); } }

        /// <summary>Které bity se v chybách lišily (logický součet přes všechny chyby).</summary>
        public ulong BadBits { get { return (ulong)Interlocked.Read(ref badBits); } }

        /// <summary>Paměť se ještě přiděluje.</summary>
        public bool Allocating { get { return Thread.VolatileRead(ref readyCount) < ThreadCount; } }

        public bool Done { get { return Thread.VolatileRead(ref running) == 0; } }

        /// <summary>Počet úplných průchodů (všechny vzory přes celou testovanou paměť).</summary>
        public long Passes
        {
            get
            {
                long min = long.MaxValue;
                foreach (Worker w in workers)
                {
                    if (w.Ready && w.Bytes == 0) continue;      // vlákno, na které paměť nezbyla, nic netestuje
                    min = Math.Min(min, Interlocked.Read(ref w.Passes));
                }
                return min == long.MaxValue ? 0 : min;
            }
        }

        /// <summary>Průměrný postup vláken: celé průchody plus rozpracovaná část.</summary>
        public double PassProgress
        {
            get
            {
                double sum = 0;
                int count = 0;
                foreach (Worker w in workers)
                {
                    if (w.Ready && w.Bytes == 0) continue;      // vlákno, na které paměť nezbyla, nic netestuje
                    double part = w.Bytes > 0 ? Math.Min(1.0, Interlocked.Read(ref w.SweepBytes) / (double)w.Bytes) : 0;
                    sum += Interlocked.Read(ref w.Passes) + (w.Sweep + part) / SweepsPerPass;
                    count++;
                }
                return count > 0 ? sum / count : 0;
            }
        }

        public long SweptBytes
        {
            get { long s = 0; foreach (Worker w in workers) s += Interlocked.Read(ref w.Swept); return s; }
        }

        public string CurrentPattern { get { return workers[0].Pattern; } }

        public int CurrentSweep { get { return Math.Min(SweepsPerPass, workers[0].Sweep + 1); } }

        public void Start()
        {
            // Zamknout jde nejvýš tolik paměti, kolik má proces povoleno držet trvale ve fyzické paměti.
            IntPtr proc = Native.GetCurrentProcess();
            uint flags;
            haveOld = Native.GetProcessWorkingSetSizeEx(proc, out oldMin, out oldMax, out flags);
            // Horní mez nesmí být větší, než kolik Windows dovolí (na počítači s málo paměti je to málo),
            // jinak by volání selhalo celé a paměť by zůstala nezamčená. Proto se zkouší postupně menší.
            ulong min = (ulong)RequestedBytes + (ulong)(96 * Fmt.MB);
            uint mode = Native.QUOTA_LIMITS_HARDWS_MIN_DISABLE | Native.QUOTA_LIMITS_HARDWS_MAX_DISABLE;
            long[] extra = { 928 * Fmt.MB, 256 * Fmt.MB, 4 * Fmt.MB };
            int quota = 0;
            foreach (long e in extra)
            {
                quota = SetWorkingSet(proc, min, min + (ulong)e, mode);
                if (quota == 0) break;
            }
            QuotaError = quota;

            clock.Start();
            running = ThreadCount;
            foreach (Worker w in workers)
            {
                Worker worker = w;
                Thread t = new Thread(delegate() { Run(worker); });
                L.Apply(t);
                t.IsBackground = true;
                t.Name = "Test paměti " + w.Index;
                t.Priority = ThreadPriority.BelowNormal;
                try { t.Start(); }
                catch (Exception ex)
                {
                    // Vlákno se nepodařilo spustit (typicky nedostatek paměti): test skončí chybou programu.
                    Failure = ex.Message;
                    w.Ready = true;
                    Interlocked.Increment(ref readyCount);
                    WorkerEnded();
                }
            }
        }

        /// <summary>Vlákno testu skončilo; po posledním se procesu vrátí původní meze pracovní sady.</summary>
        void WorkerEnded()
        {
            if (Interlocked.Decrement(ref running) == 0 && haveOld)
                Native.SetProcessWorkingSetSizeEx(Native.GetCurrentProcess(), oldMin, oldMax, Native.QUOTA_LIMITS_HARDWS_MIN_DISABLE | Native.QUOTA_LIMITS_HARDWS_MAX_DISABLE);
        }

        /// <summary>
        /// Nastaví, kolik paměti smí proces trvale držet. Vrací 0, nebo kód chyby Windows.
        /// V 32bitovém procesu se velikost musí vejít do 32 bitů.
        /// </summary>
        static int SetWorkingSet(IntPtr proc, ulong min, ulong max, uint mode)
        {
            const int InvalidParameter = 87;
            if (IntPtr.Size == 4 && max > 0xFFFF0000UL) return InvalidParameter;
            if (Native.SetProcessWorkingSetSizeEx(proc, (UIntPtr)min, (UIntPtr)max, mode)) return 0;
            int code = Marshal.GetLastWin32Error();
            return code != 0 ? code : InvalidParameter;
        }

        public void Stop() { stop = true; }

        void Run(Worker w)
        {
            try
            {
                Allocate(w);
                w.Ready = true;
                Interlocked.Increment(ref readyCount);
                if (w.Bytes > 0 && !stop)
                {
                    w.ScratchMem = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)BlockBytes, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                    if (w.ScratchMem == IntPtr.Zero) throw new OutOfMemoryException();
                    w.Scratch = (ulong*)w.ScratchMem;
                    for (long pass = 0; !stop; pass++)
                    {
                        w.Sweep = 0;
                        if (!Pass(w, pass)) break;
                        Interlocked.Increment(ref w.Passes);
                    }
                }
            }
            catch (Exception ex) { Failure = ex.Message; if (!w.Ready) { w.Ready = true; Interlocked.Increment(ref readyCount); } }
            finally
            {
                foreach (IntPtr p in w.Chunks) Native.VirtualFree(p, UIntPtr.Zero, Native.MEM_RELEASE);
                if (w.ScratchMem != IntPtr.Zero) Native.VirtualFree(w.ScratchMem, UIntPtr.Zero, Native.MEM_RELEASE);
                WorkerEnded();
            }
        }

        /// <summary>Přidělí vláknu jeho část paměti po kusech, aby šlo přidělování kdykoli zastavit.</summary>
        void Allocate(Worker w)
        {
            long first = 0;
            while (w.Bytes < w.WantBytes && !stop)
            {
                long size = Math.Min(ChunkBytes, w.WantBytes - w.Bytes);
                IntPtr p = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(ulong)size, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                if (p == IntPtr.Zero) { AllocError = Marshal.GetLastWin32Error(); break; }
                if (lockEnabled)
                {
                    if (Native.VirtualLock(p, (UIntPtr)(ulong)size)) Interlocked.Add(ref lockedBytes, size);
                    else { LockError = Marshal.GetLastWin32Error(); lockEnabled = false; }
                }
                w.Chunks.Add(p);
                w.ChunkSize.Add(size);
                w.ChunkFirstWord.Add(first);
                first += size / 8;
                w.Bytes += size;
                Interlocked.Add(ref allocatedBytes, size);
            }
        }

        /// <summary>Jeden průchod: všechny vzory přes celou část paměti tohoto vlákna. Vrací false při zastavení.</summary>
        bool Pass(Worker w, long pass)
        {
            // 1. náhodná data: zapsat, ověřit a obrátit bity, pozpátku ověřit a vrátit, ověřit
            ulong seed = Kernels.Mix((ulong)pass * 1000003 + (ulong)w.Index * 7919 + 1);
            string n = L.T("náhodná data", "random data");
            if (!Sweep(w, pass, n, Pat.Rand, seed, false, Op.Fill, false)) return false;
            if (!Sweep(w, pass, n, Pat.Rand, seed, false, Op.VerifyInvert, false)) return false;
            if (!Sweep(w, pass, n, Pat.Rand, seed, true, Op.VerifyInvert, true)) return false;
            if (!Sweep(w, pass, n, Pat.Rand, seed, false, Op.Verify, false)) return false;

            // 2. pevné vzory: samé nuly a jedničky, střídavé bity – s obrácením vzestupně i sestupně
            ulong[] fixedPatterns = { 0x0000000000000000UL, 0x5555555555555555UL };
            foreach (ulong v in fixedPatterns)
            {
                n = v == 0 ? L.T("samé nuly a samé jedničky", "all zeros and all ones") : L.T("střídavé bity 01 a 10", "alternating bits 01 and 10");
                if (!Sweep(w, pass, n, Pat.Const, v, false, Op.Fill, false)) return false;
                if (!Sweep(w, pass, n, Pat.Const, v, false, Op.VerifyInvert, false)) return false;
                if (!Sweep(w, pass, n, Pat.Const, v, true, Op.VerifyInvert, true)) return false;
            }

            // 3. šachovnice: sousední buňky mají opačný obsah
            ulong[] boards = { 0x5555555555555555UL, 0x0000000000000000UL };
            n = L.T("šachovnice", "checkerboard");
            foreach (ulong v in boards)
            {
                if (!Sweep(w, pass, n, Pat.Alt, v, false, Op.Fill, false)) return false;
                if (!Sweep(w, pass, n, Pat.Alt, v, false, Op.VerifyInvert, false)) return false;
                if (!Sweep(w, pass, n, Pat.Alt, v, true, Op.Verify, false)) return false;
            }

            // 4. kráčející jednička a kráčející nula: jediný odlišný bit, v každém průchodu o kus dál
            for (int inv = 0; inv < 2; inv++)
            {
                n = inv == 0 ? L.T("kráčející jednička", "walking one") : L.T("kráčející nula", "walking zero");
                for (int t = 0; t < 2; t++)
                {
                    ulong shift = (ulong)((pass * 2 + t) & 63);
                    if (!Sweep(w, pass, n, Pat.Walk, shift, inv == 1, Op.Fill, false)) return false;
                    if (!Sweep(w, pass, n, Pat.Walk, shift, inv == 1, Op.Verify, false)) return false;
                }
            }

            // 5. adresa jako data: každá buňka obsahuje svou vlastní adresu (odhalí chyby adresování)
            n = L.T("adresa jako data", "address as data");
            if (!Sweep(w, pass, n, Pat.Addr, 0, false, Op.Fill, false)) return false;
            if (!Sweep(w, pass, n, Pat.Addr, 0, false, Op.VerifyInvert, false)) return false;
            if (!Sweep(w, pass, n, Pat.Addr, 0, true, Op.Verify, false)) return false;
            return true;
        }

        /// <summary>Připraví do pomocného bloku, co má v paměti být.</summary>
        static void Generate(ulong* s, Pat pat, ulong param, bool inverted, long firstWord, ulong* target)
        {
            ulong x = inverted ? ulong.MaxValue : 0;
            switch (pat)
            {
                case Pat.Const:
                    for (int k = 0; k < BlockWords; k++) s[k] = param ^ x;
                    break;
                case Pat.Alt:
                    for (int k = 0; k < BlockWords; k += 2) { s[k] = param ^ x; s[k + 1] = ~param ^ x; }
                    break;
                case Pat.Walk:
                    for (int k = 0; k < BlockWords; k++) s[k] = (1UL << (int)(((ulong)k + param) & 63)) ^ x;
                    break;
                case Pat.Addr:
                    for (int k = 0; k < BlockWords; k++) s[k] = (ulong)(target + k) ^ x;
                    break;
                default:
                    ulong first = param + (ulong)firstWord;
                    for (int k = 0; k < BlockWords; k++) s[k] = Kernels.Mix(first + (ulong)k) ^ x;
                    break;
            }
        }

        /// <summary>Jeden krok: projde celou část paměti vlákna a zapíše vzor, ověří jej, nebo ověří a přepíše opačným.</summary>
        bool Sweep(Worker w, long pass, string name, Pat pat, ulong param, bool inverted, Op op, bool down)
        {
            w.Pattern = name;
            Interlocked.Exchange(ref w.SweepBytes, 0);
            ulong* s = w.Scratch;
            bool perBlock = pat == Pat.Addr || pat == Pat.Rand;
            if (!perBlock) Generate(s, pat, param, inverted, 0, null);
            if (op != Op.Fill) Inject(w);

            int chunks = w.Chunks.Count;
            for (int ci = 0; ci < chunks; ci++)
            {
                int c = down ? chunks - 1 - ci : ci;
                ulong* start = (ulong*)w.Chunks[c];
                long blocks = w.ChunkSize[c] / BlockBytes;
                long firstWord = w.ChunkFirstWord[c];
                for (long bi = 0; bi < blocks; bi++)
                {
                    if (stop) return false;
                    long b = down ? blocks - 1 - bi : bi;
                    ulong* p = start + b * BlockWords;
                    if (perBlock) Generate(s, pat, param, inverted, firstWord + b * BlockWords, p);
                    if (op == Op.Fill) Native.CopyMemory(p, s, (UIntPtr)BlockBytes);
                    else if (op == Op.Verify) VerifyBlock(w, pass, name, p, s);
                    else if (down) VerifyInvertDown(w, pass, name, p, s);
                    else VerifyInvertUp(w, pass, name, p, s);
                    Interlocked.Add(ref w.Swept, BlockBytes);
                    Interlocked.Add(ref w.SweepBytes, BlockBytes);
                }
            }
            w.Sweep++;
            return true;
        }

        void VerifyBlock(Worker w, long pass, string name, ulong* p, ulong* s)
        {
            for (int k = 0; k < BlockWords; k += 4)
            {
                ulong a0 = p[k], a1 = p[k + 1], a2 = p[k + 2], a3 = p[k + 3];
                if (((a0 ^ s[k]) | (a1 ^ s[k + 1]) | (a2 ^ s[k + 2]) | (a3 ^ s[k + 3])) == 0) continue;
                if (a0 != s[k]) Report(w, pass, name, p + k, s[k], a0);
                if (a1 != s[k + 1]) Report(w, pass, name, p + k + 1, s[k + 1], a1);
                if (a2 != s[k + 2]) Report(w, pass, name, p + k + 2, s[k + 2], a2);
                if (a3 != s[k + 3]) Report(w, pass, name, p + k + 3, s[k + 3], a3);
            }
        }

        void VerifyInvertUp(Worker w, long pass, string name, ulong* p, ulong* s)
        {
            for (int k = 0; k < BlockWords; k++)
            {
                ulong a = p[k], e = s[k];
                if (a != e) Report(w, pass, name, p + k, e, a);
                p[k] = ~e;
            }
        }

        void VerifyInvertDown(Worker w, long pass, string name, ulong* p, ulong* s)
        {
            for (int k = BlockWords - 1; k >= 0; k--)
            {
                ulong a = p[k], e = s[k];
                if (a != e) Report(w, pass, name, p + k, e, a);
                p[k] = ~e;
            }
        }

        void Report(Worker w, long pass, string name, ulong* address, ulong expected, ulong actual)
        {
            long n = Interlocked.Increment(ref errorCount);
            long bits = (long)(expected ^ actual), old;
            do { old = Interlocked.Read(ref badBits); } while (Interlocked.CompareExchange(ref badBits, old | bits, old) != old);
            if (n > MaxDetailedErrors) return;
            RamError e = new RamError();
            e.Thread = w.Index; e.Pass = pass + 1; e.Pattern = name;
            e.Address = (ulong)address; e.Expected = expected; e.Actual = actual;
            e.Reread = *address;
            e.Injected = injected && (ulong)address == injectedAddress;
            RamErrorHandler h = OnError;
            if (h != null)
            {
                try { h(e); }
                catch (Exception) { }
            }
            NewErrors.Enqueue(e);
        }

        /// <summary>Vývojový přepínač: mezi zápisem a ověřením změní jeden bit v jedné buňce.</summary>
        void Inject(Worker w)
        {
            if (InjectAfterMs < 0 || injected || w.Index != 0 || w.Chunks.Count == 0 || clock.ElapsedMilliseconds < InjectAfterMs) return;
            ulong* p = (ulong*)w.Chunks[0] + w.ChunkSize[0] / 8 / 3;
            injectedAddress = (ulong)p;
            injected = true;
            *p ^= 1UL << 17;
        }
    }
}
