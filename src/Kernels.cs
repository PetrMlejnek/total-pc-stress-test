using System;
using System.Runtime.InteropServices;

namespace TotalPcStressTest
{
    /// <summary>Pracovní paměť jednoho vlákna testu procesoru (vejde se do mezipaměti L1).</summary>
    internal sealed unsafe class KernelMem : IDisposable
    {
        const int Size = 20480;
        IntPtr block;

        public ulong* Table;        // tabulka celočíselného jádra, 16 kB
        public double* AvxState;    // 16 registrů × 4 čísla
        public double* AvxConst;    // přičítané konstanty
        public byte* AvxSave;       // úschova registrů xmm6–xmm15

        public KernelMem()
        {
            block = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)Size, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
            if (block == IntPtr.Zero) throw new OutOfMemoryException();
            byte* p = (byte*)block;
            Table = (ulong*)p;
            AvxState = (double*)(p + 16384);
            AvxConst = (double*)(p + 16384 + 512);
            AvxSave = p + 16384 + 1024;
        }

        public void Dispose()
        {
            if (block != IntPtr.Zero) Native.VirtualFree(block, UIntPtr.Zero, Native.MEM_RELEASE);
            block = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Výpočetní jádra pro test procesoru. Každé jádro počítá pevně danou úlohu a vrací otisk výsledku.
    /// Správné otisky jsou zapsané přímo zde, takže se výsledek neporovnává s hodnotou spočítanou
    /// na zkoušeném (a možná vadném) počítači. Jádra používají jen operace, které podle normy
    /// IEEE 754 vycházejí na každém procesoru stejně (+ − × ÷ odmocnina, celá čísla).
    /// </summary>
    internal static unsafe class Kernels
    {
        public const int IntTableWords = 2048;
        const int IntRounds = 40000, IntRepeats = 24;
        const int FpRounds = 500000;
        public const int AvxLanes = 64;
        const int AvxIterations = 8192, AvxCalls = 320;

        public const ulong ExpectedInt = 0x3DB94A2BE8C1C342UL;
        public const ulong ExpectedFp = 0x111326D84CE64CE2UL;
        public const ulong ExpectedAvx = 0x0ADCE32071D8F693UL;

        static readonly double[] avxX0 = new double[AvxLanes];
        static readonly double[] avxC = new double[AvxLanes];

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void AvxFn(double* state, double* consts, long iterations, byte* save);
        static AvxFn avxFn;
        static IntPtr avxCode;

        /// <summary>Zátěž AVX je k dispozici (procesor i Windows ji umí a zkouška při startu vyšla).</summary>
        public static bool AvxAvailable;

        static int avxProblem;              // 0 = bez potíží, jinak důvod, proč zátěž AVX není k dispozici
        static string avxDetail = "";
        static string selfTestDetail;

        /// <summary>Proč zátěž AVX k dispozici není (jinak null). Text je vždy v právě zvoleném jazyce.</summary>
        public static string AvxProblem
        {
            get
            {
                switch (avxProblem)
                {
                    case 0: return null;
                    case 1: return L.T("vypnuto přepínačem --noavx", "turned off by the --noavx switch");
                    case 2: return L.T("procesor nebo Windows instrukce AVX nepodporují", "the processor or Windows does not support AVX instructions");
                    case 3: return L.T("nepodařilo se získat paměť pro kód", "could not get memory for the code");
                    case 4: return L.T("systém nedovolil spustit vlastní strojový kód", "the system did not allow running custom machine code");
                    case 5: return L.T("program neběží na procesoru x86 nebo x64", "the program is not running on an x86 or x64 processor");
                    default: return avxDetail;
                }
            }
        }

        /// <summary>Chyba kontrolního výpočtu při spuštění programu (jinak null).</summary>
        public static string SelfTestError
        {
            get
            {
                if (selfTestDetail == null) return null;
                return L.T("Kontrolní výpočet při spuštění programu nevyšel správně", "The check calculation at program start gave a wrong result") + " (" + selfTestDetail + ")";
            }
        }

        static Kernels()
        {
            for (int i = 0; i < AvxLanes; i++)
            {
                avxX0[i] = Unit(Mix(1000 + (ulong)i)) * 2.0 - 1.0;          // počátek v (−1, 1)
                avxC[i] = -1.85 - 0.14 * Unit(Mix(AvxSeed(i)));              // chaotická oblast zobrazení x² + c (ověřuje AvxWeakLanes)
            }
        }

        /// <summary>
        /// Z čeho se počítá konstanta řady. Mezi chaotickými hodnotami c leží úzká okna, ve kterých se řada
        /// ustálí na opakujícím se cyklu; chyba ve výpočtu by v ní sama vymizela a test by ji nenašel.
        /// Řady 48 a 49 do takového okna původně padly, proto mají jinou hodnotu. Že jsou všechny řady
        /// chaotické, ověřuje AvxWeakLanes (vývojová kontrola v --selftest); výběr je pevný, nepočítá se za běhu.
        /// </summary>
        static ulong AvxSeed(int lane)
        {
            if (lane == 48) return 5240;
            if (lane == 49) return 5177;
            return 5064 + (ulong)lane;
        }

        /// <summary>Míchací funkce SplitMix64: z čísla udělá jiné, zdánlivě náhodné.</summary>
        public static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        static double Unit(ulong v)
        {
            return (v >> 11) * (1.0 / 9007199254740992.0);
        }

        // ------------------------------------------------------------------ celočíselné jádro

        /// <summary>Násobení, dělení, posuny, nepředvídatelné skoky a čtení i zápis do tabulky v L1.</summary>
        public static ulong IntBlock(ulong* tab)
        {
            ulong d = 0;
            for (int r = 0; r < IntRepeats; r++) d = Mix(d ^ IntRun(tab, (ulong)r * 7919));
            return d;
        }

        static ulong IntRun(ulong* tab, ulong seed)
        {
            ulong x = Mix(seed), y = Mix(seed + 1);
            for (int i = 0; i < IntTableWords; i++) tab[i] = Mix(seed + 2 + (ulong)i);
            for (int i = 0; i < IntRounds; i++)
            {
                x = x * 0x9E3779B97F4A7C15UL + ((y << 47) | (y >> 17));
                y ^= x >> 29;
                y += tab[(int)(x >> 53)];
                tab[(int)(y & 2047)] ^= x;
                if ((x & 0x100) != 0) y = ((y << 13) | (y >> 51)) * 5 + x;
                else y -= x ^ 0xD6E8FEB86659FD93UL;
                if ((i & 7) == 0) x ^= y / ((x & 0xFFFF) | 1);
            }
            ulong d = x ^ (y * 0xFF51AFD7ED558CCDUL);
            for (int i = 0; i < IntTableWords; i++) d = (d ^ tab[i]) * 0x100000001B3UL + (d >> 41);
            return d;
        }

        // ------------------------------------------------------------------ jádro v plovoucí čárce (skalární)

        /// <summary>
        /// Sčítání, násobení, dělení a odmocniny v dvojité přesnosti. Do otisku jde každý mezivýsledek
        /// každého kola, ne jen konečné hodnoty: b a c se totiž samy vracejí ke správné hodnotě
        /// (jen a je chaotické), takže drobná chyba dělení nebo odmocniny by do konce výpočtu vymizela.
        /// </summary>
        public static ulong FpBlock()
        {
            const ulong P = 0x100000001B3UL;
            double a = 0.3, b = 0.7, c = 1.1, s = 0;
            ulong d = 0;
            for (int i = 1; i <= FpRounds; i++)
            {
                a = a * a - 1.9;
                b = Math.Sqrt(b * b + a * a + 0.25) / (1.0 + c * c);
                c = (c + a / (2.0 + b)) * 0.5 + 0.3;
                double t = b * c / i;
                s += t;
                d = (d ^ Bits(a)) * P;
                d = (d ^ Bits(b)) * P;
                d = (d ^ Bits(c)) * P;
                d = (d ^ Bits(t)) * P;
                d = (d ^ Bits(s)) * P + (d >> 37);
            }
            return d;
        }

        static ulong Bits(double v)
        {
            return (ulong)BitConverter.DoubleToInt64Bits(v);
        }

        // ------------------------------------------------------------------ jádro AVX (256bitové instrukce)

        static void AvxReset(double* state, double* consts)
        {
            for (int i = 0; i < AvxLanes; i++) { state[i] = avxX0[i]; consts[i] = avxC[i]; }
        }

        static ulong AvxFold(ulong d, double* state)
        {
            ulong* s = (ulong*)state;
            for (int i = 0; i < AvxLanes; i++) d = (d ^ s[i]) * 0x100000001B3UL + (d >> 37);
            return d;
        }

        /// <summary>Stejný výpočet jako AvxBlock, jen obyčejnými instrukcemi – slouží ke kontrole strojového kódu.</summary>
        public static ulong AvxBlockReference(KernelMem m)
        {
            AvxReset(m.AvxState, m.AvxConst);
            double* x = m.AvxState, c = m.AvxConst;
            ulong d = 0;
            for (int call = 0; call < AvxCalls; call++)
            {
                for (int lane = 0; lane < AvxLanes; lane++)
                {
                    double v = x[lane], k = c[lane];
                    for (int i = 0; i < AvxIterations; i++) v = v * v + k;
                    x[lane] = v;
                }
                d = AvxFold(d, x);
            }
            return d;
        }

        /// <summary>
        /// 64 nezávislých řad x = x² + c v šestnácti 256bitových registrech: plně vytíží obě násobičky
        /// i sčítačky procesoru, což je zátěž s největším příkonem. Každá chyba se rychle rozroste
        /// (zobrazení je chaotické), takže se projeví v otisku.
        /// </summary>
        public static ulong AvxBlock(KernelMem m)
        {
            AvxReset(m.AvxState, m.AvxConst);
            ulong d = 0;
            for (int call = 0; call < AvxCalls; call++)
            {
                avxFn(m.AvxState, m.AvxConst, AvxIterations, m.AvxSave);
                d = AvxFold(d, m.AvxState);
            }
            return d;
        }

        /// <summary>
        /// Vývojová kontrola: kolik řad jádra AVX by nechalo vymizet chybu jednoho bitu (má být 0).
        /// V řadě, která už dlouho běží, se na náhodném místě jednoho volání změní bit 20 mezivýsledku
        /// a sleduje se, jestli je rozdíl na konci volání ještě vidět. V chaotické řadě je vidět vždy;
        /// v řadě, která se ustálila na cyklu, vymizí. (Nejnižší bity se občas ztratí zaokrouhlením
        /// i v chaotické řadě, proto se zkouší bit uprostřed čísla.)
        /// </summary>
        public static int AvxWeakLanes()
        {
            const int Trials = 40;
            int weak = 0;
            for (int lane = 0; lane < AvxLanes; lane++)
            {
                double x = avxX0[lane], k = avxC[lane];
                for (int i = 0; i < 40 * AvxIterations; i++) x = x * x + k;
                ulong r = 12345;
                int seen = 0;
                for (int t = 0; t < Trials; t++)
                {
                    r = Mix(r + (ulong)t);
                    int at = (int)(r % AvxIterations);
                    double a = x, b = x;
                    for (int i = 0; i < AvxIterations; i++)
                    {
                        a = a * a + k; b = b * b + k;
                        if (i == at) b = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(b) ^ (1L << 20));
                    }
                    if (a != b) seen++;
                    x = a;
                }
                if (seen < Trials) weak++;
            }
            return weak;
        }

        /// <summary>Malý překladač instrukcí AVX do strojového kódu (vestavěný překladač C# je neumí).</summary>
        sealed class Asm
        {
            readonly byte[] buf = new byte[2048];
            public int Length;

            public void B(int v) { buf[Length++] = (byte)v; }

            public void I32(int v) { B(v); B(v >> 8); B(v >> 16); B(v >> 24); }

            /// <summary>Tříbajtová předpona VEX. pp: 0 = žádná, 1 = 66; l: 0 = 128 bitů, 1 = 256 bitů.</summary>
            void Vex(int pp, int l, int reg, int vvvv, int rmOrBase)
            {
                B(0xC4);
                B((((reg >> 3) & 1) ^ 1) << 7 | 0x40 | (((rmOrBase >> 3) & 1) ^ 1) << 5 | 0x01);
                B(((~vvvv) & 0xF) << 3 | l << 2 | pp);
            }

            /// <summary>Instrukce registr, registr, registr.</summary>
            public void RR(int op, int pp, int l, int reg, int vvvv, int rm)
            {
                Vex(pp, l, reg, vvvv, rm);
                B(op);
                B(0xC0 | (reg & 7) << 3 | (rm & 7));
            }

            /// <summary>Instrukce s paměťovým operandem [base + disp32].</summary>
            public void RM(int op, int pp, int l, int reg, int vvvv, int baseReg, int disp)
            {
                Vex(pp, l, reg, vvvv, baseReg);
                B(op);
                B(0x80 | (reg & 7) << 3 | (baseReg & 7));
                if ((baseReg & 7) == 4) B(0x24);
                I32(disp);
            }

            public byte[] ToArray()
            {
                byte[] r = new byte[Length];
                Array.Copy(buf, r, Length);
                return r;
            }
        }

        /// <summary>void fn(double* state /*rcx*/, double* consts /*rdx*/, long iterations /*r8*/, byte* save /*r9*/)</summary>
        static byte[] BuildAvxCode()
        {
            const int RCX = 1, RDX = 2, R9 = 9;
            Asm a = new Asm();
            for (int j = 0; j < 10; j++) a.RM(0x11, 0, 0, 6 + j, 0, R9, 16 * j);     // vmovups [r9+16j], xmm6+j   (registry, které musí volaný zachovat)
            for (int i = 0; i < 16; i++) a.RM(0x10, 1, 1, i, 0, RCX, 32 * i);        // vmovupd ymm_i, [rcx+32i]
            int loop = a.Length;
            for (int i = 0; i < 16; i++) a.RR(0x59, 1, 1, i, i, i);                  // vmulpd ymm_i, ymm_i, ymm_i
            for (int i = 0; i < 16; i++) a.RM(0x58, 1, 1, i, i, RDX, 32 * i);        // vaddpd ymm_i, ymm_i, [rdx+32i]
            a.B(0x49); a.B(0xFF); a.B(0xC8);                                         // dec r8
            a.B(0x0F); a.B(0x85); a.I32(loop - (a.Length + 4));                      // jnz loop
            for (int i = 0; i < 16; i++) a.RM(0x11, 1, 1, i, 0, RCX, 32 * i);        // vmovupd [rcx+32i], ymm_i
            for (int j = 0; j < 10; j++) a.RM(0x10, 0, 0, 6 + j, 0, R9, 16 * j);     // vmovups xmm6+j, [r9+16j]
            a.B(0xC5); a.B(0xF8); a.B(0x77);                                         // vzeroupper
            a.B(0xC3);                                                               // ret
            return a.ToArray();
        }

        /// <summary>
        /// Totéž pro 32bitový proces: void __cdecl fn(double* state, double* consts, long iterations, byte* save),
        /// parametry jsou na zásobníku. V 32bitovém režimu je registrů ymm jen osm, proto se 64 řad počítá
        /// ve dvou polovinách po 32. Řady na sobě nezávisí, takže výsledek vychází na bit stejně jako
        /// v 64bitovém kódu; zátěž je ale lehčí, protože procesor má rozpracovaných 8 výpočtů místo 16.
        /// Registry eax, ecx, edx a všechny ymm smí volaná funkce v 32bitových Windows měnit.
        /// </summary>
        static byte[] BuildAvxCode32()
        {
            const int EAX = 0, EDX = 2;
            Asm a = new Asm();
            a.B(0x8B); a.B(0x44); a.B(0x24); a.B(0x04);                                  // mov eax, [esp+4]    state
            a.B(0x8B); a.B(0x54); a.B(0x24); a.B(0x08);                                  // mov edx, [esp+8]    consts
            for (int half = 0; half < 2; half++)
            {
                int o = 256 * half;
                a.B(0x8B); a.B(0x4C); a.B(0x24); a.B(0x0C);                              // mov ecx, [esp+12]   iterations (dolních 32 bitů)
                for (int i = 0; i < 8; i++) a.RM(0x10, 1, 1, i, 0, EAX, o + 32 * i);     // vmovupd ymm_i, [eax+o+32i]
                int loop = a.Length;
                for (int i = 0; i < 8; i++) a.RR(0x59, 1, 1, i, i, i);                   // vmulpd ymm_i, ymm_i, ymm_i
                for (int i = 0; i < 8; i++) a.RM(0x58, 1, 1, i, i, EDX, o + 32 * i);     // vaddpd ymm_i, ymm_i, [edx+o+32i]
                a.B(0xFF); a.B(0xC9);                                                    // dec ecx
                a.B(0x0F); a.B(0x85); a.I32(loop - (a.Length + 4));                      // jnz loop
                for (int i = 0; i < 8; i++) a.RM(0x11, 1, 1, i, 0, EAX, o + 32 * i);     // vmovupd [eax+o+32i], ymm_i
            }
            a.B(0xC5); a.B(0xF8); a.B(0x77);                                             // vzeroupper
            a.B(0xC3);                                                                   // ret
            return a.ToArray();
        }

        /// <summary>Program běží jako 32bitový proces: zátěž AVX počítá s osmi registry místo šestnácti a je lehčí.</summary>
        public static bool AvxNarrow { get { return IntPtr.Size == 4; } }

        static bool OsSupportsAvx()
        {
            try { return (Native.GetEnabledXStateFeatures() & 4) != 0; }
            catch (EntryPointNotFoundException) { return false; }     // starší Windows než 7 SP1
        }

        /// <summary>
        /// Připraví jádra a ověří je kontrolním výpočtem. Volá se jednou při startu programu, bez zátěže.
        /// noAvx je vývojový přepínač pro porovnání zátěže bez AVX.
        /// </summary>
        public static void Init(bool noAvx)
        {
            using (KernelMem m = new KernelMem())
            {
                ulong i = IntBlock(m.Table), f = FpBlock();
                if (i != ExpectedInt || f != ExpectedFp)
                    selfTestDetail = ((i != ExpectedInt ? "INT " + Fmt.Hex(i) + " " : "") + (f != ExpectedFp ? "FP " + Fmt.Hex(f) : "")).TrimEnd();

                if (noAvx) { avxProblem = 1; return; }
                // Strojový kód je jen pro procesory x86: 64bitový pro proces x64, 32bitový pro proces x86.
                // Na jiném procesoru (například ARM64, kde je ukazatel také osmibajtový) se nesmí spustit.
                int arch = Native.ProcessArchitecture();
                bool x64 = arch == Native.PROCESSOR_ARCHITECTURE_AMD64 && IntPtr.Size == 8;
                bool x86 = arch == Native.PROCESSOR_ARCHITECTURE_INTEL && IntPtr.Size == 4;
                if (!x64 && !x86) { avxProblem = 5; return; }
                if (!OsSupportsAvx()) { avxProblem = 2; return; }
                try
                {
                    byte[] code = x64 ? BuildAvxCode() : BuildAvxCode32();
                    avxCode = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)4096, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                    if (avxCode == IntPtr.Zero) { avxProblem = 3; return; }
                    Marshal.Copy(code, 0, avxCode, code.Length);
                    uint old;
                    if (!Native.VirtualProtect(avxCode, (UIntPtr)4096, Native.PAGE_EXECUTE_READ, out old))
                    {
                        avxProblem = 4;
                        return;
                    }
                    Native.FlushInstructionCache(Native.GetCurrentProcess(), avxCode, (UIntPtr)4096);
                    avxFn = (AvxFn)Marshal.GetDelegateForFunctionPointer(avxCode, typeof(AvxFn));
                    // Špatný výsledek zkoušky není důvod zátěž AVX vynechat: procesor, který instrukce AVX umí
                    // a počítá s nimi špatně, je vadný nebo nestabilní. Hlásí se to jako chyba kontrolního
                    // výpočtu a test zátěž AVX použije dál, takže chyby najde a ohlásí i sám.
                    ulong n = AvxBlock(m);
                    AvxAvailable = true;
                    if (n != ExpectedAvx)
                    {
                        ulong again = AvxBlock(m);
                        selfTestDetail = ((selfTestDetail ?? "") + " AVX " + Fmt.Hex(n) + (again != n ? ", " + Fmt.Hex(again) : "")).Trim();
                    }
                }
                catch (Exception ex) { AvxAvailable = false; avxProblem = 6; avxDetail = ex.Message; }
            }
        }

        /// <summary>Vývojová pomůcka (--selftest): otisky všech jader včetně srovnávacího výpočtu bez AVX.</summary>
        public static string SelfTestReport()
        {
            using (KernelMem m = new KernelMem())
            {
                ulong r = AvxBlockReference(m);
                return "process: " + (IntPtr.Size * 8) + "-bit, CLR " + Environment.Version + "\r\n" +
                       "system: " + SysInfo.OsName + "\r\n" +
                       "processor: " + SysInfo.CpuName + ", cores " + SysInfo.CoreCount + ", threads " + SysInfo.Cpus.Length +
                       ", L1 " + SysInfo.L1Data + ", L2 " + SysInfo.L2 + ", L3 " + SysInfo.L3 + "\r\n" +
                       "address space: " + SysInfo.AddressSpaceReport() + "\r\n" +
                       "INT " + Fmt.Hex(IntBlock(m.Table)) + " expected " + Fmt.Hex(ExpectedInt) + "\r\n" +
                       "FP  " + Fmt.Hex(FpBlock()) + " expected " + Fmt.Hex(ExpectedFp) + "\r\n" +
                       "REF " + Fmt.Hex(r) + " expected " + Fmt.Hex(ExpectedAvx) + "\r\n" +
                       "AVX " + (avxFn != null ? Fmt.Hex(AvxBlock(m)) : "-") + " available=" + AvxAvailable + " problem=" + AvxProblem + "\r\n" +
                       "weak AVX lanes: " + AvxWeakLanes() + "\r\n" +
                       "self-test error: " + SelfTestError + "\r\n";
            }
        }

        // ------------------------------------------------------------------ jádro s velkými daty

        /// <summary>
        /// Zaplní velký blok paměti zdánlivě náhodnými čísly, promíchá vzdálená místa mezi sebou a výsledek
        /// porovná s hodnotami spočítanými znovu jen v registrech. Zatěžuje mezipaměti, řadič paměti i RAM.
        /// Vrací počet neshod; první neshodu popíše v parametrech.
        /// </summary>
        public static long BigBlock(ulong* buf, long words, ulong seed, out long badIndex, out ulong expected, out ulong actual)
        {
            const ulong C = 0x9E3779B97F4A7C15UL;
            badIndex = -1; expected = 0; actual = 0;
            long half = words / 2, bad = 0;
            for (long i = 0; i < words; i++) buf[i] = Mix(seed + (ulong)i);
            for (long i = 0; i < half; i++)
            {
                long j = words - 1 - i;
                ulong a = buf[i], b = buf[j];
                buf[i] = a + ((b << 13) | (b >> 51));
                buf[j] = b ^ (a * C);
            }
            for (long i = 0; i < half; i++)
            {
                long j = words - 1 - i;
                ulong a = Mix(seed + (ulong)i), b = Mix(seed + (ulong)j);
                ulong e1 = a + ((b << 13) | (b >> 51)), e2 = b ^ (a * C);
                ulong v1 = buf[i], v2 = buf[j];
                if (v1 != e1) { if (bad++ == 0) { badIndex = i; expected = e1; actual = v1; } }
                if (v2 != e2) { if (bad++ == 0) { badIndex = j; expected = e2; actual = v2; } }
            }
            return bad;
        }
    }
}
