using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace TotalPcStressTest
{
    /// <summary>Název programu na jednom místě.</summary>
    internal static class App
    {
        public const string Name = "Total PC Stress Test";

        /// <summary>Název bez mezer – pro složku s nastavením a protokoly.</summary>
        public const string Id = "TotalPcStressTest";

        public static string Title
        {
            get { return Name + L.T(" – zátěžový test procesoru a paměti pro stolní počítače i notebooky", " – CPU & RAM stress test for desktops and laptops"); }
        }

        /// <summary>Složka s nastavením a protokoly. Vývojový přepínač --datadir ji přesměruje jinam.</summary>
        public static string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Id);

        /// <summary>
        /// Text pro zprávu, kterou lidé posílají dál: cesty do profilu uživatele (obsahují jméno uživatele Windows)
        /// nahradí zápisem %LOCALAPPDATA% a %USERPROFILE%, který Průzkumník i příkazová řádka otevřou stejně.
        /// </summary>
        public static string HideUserPaths(string text)
        {
            try
            {
                text = ReplaceIgnoreCase(text, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "%LOCALAPPDATA%");
                text = ReplaceIgnoreCase(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%");
            }
            catch (Exception) { }
            return text;
        }

        static string ReplaceIgnoreCase(string text, string what, string with)
        {
            if (string.IsNullOrEmpty(what) || what.Length < 4) return text;
            int i = 0;
            while ((i = text.IndexOf(what, i, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                text = text.Substring(0, i) + with + text.Substring(i + what.Length);
                i += with.Length;
            }
            return text;
        }
    }

    /// <summary>
    /// Jazyk rozhraní: čeština nebo angličtina. Texty jsou ve zdrojovém kódu vždy ve dvojici
    /// L.T("česky", "English"), takže překlad nemůže chybět ani se rozejít s kódem.
    /// </summary>
    internal static class L
    {
        public static bool Czech = true;

        public static string T(string cs, string en) { return Czech ? cs : en; }

        public static string Code { get { return Czech ? "cs" : "en"; } }

        /// <summary>Formát data a času ve zprávách.</summary>
        public static string DateTimeFormat { get { return Czech ? "d. M. yyyy HH:mm:ss" : "yyyy-MM-dd HH:mm:ss"; } }

        static string SettingsPath { get { return Path.Combine(App.DataDir, "settings.ini"); } }

        /// <summary>Zvolí jazyk: parametr --lang, jinak dříve uložená volba, jinak jazyk Windows.</summary>
        public static void Init(string forced)
        {
            string code = forced;
            if (string.IsNullOrEmpty(code))
            {
                try
                {
                    foreach (string line in File.ReadAllLines(SettingsPath))
                        if (line.StartsWith("lang=", StringComparison.OrdinalIgnoreCase)) code = line.Substring(5).Trim();
                }
                catch (Exception) { }     // soubor s nastavením ještě neexistuje
            }
            if (string.IsNullOrEmpty(code)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            code = code.ToLowerInvariant();
            Set(code == "cs" || code == "cz" || code == "sk");
        }

        /// <summary>Přepne jazyk textů i zápis čísel (desetinná čárka nebo tečka) ve všech vláknech.</summary>
        public static void Set(bool czech)
        {
            Czech = czech;
            CultureInfo ci = CultureInfo.GetCultureInfo(czech ? "cs-CZ" : "en-US");
            CultureInfo.DefaultThreadCurrentCulture = ci;
            CultureInfo.DefaultThreadCurrentUICulture = ci;
            Thread.CurrentThread.CurrentCulture = ci;
            Thread.CurrentThread.CurrentUICulture = ci;
        }

        /// <summary>Zapamatuje zvolený jazyk pro příští spuštění.</summary>
        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                File.WriteAllText(SettingsPath, "lang=" + Code + "\r\n");
            }
            catch (Exception) { }     // nejde-li volbu uložit, jazyk platí jen pro toto spuštění
        }
    }
}
