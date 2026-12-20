using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace TotalPcStressTest
{
    /// <summary>Co se při startu programu zjistilo o testu, který minule neskončil řádně.</summary>
    internal sealed class UnfinishedRun
    {
        public string LogPath = "";
        public string Mode = "";
        public DateTime Started, LastAlive;
        public bool Rebooted;                   // Windows od té doby startoval znovu
        public bool OnBattery;                  // test začal na baterii (notebook)
        public List<EventNote> Events;          // co si o tom zapsal Windows (může být null)

        public TimeSpan RanFor { get { return LastAlive - Started; } }
    }

    /// <summary>
    /// Protokol testu na disku. Nestabilní počítač během testu zamrzne nebo se restartuje, proto se
    /// každý řádek hned zapisuje až na disk a vedle protokolu leží značka „test běží“ s časem posledního
    /// známého okamžiku, kdy program ještě pracoval. Zůstane-li značka po startu programu na disku,
    /// test neskončil řádně.
    /// </summary>
    internal sealed class RunLog : IDisposable
    {
        const string TimeFormat = "yyyy-MM-ddTHH:mm:ss";

        FileStream log, marker;
        public string LogPath = "";

        /// <summary>Proč se protokol nepodařilo založit (jinak null).</summary>
        public string Problem;

        public static string LogDir { get { return Path.Combine(App.DataDir, "logs"); } }
        static string MarkerPath { get { return Path.Combine(App.DataDir, "running.state"); } }

        static FileStream OpenForWrite(string path)
        {
            // WriteThrough: data nezůstávají v mezipaměti Windows, jdou rovnou na disk.
            return new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough);
        }

        /// <summary>Založí protokol nového testu a značku „test běží“.</summary>
        public static RunLog Start(string mode, bool onBattery)
        {
            RunLog r = new RunLog();
            try
            {
                Directory.CreateDirectory(LogDir);
                DateTime now = DateTime.Now;
                r.LogPath = Path.Combine(LogDir, now.ToString("yyyy-MM-dd_HH-mm-ss") + ".log");
                r.log = OpenForWrite(r.LogPath);
                byte[] bom = Encoding.UTF8.GetPreamble();
                r.log.Write(bom, 0, bom.Length);

                r.marker = OpenForWrite(MarkerPath);
                using (Process p = Process.GetCurrentProcess())
                {
                    string text = "alive=" + now.ToString(TimeFormat, CultureInfo.InvariantCulture) + "\r\n" +
                                  "started=" + now.ToString(TimeFormat, CultureInfo.InvariantCulture) + "\r\n" +
                                  "pid=" + p.Id + "\r\n" +
                                  "pidstart=" + p.StartTime.Ticks + "\r\n" +
                                  "mode=" + mode + "\r\n" +
                                  "battery=" + (onBattery ? "1" : "0") + "\r\n" +
                                  "log=" + r.LogPath + "\r\n";
                    byte[] b = Encoding.UTF8.GetBytes(text);
                    r.marker.Write(b, 0, b.Length);
                    r.marker.Flush(true);
                }
            }
            catch (Exception ex)
            {
                r.Problem = ex.Message;
                r.CloseFiles();
            }
            return r;
        }

        /// <summary>Zapíše řádek protokolu a počká, až je opravdu na disku.</summary>
        public void Line(string text)
        {
            if (log == null) return;
            try
            {
                byte[] b = Encoding.UTF8.GetBytes(text + "\r\n");
                log.Write(b, 0, b.Length);
                log.Flush(true);
            }
            catch (Exception) { }
        }

        /// <summary>Poznamená do značky, že program v tuto chvíli ještě běží. Přepisuje se jen čas na začátku souboru.</summary>
        public void Alive()
        {
            if (marker == null) return;
            try
            {
                byte[] b = Encoding.UTF8.GetBytes("alive=" + DateTime.Now.ToString(TimeFormat, CultureInfo.InvariantCulture));
                marker.Seek(0, SeekOrigin.Begin);
                marker.Write(b, 0, b.Length);
                marker.Flush(true);
            }
            catch (Exception) { }
        }

        /// <summary>Test skončil řádně: značka se smaže.</summary>
        public void Finish()
        {
            CloseFiles();
            try { File.Delete(MarkerPath); }
            catch (Exception) { }
        }

        void CloseFiles()
        {
            try { if (log != null) log.Dispose(); } catch (Exception) { }
            try { if (marker != null) marker.Dispose(); } catch (Exception) { }
            log = null; marker = null;
        }

        public void Dispose() { CloseFiles(); }

        static bool ProcessStillRuns(int pid, long startTicks)
        {
            if (pid <= 0) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                    return p.StartTime.Ticks == startTicks;
            }
            catch (Exception) { return false; }       // proces s tímto číslem už neexistuje
        }

        /// <summary>
        /// Zjistí, jestli minulý test neskončil řádně (zůstala po něm značka). Značku přitom odstraní,
        /// takže se nález ohlásí jen jednou, a do starého protokolu připíše, co se zjistilo.
        /// </summary>
        public static UnfinishedRun CheckUnfinished()
        {
            string path = MarkerPath;
            try
            {
                if (!File.Exists(path)) return null;
                UnfinishedRun u = new UnfinishedRun();
                u.LastAlive = File.GetLastWriteTime(path);
                u.Started = u.LastAlive;
                int pid = 0;
                long pidStart = 0;
                string[] lines;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                    lines = sr.ReadToEnd().Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string line in lines)
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq), val = line.Substring(eq + 1);
                    DateTime t;
                    if (key == "alive" && DateTime.TryParseExact(val, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) u.LastAlive = t;
                    else if (key == "started" && DateTime.TryParseExact(val, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) u.Started = t;
                    else if (key == "pid") int.TryParse(val, out pid);
                    else if (key == "pidstart") long.TryParse(val, out pidStart);
                    else if (key == "mode") u.Mode = val;
                    else if (key == "battery") u.OnBattery = val == "1";
                    else if (key == "log") u.LogPath = val;
                }
                if (ProcessStillRuns(pid, pidStart)) return null;      // test právě běží v jiném okně programu

                if (u.Started > u.LastAlive) u.Started = u.LastAlive;
                DateTime boot = DateTime.Now - TimeSpan.FromMilliseconds(Native.GetTickCount64());
                u.Rebooted = boot > u.LastAlive;
                try { File.Delete(path); } catch (Exception) { }
                try
                {
                    if (u.LogPath.Length > 0 && File.Exists(u.LogPath))
                        File.AppendAllText(u.LogPath, DateTime.Now.ToString("HH:mm:ss") + "  " + DateTime.Now.ToString(L.DateTimeFormat) + ": " +
                            L.T("při dalším spuštění programu zjištěno, že tento test neskončil řádně. Poslední známka běhu: ", "at the next program start this test was found not to have finished properly. Last sign of life: ") +
                            u.LastAlive.ToString(L.DateTimeFormat) + (u.Rebooted ? L.T(". Windows od té doby startoval znovu.", ". Windows has started again since then.") : L.T(". Windows od té doby znovu nestartoval.", ". Windows has not restarted since then.")) + "\r\n", new UTF8Encoding(false));
                }
                catch (Exception) { }
                return u;
            }
            catch (Exception) { return null; }
        }
    }
}
