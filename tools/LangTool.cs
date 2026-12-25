// Translation helper for the program's texts. Built and run by tools\make-lang.cmd.
//
//   LangTool extract <program.exe> <template.pot> [--tsv=strings.tsv] [--wrapper=Type.Method ...]
//       Lists every text of the program: reads the compiled exe and collects the L.T("česky", "English") pairs.
//       A wrapper is a method that passes its first two string arguments on to L.T, written as Type.Method.
//   LangTool merge <strings.tsv> <translated.tsv> <out.po> <code> <native name>
//       Turns a numbered list of translations (id TAB text) into a .po file.
//   LangTool check <template.pot> <file.po> [...]
//       Reports what is missing, unused or unusable in each translation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;

namespace TotalPcStressTest
{
    static class LangTool
    {
        sealed class Entry { public string Cs, En; public List<string> Where = new List<string>(); }

        static int Main(string[] a)
        {
            try
            {
                if (a.Length >= 3 && a[0] == "extract") return Extract(a);
                if (a.Length == 6 && a[0] == "merge") return Merge(a[1], a[2], a[3], a[4], a[5]);
                if (a.Length >= 3 && a[0] == "check") return Check(a);
                Console.Error.WriteLine("Usage: LangTool extract|merge|check ... (see the top of tools\\LangTool.cs)");
                return 2;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("LangTool: " + e.Message);
                return 1;
            }
        }

        // ------------------------------------------------------------------ extract

        static Dictionary<short, OpCode> ops;

        static void LoadOpCodes()
        {
            ops = new Dictionary<short, OpCode>();
            foreach (FieldInfo f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (f.FieldType != typeof(OpCode)) continue;
                OpCode o = (OpCode)f.GetValue(null);
                ops[o.Value] = o;
            }
        }

        static int OperandSize(OpCode o, byte[] il, int at)
        {
            switch (o.OperandType)
            {
                case OperandType.InlineNone: return 0;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar: return 1;
                case OperandType.InlineVar: return 2;
                case OperandType.InlineI8:
                case OperandType.InlineR: return 8;
                case OperandType.InlineSwitch: return 4 + 4 * BitConverter.ToInt32(il, at);
                default: return 4;
            }
        }

        static int Extract(string[] a)
        {
            string exe = Path.GetFullPath(a[1]), pot = a[2], tsv = null;
            List<string> wrappers = new List<string>();
            for (int i = 3; i < a.Length; i++)
            {
                if (a[i].StartsWith("--wrapper=")) wrappers.Add(a[i].Substring(10));
                else if (a[i].StartsWith("--tsv=")) tsv = a[i].Substring(6);
            }
            LoadOpCodes();
            Assembly asm = Assembly.LoadFrom(exe);
            Type lt = asm.GetType("TotalPcStressTest.L") ?? FindL(asm);
            if (lt == null) throw new Exception("class L was not found in " + exe);

            List<Entry> list = new List<Entry>();
            Dictionary<string, Entry> byEn = new Dictionary<string, Entry>(StringComparer.Ordinal);
            List<string> dynamic = new List<string>(), clash = new List<string>();
            int calls = 0;
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (Type t in asm.GetTypes())
            {
                List<MethodBase> methods = new List<MethodBase>();
                methods.AddRange(t.GetMethods(all));
                methods.AddRange(t.GetConstructors(all));
                foreach (MethodBase m in methods)
                {
                    MethodBody body;
                    try { body = m.GetMethodBody(); } catch (Exception) { continue; }
                    if (body == null) continue;
                    byte[] il = body.GetILAsByteArray();
                    string where = Owner(t) + "." + (m.Name.StartsWith("<") ? Inner(m.Name) : m.Name);
                    string s1 = null, s2 = null;      // the two most recent instructions, when they were string constants
                    for (int i = 0; i < il.Length; )
                    {
                        short v = il[i] == 0xFE && i + 1 < il.Length ? (short)(0xFE00 | il[i + 1]) : il[i];
                        OpCode o;
                        if (!ops.TryGetValue(v, out o)) throw new Exception("unknown instruction in " + where);
                        int at = i + o.Size;
                        int size = OperandSize(o, il, at);
                        string str = null;
                        if (o == OpCodes.Ldstr) str = m.Module.ResolveString(BitConverter.ToInt32(il, at));
                        else if (o == OpCodes.Call || o == OpCodes.Callvirt)
                        {
                            MethodBase target = null;
                            try
                            {
                                target = m.Module.ResolveMethod(BitConverter.ToInt32(il, at),
                                    t.IsGenericType ? t.GetGenericArguments() : null, m.IsGenericMethod ? m.GetGenericArguments() : null);
                            }
                            catch (Exception) { }
                            if (target != null && IsTranslate(target, lt, wrappers))
                            {
                                calls++;
                                if (s1 != null && s2 != null) Add(list, byEn, s1, s2, where, clash);
                                else if (!IsWrapper(m, t, wrappers)) dynamic.Add(where);
                            }
                        }
                        s1 = s2;
                        s2 = str;
                        i = at + size;
                    }
                }
            }

            StringBuilder p = new StringBuilder();
            p.Append("# Texts of the program, extracted by tools\\make-lang.cmd. Do not edit by hand.\n");
            p.Append("# To translate: copy this file to lang\\<code>.po (for example lang\\de.po), fill in the msgstr lines\n");
            p.Append("# and set Language and X-Native-Name in the header. See CONTRIBUTING.md, section Translations.\n");
            p.Append("msgid \"\"\nmsgstr \"\"\n\"Language: \\n\"\n\"X-Native-Name: \\n\"\n\"MIME-Version: 1.0\\n\"\n\"Content-Type: text/plain; charset=UTF-8\\n\"\n\"Content-Transfer-Encoding: 8bit\\n\"\n");
            StringBuilder tb = new StringBuilder();
            int id = 0;
            foreach (Entry e in list)
            {
                id++;
                p.Append("\n#. cs: ").Append(Esc(e.Cs)).Append('\n');
                p.Append("#: ").Append(string.Join(" ", e.Where.ToArray())).Append('\n');
                p.Append("msgid \"").Append(Esc(e.En)).Append("\"\nmsgstr \"\"\n");
                tb.Append(id).Append('\t').Append(Esc(e.En)).Append('\t').Append(Esc(e.Cs)).Append('\t').Append(e.Where[0]).Append('\n');
            }
            File.WriteAllText(pot, p.ToString(), new UTF8Encoding(false));
            if (tsv != null) File.WriteAllText(tsv, tb.ToString(), new UTF8Encoding(false));
            Console.WriteLine("Texts: " + list.Count + " (from " + calls + " places in the code)");
            foreach (string s in clash) Console.WriteLine("Same English text with two Czech texts: " + s);
            foreach (string s in dynamic) Console.WriteLine("NOT A CONSTANT, cannot be translated: " + s);
            return dynamic.Count > 0 ? 1 : 0;
        }

        static Type FindL(Assembly asm)
        {
            foreach (Type t in asm.GetTypes())
                if (t.Name == "L" && t.GetMethod("T", BindingFlags.Public | BindingFlags.Static) != null) return t;
            return null;
        }

        static string Owner(Type t)
        {
            while (t.IsNested && t.Name.StartsWith("<")) t = t.DeclaringType;      // code inside an anonymous method
            return t.Name;
        }

        static string Inner(string name)
        {
            int a = name.IndexOf('<'), b = name.IndexOf('>');
            return b > a + 1 ? name.Substring(a + 1, b - a - 1) : name;
        }

        static bool IsTranslate(MethodBase target, Type lt, List<string> wrappers)
        {
            if (target.DeclaringType == lt && target.Name == "T") return true;
            return target.DeclaringType != null && wrappers.Contains(target.DeclaringType.Name + "." + target.Name);
        }

        static bool IsWrapper(MethodBase m, Type t, List<string> wrappers)
        {
            return wrappers.Contains(t.Name + "." + m.Name);
        }

        static void Add(List<Entry> list, Dictionary<string, Entry> byEn, string cs, string en, string where, List<string> clash)
        {
            if (en.Trim().Length == 0) return;
            Entry e;
            if (!byEn.TryGetValue(en, out e))
            {
                e = new Entry();
                e.Cs = cs;
                e.En = en;
                byEn[en] = e;
                list.Add(e);
            }
            else if (e.Cs != cs) clash.Add("\"" + Esc(en) + "\": \"" + Esc(e.Cs) + "\" / \"" + Esc(cs) + "\"");
            if (!e.Where.Contains(where)) e.Where.Add(where);
        }

        static string Esc(string s)
        {
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        static string Unesc(string s)
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) { b.Append(c); continue; }
                c = s[++i];
                b.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c == 'r' ? '\r' : c);
            }
            return b.ToString();
        }

        // ------------------------------------------------------------------ merge

        static int Merge(string sourceTsv, string translatedTsv, string outPo, string code, string name)
        {
            List<string[]> src = new List<string[]>();
            foreach (string line in File.ReadAllLines(sourceTsv, Encoding.UTF8))
                if (line.Length > 0) src.Add(line.Split('\t'));
            Dictionary<string, string> tr = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(translatedTsv, Encoding.UTF8))
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                tr[line.Substring(0, tab).Trim()] = line.Substring(tab + 1);
            }
            StringBuilder p = new StringBuilder();
            p.Append("# ").Append(name).Append(" translation of Total PC Stress Test.\n");
            p.Append("# Machine translation that no native speaker has reviewed yet. Corrections are welcome: see CONTRIBUTING.md.\n");
            p.Append("msgid \"\"\nmsgstr \"\"\n\"Language: ").Append(code).Append("\\n\"\n\"X-Native-Name: ").Append(name)
             .Append("\\n\"\n\"MIME-Version: 1.0\\n\"\n\"Content-Type: text/plain; charset=UTF-8\\n\"\n\"Content-Transfer-Encoding: 8bit\\n\"\n");
            int missing = 0, bad = 0, same = 0, done = 0;
            foreach (string[] s in src)
            {
                string en = Unesc(s[1]), t;
                p.Append("\n#: ").Append(s.Length > 3 ? s[3] : "").Append('\n');
                p.Append("msgid \"").Append(s[1]).Append("\"\n");
                if (!tr.TryGetValue(s[0], out t)) { missing++; Console.WriteLine("  missing: " + s[0] + " " + s[1]); p.Append("msgstr \"\"\n"); continue; }
                string fit = L.Fit(en, Unesc(t));
                if (fit == null)
                {
                    bad++;
                    Console.WriteLine("  unusable (placeholders differ): " + s[0] + " " + s[1] + "  =>  " + t);
                    p.Append("msgstr \"\"\n");
                    continue;
                }
                if (fit == en && en.Trim().Length > 3) same++;
                done++;
                p.Append("msgstr \"").Append(Esc(fit)).Append("\"\n");
            }
            File.WriteAllText(outPo, p.ToString(), new UTF8Encoding(false));
            Console.WriteLine(code + ": translated " + done + " of " + src.Count + ", missing " + missing + ", unusable " + bad + ", same as English " + same);
            return missing + bad > 0 ? 1 : 0;
        }

        // ------------------------------------------------------------------ check

        static int Check(string[] a)
        {
            string header;
            List<string> ids = PoIds(a[1]);
            int problems = 0;
            List<string> files = new List<string>();
            for (int i = 2; i < a.Length; i++)
            {
                // cmd.exe does not expand wildcards, so lang\*.po arrives as it was typed
                if (a[i].IndexOf('*') < 0) { files.Add(a[i]); continue; }
                string dir = Path.GetDirectoryName(a[i]);
                files.AddRange(Directory.GetFiles(dir.Length > 0 ? dir : ".", Path.GetFileName(a[i])));
            }
            foreach (string file in files)
            {
                Dictionary<string, string> po;
                using (TextReader r = new StreamReader(file, Encoding.UTF8)) po = L.ParsePo(r, out header, false);
                int missing = 0, bad = 0, unused = 0;
                Dictionary<string, bool> known = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (string id in ids)
                {
                    known[id] = true;
                    string t;
                    if (!po.TryGetValue(id, out t)) { missing++; continue; }
                    if (L.Fit(id, t) == null) { bad++; Console.WriteLine("  unusable (placeholders differ): " + Esc(id)); }
                }
                foreach (string id in po.Keys) if (!known.ContainsKey(id)) unused++;
                Console.WriteLine(Path.GetFileName(file) + ": " + (ids.Count - missing - bad) + " of " + ids.Count + " texts translated, missing " + missing +
                                  ", unusable " + bad + ", no longer used " + unused);
                problems += bad + missing;
            }
            return problems > 0 ? 1 : 0;
        }

        static List<string> PoIds(string pot)
        {
            // The template has empty translations, so the parser would drop its entries; read the msgid lines directly.
            List<string> ids = new List<string>();
            foreach (string line in File.ReadAllLines(pot, Encoding.UTF8))
            {
                if (!line.StartsWith("msgid \"") || line == "msgid \"\"") continue;
                ids.Add(Unesc(line.Substring(7, line.Length - 8)));
            }
            return ids;
        }
    }
}
