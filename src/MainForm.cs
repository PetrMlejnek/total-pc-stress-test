using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TotalPcStressTest
{
    internal sealed class MainForm : Form
    {
        const int HistoryLength = 60;

        readonly Options opt;
        float k = 1f;
        public SessionState RestartState;    // vyplněno, když se okno zavírá kvůli přepnutí jazyka

        RadioButton rbBoth, rbCpu, rbRam;
        ComboBox cbDuration, cbLang, cbLoad, cbThreads;
        Button btnStart, btnStop, btnReport, btnLogs, btnRamMax, btnBannerClose;
        NumericUpDown numRam;
        Label lblInfo, lblBanner, lblCpuHdr, lblRamHdr, lblAvx, lblRam, lblReserve, lblStatus, lblAdvice, lblCores, lblRamStatus, lblLogPath;
        TableLayoutPanel bannerPanel, rootTable, chartsTable, testTable;
        int compactLevel = -1;              // 0 = plné rozložení, 1 = nižší grafy, 2 = bez velkých grafů (malé obrazovky notebooků)
        Tile tileResult, tileTime, tileErrors, tileCpu, tileRam, tileTemp;
        ChartControl chCpu, chRam;
        CoreGridControl grid;
        ProgressBar progress;
        TabControl tabs;
        TextBox txtLog;
        System.Windows.Forms.Timer uiTimer;
        readonly ToolTip tip = new ToolTip();
        readonly bool isAdmin = IsElevated();     // program práva správce nepotřebuje, ale může s nimi být spuštěn
        Font statusFont, statusBoldFont;
        readonly List<int> durations = new List<int>();

        // sledování počítače
        readonly SystemMonitor monitor = new SystemMonitor();
        int lastSeq, tick;
        Sample last;
        readonly List<float> cpuHist = new List<float>(), ramHist = new List<float>(), mhzHist = new List<float>();
        double topMhz = double.NaN;         // nejvyšší frekvence naměřená od spuštění programu
        bool onBattery;                     // počítač právě běží na baterii
        bool modulesLogged;
        readonly ConcurrentQueue<string> notes = new ConcurrentQueue<string>();

        // nastavení testu paměti
        bool ramAuto = true, suppressRam;
        long ramSafeMb, availNow;

        // běžící test
        bool running, stopping, completed, forceClose;
        volatile bool closing;
        bool useCpu, useRam;
        DateTime runStarted;
        readonly Stopwatch runClock = new Stopwatch();
        readonly Stopwatch stopClock = new Stopwatch();     // jak dlouho trvá zastavení testu
        TimeSpan runLimit, stopElapsed, lastAlive, nextStatus;
        CpuTest cpu;
        RamTest ram;
        RunLog runLog;
        string runLogPath = "";
        RunSummary summary;
        string failure;
        bool injectedSeen, cpuLogFull, ramLogFull, ramAllocLogged, cpuNotesLogged;
        int wheaCount, ramThreads;
        readonly HashSet<long> wheaSeen = new HashSet<long>();
        readonly ConcurrentQueue<EventNote> wheaQueue = new ConcurrentQueue<EventNote>();
        volatile bool wheaStop;
        double sumLoad, minMhz, maxMhz, maxTemp;
        bool ranOnBattery, hadBattery;      // napájení během testu
        bool freqLow;                       // procesor právě drží výrazně nižší frekvenci než na začátku testu
        int lowCount, okCount, freqDropEvents;
        int loadSamples;
        long lastSwept;
        TimeSpan lastSweptTime;
        double ramSpeed;
        bool[] testedFlags = new bool[0];
        int[] errorCounts = new int[0];

        // upozornění na nedokončený minulý test
        UnfinishedRun unfinished;
        bool bannerDismissed;

        public MainForm(Options options, SessionState restored)
        {
            opt = options;
            Text = App.Title;
            Font = Theme.NewFont("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            using (Graphics g = CreateGraphics()) k = g.DpiX / 96f * Theme.Zoom;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;      // obrazovka, na které se okno otevře
            if (opt.WorkW > 0 && opt.WorkH > 0) wa = new Rectangle(0, 0, opt.WorkW, opt.WorkH);      // vývojový přepínač --workarea
            Size = new Size(Math.Min(S(1220), wa.Width), Math.Min(S(920), wa.Height));
            MinimumSize = new Size(Math.Min(S(1000), wa.Width), Math.Min(S(600), wa.Height));
            statusFont = Theme.NewFont("Segoe UI", 9f);
            statusBoldFont = Theme.NewFont("Segoe UI Semibold", 9.75f);
            testedFlags = new bool[SysInfo.Cpus.Length];
            errorCounts = new int[SysInfo.Cpus.Length];
            BuildUi();

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 250;
            uiTimer.Tick += delegate { OnUiTick(); };
            if (restored != null)
            {
                // Okno se znovu otevírá po přepnutí jazyka: na stejném místě a ve stejné velikosti.
                StartPosition = FormStartPosition.Manual;
                Bounds = restored.Bounds;
                WindowState = restored.WindowState;
            }
            else if (opt.Offscreen)
            {
                StartPosition = FormStartPosition.Manual;
                Location = new Point(-20000, 0);
            }
            Load += delegate
            {
                grid.Setup(SysInfo.Cpus);
                ApplyCompact();
                onBattery = Power.OnBattery;
                monitor.Start();
                if (restored != null) Restore(restored);
                else
                {
                    LogStartup();
                    unfinished = RunLog.CheckUnfinished();
                    if (unfinished != null) ReportUnfinished();
                }
                ApplyOptions(restored == null);
                RefreshRamLimits();
                UpdateInfo();
                UpdateBanner();
                UpdateButtons();
                ShowIdle();
                ShowSample(last);
                uiTimer.Start();
                StartAutomation();
            };
            FormClosing += OnClosing;
            Resize += delegate { ApplyCompact(); };
        }

        /// <summary>
        /// Na nízkých oknech (notebook 1366×768, zvětšené zobrazení) ubere místo velkým grafům,
        /// aby zbylo na grafy jednotlivých vláken a nic nebylo oříznuté.
        /// </summary>
        void ApplyCompact()
        {
            if (rootTable == null || WindowState == FormWindowState.Minimized) return;
            float h = ClientSize.Height / k;
            int level = h >= 800 ? 0 : h >= 640 ? 1 : 2;
            if (level == compactLevel) return;
            compactLevel = level;
            rootTable.SuspendLayout();
            testTable.SuspendLayout();
            rootTable.RowStyles[4].Height = level == 0 ? S(136) : level == 1 ? S(92) : 0;
            chartsTable.Visible = level < 2;
            testTable.RowStyles[6].Height = level == 0 ? S(22) : 0;
            lblCores.Visible = level == 0;
            testTable.ResumeLayout();
            rootTable.ResumeLayout();
        }

        /// <summary>Při automatických zkouškách se okno otevírá bez převzetí fokusu.</summary>
        protected override bool ShowWithoutActivation { get { return opt.Offscreen; } }

        int S(int px) { return (int)Math.Round(px * k); }

        protected override void CreateHandle()
        {
            base.CreateHandle();
            AppIcon.Apply(Handle);       // ikona programu místo výchozí ikony Windows Forms
        }

        // ------------------------------------------------------------------ sestavení okna

        TableLayoutPanel NewTable(int cols, int rows)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.ColumnCount = cols;
            t.RowCount = rows;
            t.Margin = Padding.Empty;
            t.Dock = DockStyle.Fill;
            return t;
        }

        Label NewLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, 0, S(6), 0);
            return l;
        }

        Label NewLine(Color color)
        {
            Label l = new Label();
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.AutoEllipsis = true;
            l.ForeColor = color;
            l.Margin = Padding.Empty;
            return l;
        }

        Button NewButton(string text)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            b.Padding = new Padding(S(8), S(2), S(8), S(2));
            b.Margin = new Padding(0, 0, S(6), 0);
            b.Anchor = AnchorStyles.Left;
            b.UseVisualStyleBackColor = true;
            return b;
        }

        RadioButton NewRadio(string text)
        {
            RadioButton r = new RadioButton();
            r.Text = text;
            r.AutoSize = true;
            r.Anchor = AnchorStyles.Left;
            r.Margin = new Padding(0, 0, S(12), 0);
            return r;
        }

        FlowLayoutPanel NewFlow()
        {
            FlowLayoutPanel f = new FlowLayoutPanel();
            f.Dock = DockStyle.Fill;
            f.WrapContents = false;
            f.Margin = Padding.Empty;
            return f;
        }

        ComboBox NewCombo(int width)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Width = S(width);
            c.Anchor = AnchorStyles.Left;
            c.Margin = new Padding(0, 0, S(14), 0);
            return c;
        }

        static string DurationName(int seconds)
        {
            switch (seconds)
            {
                case 0: return L.T("Do zastavení", "Until stopped");
                case 600: return L.T("10 minut", "10 minutes");
                case 1800: return L.T("30 minut", "30 minutes");
                case 3600: return L.T("1 hodina", "1 hour");
                case 10800: return L.T("3 hodiny", "3 hours");
                case 28800: return L.T("8 hodin", "8 hours");
                default: return seconds + " s";
            }
        }

        void BuildUi()
        {
            TableLayoutPanel root = NewTable(1, 7);
            root.Padding = new Padding(S(10), S(8), S(10), S(4));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(38)));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(96)));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(136)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(26)));
            Controls.Add(root);
            rootTable = root;

            // --- co testovat, jak dlouho, Spustit a Zastavit
            TableLayoutPanel bar = NewTable(8, 1);
            for (int i = 0; i < 6; i++) bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            FlowLayoutPanel modes = new FlowLayoutPanel();
            modes.AutoSize = true;
            modes.WrapContents = false;
            modes.Anchor = AnchorStyles.Left;
            modes.Margin = new Padding(0, 0, S(10), 0);
            rbBoth = NewRadio(L.T("Procesor i paměť", "CPU and RAM"));
            rbCpu = NewRadio(L.T("Jen procesor", "CPU only"));
            rbRam = NewRadio(L.T("Jen paměť RAM", "RAM only"));
            rbBoth.Checked = true;
            EventHandler modeChanged = delegate(object sender, EventArgs e)
            {
                if (!((RadioButton)sender).Checked) return;
                RefreshRamLimits();
                UpdateButtons();
            };
            foreach (RadioButton rb in new RadioButton[] { rbBoth, rbCpu, rbRam })
            {
                rb.CheckedChanged += modeChanged;
                modes.Controls.Add(rb);
            }

            cbDuration = NewCombo(118);
            durations.AddRange(new int[] { 600, 1800, 3600, 10800, 28800, 0 });
            if (opt.Seconds > 0 && !durations.Contains(opt.Seconds)) durations.Add(opt.Seconds);
            foreach (int d in durations) cbDuration.Items.Add(DurationName(d));
            cbDuration.SelectedIndex = 2;

            btnStart = NewButton(L.T("▶  Spustit test", "▶  Start test"));
            btnStart.Font = Theme.NewFont("Segoe UI Semibold", 9f);
            btnStart.Click += delegate { StartTest(false); };
            btnStop = NewButton(L.T("■  Zastavit", "■  Stop"));
            btnStop.Click += delegate { BeginStop(false); };

            cbLang = new ComboBox();
            cbLang.DropDownStyle = ComboBoxStyle.DropDownList;
            cbLang.Items.Add("Čeština");       // názvy jazyků se nepřekládají
            cbLang.Items.Add("English");
            cbLang.SelectedIndex = L.Czech ? 0 : 1;
            cbLang.Width = S(92);
            cbLang.Anchor = AnchorStyles.Left;
            cbLang.Margin = Padding.Empty;
            cbLang.SelectedIndexChanged += delegate { ChangeLanguage(cbLang.SelectedIndex == 0); };

            bar.Controls.Add(NewLabel(L.T("Co testovat:", "What to test:")), 0, 0);
            bar.Controls.Add(modes, 1, 0);
            bar.Controls.Add(NewLabel(L.T("Doba testu:", "Duration:")), 2, 0);
            bar.Controls.Add(cbDuration, 3, 0);
            bar.Controls.Add(btnStart, 4, 0);
            bar.Controls.Add(btnStop, 5, 0);
            bar.Controls.Add(cbLang, 7, 0);
            root.Controls.Add(bar, 0, 0);

            // --- údaje o počítači a upozornění
            lblInfo = new Label();
            lblInfo.AutoSize = true;
            lblInfo.Dock = DockStyle.Fill;
            lblInfo.ForeColor = Theme.Muted;
            lblInfo.Margin = new Padding(0, S(2), 0, S(6));
            root.Controls.Add(lblInfo, 0, 1);

            bannerPanel = new TableLayoutPanel();
            bannerPanel.ColumnCount = 2;
            bannerPanel.RowCount = 1;
            bannerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bannerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bannerPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bannerPanel.AutoSize = true;
            bannerPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            bannerPanel.Dock = DockStyle.Fill;
            bannerPanel.Margin = new Padding(0, 0, 0, S(8));
            bannerPanel.Padding = new Padding(S(8), S(6), S(6), S(6));
            bannerPanel.Visible = false;
            lblBanner = new Label();
            lblBanner.AutoSize = true;
            lblBanner.Dock = DockStyle.Fill;
            lblBanner.Margin = new Padding(0, 0, S(8), 0);
            btnBannerClose = NewButton(L.T("Rozumím, skrýt", "Got it, hide"));
            btnBannerClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBannerClose.Margin = Padding.Empty;
            btnBannerClose.Click += delegate { bannerDismissed = true; UpdateBanner(); };
            bannerPanel.Controls.Add(lblBanner, 0, 0);
            bannerPanel.Controls.Add(btnBannerClose, 1, 0);
            root.Controls.Add(bannerPanel, 0, 2);

            // --- dlaždice
            TableLayoutPanel tiles = NewTable(6, 1);
            for (int i = 0; i < 6; i++) tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 6f));
            tiles.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            tileResult = new Tile(); tileTime = new Tile(); tileErrors = new Tile(); tileCpu = new Tile(); tileRam = new Tile(); tileTemp = new Tile();
            Tile[] all = { tileResult, tileTime, tileErrors, tileCpu, tileRam, tileTemp };
            for (int i = 0; i < all.Length; i++)
            {
                all[i].Dock = DockStyle.Fill;
                all[i].Margin = new Padding(i == 0 ? 0 : S(4), 0, i == all.Length - 1 ? 0 : S(4), S(8));
                tiles.Controls.Add(all[i], i, 0);
            }
            root.Controls.Add(tiles, 0, 3);

            // --- grafy vytížení procesoru a obsazení paměti
            TableLayoutPanel charts = NewTable(2, 1);
            charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            charts.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            chCpu = new ChartControl();
            chCpu.LineColor = Theme.Accent;
            chRam = new ChartControl();
            chRam.LineColor = Theme.Ram;
            lblCpuHdr = new Label();
            lblRamHdr = new Label();
            lblCpuHdr.Text = L.T("Vytížení procesoru: měřím…", "CPU load: measuring…");
            lblRamHdr.Text = L.T("Paměť RAM: měřím…", "RAM: measuring…");
            charts.Controls.Add(ChartPanel(lblCpuHdr, chCpu, new Padding(0, 0, S(4), S(6)), L.T("— frekvence v % maxima", "— frequency in % of peak")), 0, 0);
            charts.Controls.Add(ChartPanel(lblRamHdr, chRam, new Padding(S(4), 0, 0, S(6)), null), 1, 0);
            root.Controls.Add(charts, 0, 4);
            chartsTable = charts;

            // --- záložky
            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Margin = Padding.Empty;
            TabPage tpTest = new TabPage(L.T("Test", "Test"));
            TabPage tpLog = new TabPage(L.T("Protokol", "Log"));
            TabPage tpAbout = new TabPage(L.T("Co test umí a co ne", "What the test can and cannot do"));
            foreach (TabPage tp in new TabPage[] { tpTest, tpLog, tpAbout })
            {
                tp.UseVisualStyleBackColor = false;
                tp.BackColor = Theme.Card;
                tp.Padding = new Padding(S(8));
                tabs.TabPages.Add(tp);
            }
            root.Controls.Add(tabs, 0, 5);
            BuildTestTab(tpTest);
            BuildLogTab(tpLog);

            TextBox about = new TextBox();
            about.Multiline = true;
            about.ReadOnly = true;
            about.ScrollBars = ScrollBars.Vertical;
            about.Dock = DockStyle.Fill;
            about.BackColor = Theme.Card;
            about.BorderStyle = BorderStyle.None;
            about.Font = Theme.NewFont("Segoe UI", 9.75f);
            about.Text = AboutText();
            about.TabStop = false;
            tpAbout.Controls.Add(about);

            // --- patička: verze, autor a odkazy na stránku projektu
            TableLayoutPanel foot = NewTable(2, 1);
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foot.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            foot.Margin = new Padding(0, S(4), 0, 0);
            // Levý text vyplní zbytek řádku: na úzkém okně se zkrátí on (s výpustkou), odkazy zůstanou celé.
            Label version = NewLine(Theme.Muted);
            version.Text = App.NameVersion + "   ·   © " + App.Year + " " + App.Author + "   ·   " +
                           L.T("svobodný software (licence MIT), bez záruky", "free software (MIT license), no warranty");
            FlowLayoutPanel links = new FlowLayoutPanel();
            links.AutoSize = true;
            links.WrapContents = false;
            links.Margin = Padding.Empty;
            links.Anchor = AnchorStyles.Right;
            links.Controls.Add(NewLink(L.T("Aktualizace ke stažení", "Download updates"), App.Releases));
            links.Controls.Add(NewLink(L.T("Web projektu (GitHub)", "Project page (GitHub)"), App.Website));
            // Dobrovolný příspěvek: jen obyčejný odkaz. Program na něj nikdy sám neupozorňuje a nic se za něj neodemyká.
            if (App.Donate.Length > 0) links.Controls.Add(NewLink(L.T("Podpořit autora", "Support the author"), App.Donate));
            foot.Controls.Add(version, 0, 0);
            foot.Controls.Add(links, 1, 0);
            root.Controls.Add(foot, 0, 6);
        }

        LinkLabel NewLink(string text, string url)
        {
            LinkLabel l = new LinkLabel();
            l.Text = text;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(S(16), 0, 0, 0);
            l.LinkColor = Theme.Accent;
            l.ActiveLinkColor = Theme.Accent;
            l.LinkBehavior = LinkBehavior.HoverUnderline;
            l.LinkClicked += delegate { OpenUrl(url); };
            tip.SetToolTip(l, url);
            return l;
        }

        static bool IsElevated()
        {
            try
            {
                using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent())
                    return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// Otevře adresu ve výchozím prohlížeči. Program sám se k internetu nepřipojuje, jen předá adresu Windows.
        /// Kdyby běžel s právy správce, prohlížeč spuštěný přímo z něj by je zdědil. Odkaz pak otevře Průzkumník:
        /// požadavek převezme jeho už běžící proces s právy přihlášeného uživatele.
        /// </summary>
        void OpenUrl(string url)
        {
            try
            {
                ProcessStartInfo psi = isAdmin
                    ? new ProcessStartInfo("explorer.exe", "\"" + url + "\"")
                    : new ProcessStartInfo(url);
                psi.UseShellExecute = !isAdmin;
                Process.Start(psi);
            }
            catch (Exception)
            {
                string copied = "";
                try { Clipboard.SetText(url); copied = L.T("\n\nAdresa je zkopírovaná do schránky.", "\n\nThe address has been copied to the clipboard."); }
                catch (Exception) { }
                MessageBox.Show(this, L.T("Odkaz se nepodařilo otevřít:\n", "The link could not be opened:\n") + url + copied,
                                App.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        Panel ChartPanel(Label header, ChartControl chart, Padding margin, string legend)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.Margin = margin;
            chart.Dock = DockStyle.Fill;
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = S(20);
            header.Dock = DockStyle.Fill;
            header.AutoEllipsis = true;
            top.Controls.Add(header);      // vyplní zbytek řádku
            if (legend != null)
            {
                // popisek druhé čáry grafu, v její barvě
                Label l = new Label();
                l.Text = legend;
                l.AutoSize = true;
                l.Dock = DockStyle.Right;
                l.ForeColor = chart.Line2Color;
                l.Font = Theme.NewFont("Segoe UI", 8.25f);
                l.Margin = Padding.Empty;
                top.Controls.Add(l);       // přidaný později = ukotvený dřív (vpravo)
            }
            p.Controls.Add(chart);     // vyplní zbytek
            p.Controls.Add(top);       // přidaný později = ukotvený dřív (nahoře)
            return p;
        }

        void BuildTestTab(TabPage page)
        {
            TableLayoutPanel t = NewTable(1, 9);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(32)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(32)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(18)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(30)));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // rada k výsledku: na užším okně potřebuje víc řádků
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(22)));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(26)));
            page.Controls.Add(t);
            testTable = t;

            // nastavení testu procesoru
            FlowLayoutPanel cpuRow = NewFlow();
            cbLoad = NewCombo(372);
            cbLoad.Items.Add(L.T("Střídavě: největší zahřátí a velká data (doporučeno)", "Alternating: maximum heat and large data (recommended)"));
            cbLoad.Items.Add(L.T("Největší zahřátí – malá data v mezipaměti procesoru", "Maximum heat – small data in the CPU cache"));
            cbLoad.Items.Add(L.T("Velká data – procesor, řadič paměti a RAM", "Large data – CPU, memory controller and RAM"));
            cbLoad.SelectedIndex = 0;
            cbLoad.SelectedIndexChanged += delegate { RefreshRamLimits(); };
            cbThreads = NewCombo(124);
            int n = SysInfo.Cpus.Length;
            cbThreads.Items.Add(L.T("Všechna (", "All (") + n + ")");
            for (int i = n - 1; i >= 1; i--) cbThreads.Items.Add(i.ToString());
            cbThreads.SelectedIndex = 0;
            cbThreads.SelectedIndexChanged += delegate { RefreshRamLimits(); };
            lblAvx = NewLabel(Kernels.AvxAvailable
                ? L.T("Zátěž používá instrukce AVX.", "The load uses AVX instructions.")
                : L.T("Bez AVX: ", "No AVX: ") + Kernels.AvxProblem + ".");
            lblAvx.ForeColor = Theme.Muted;
            Label l1 = NewLabel(L.T("Zátěž procesoru:", "CPU load:"));
            l1.MinimumSize = new Size(S(112), 0);
            cpuRow.Controls.Add(l1);
            cpuRow.Controls.Add(cbLoad);
            cpuRow.Controls.Add(NewLabel(L.T("Zatížit vláken:", "Threads to load:")));
            cpuRow.Controls.Add(cbThreads);
            cpuRow.Controls.Add(lblAvx);
            t.Controls.Add(cpuRow, 0, 0);

            // nastavení testu paměti
            FlowLayoutPanel ramRow = NewFlow();
            numRam = new NumericUpDown();
            numRam.Minimum = 0;
            numRam.Maximum = 100000000;
            numRam.Increment = 256;
            numRam.ThousandsSeparator = true;
            numRam.Width = S(96);
            numRam.TextAlign = HorizontalAlignment.Right;
            numRam.Anchor = AnchorStyles.Left;
            numRam.Margin = new Padding(0, 0, S(4), 0);
            numRam.ValueChanged += delegate
            {
                if (suppressRam) return;
                ramAuto = false;        // uživatel zadal vlastní množství
                UpdateRamLabel();
            };
            btnRamMax = NewButton(L.T("Maximum", "Maximum"));
            btnRamMax.Margin = new Padding(S(6), 0, S(10), 0);
            btnRamMax.Click += delegate { ramAuto = true; RefreshRamLimits(); };
            lblRam = NewLabel("");
            Label l2 = NewLabel(L.T("Testovat paměti:", "Memory to test:"));
            l2.MinimumSize = new Size(S(112), 0);
            ramRow.Controls.Add(l2);
            ramRow.Controls.Add(numRam);
            ramRow.Controls.Add(NewLabel("MB"));
            ramRow.Controls.Add(btnRamMax);
            ramRow.Controls.Add(lblRam);
            t.Controls.Add(ramRow, 0, 1);

            lblReserve = NewLine(Theme.Muted);
            lblReserve.TextAlign = ContentAlignment.TopLeft;
            t.Controls.Add(lblReserve, 0, 2);

            progress = new ProgressBar();
            progress.Minimum = 0; progress.Maximum = 1000;
            progress.Dock = DockStyle.Fill;
            progress.Margin = new Padding(0, S(2), 0, S(2));
            t.Controls.Add(progress, 0, 3);

            lblStatus = NewLine(Theme.Muted);
            t.Controls.Add(lblStatus, 0, 4);

            lblAdvice = new Label();
            lblAdvice.AutoSize = true;          // zalamuje se podle šířky okna a řádek tabulky roste s ním
            lblAdvice.Dock = DockStyle.Fill;
            lblAdvice.ForeColor = Theme.Text;
            lblAdvice.Margin = new Padding(0, 0, 0, S(2));
            lblAdvice.MinimumSize = new Size(0, S(36));
            t.Controls.Add(lblAdvice, 0, 5);

            lblCores = NewLine(Theme.Muted);
            lblCores.TextAlign = ContentAlignment.BottomLeft;
            lblCores.Text = L.T("Vytížení jednotlivých vláken procesoru (logických procesorů) za poslední minutu. Červeně se vyznačí vlákno, které spočítalo chybný výsledek.",
                                "Load of the individual processor threads (logical processors) over the last minute. A thread that computed a wrong result is marked in red.");
            t.Controls.Add(lblCores, 0, 6);

            grid = new CoreGridControl();
            grid.Dock = DockStyle.Fill;
            grid.Margin = new Padding(0, S(4), 0, S(2));
            t.Controls.Add(grid, 0, 7);

            lblRamStatus = NewLine(Theme.Text);
            t.Controls.Add(lblRamStatus, 0, 8);
        }

        void BuildLogTab(TabPage page)
        {
            TableLayoutPanel t = NewTable(1, 2);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            page.Controls.Add(t);

            TableLayoutPanel top = NewTable(3, 1);
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            lblLogPath = NewLine(Theme.Muted);
            btnLogs = NewButton(L.T("Otevřít složku s protokoly", "Open the log folder"));
            btnLogs.Click += delegate { OpenLogFolder(); };
            btnReport = NewButton(L.T("Uložit zprávu…", "Save report…"));
            btnReport.Margin = Padding.Empty;
            btnReport.Click += delegate { SaveReport(); };
            top.Controls.Add(lblLogPath, 0, 0);
            top.Controls.Add(btnLogs, 1, 0);
            top.Controls.Add(btnReport, 2, 0);
            t.Controls.Add(top, 0, 0);

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Dock = DockStyle.Fill;
            txtLog.BackColor = Theme.Card;
            txtLog.BorderStyle = BorderStyle.None;
            txtLog.Font = Theme.NewFont("Consolas", 9f);
            t.Controls.Add(txtLog, 0, 1);
        }

        static string AboutText()
        {
            string nl = "\r\n";
            return L.T(
                "Program je určený pro stolní počítače i notebooky s Windows." + nl + nl +
                "CO PROGRAM DĚLÁ" + nl +
                "•  Test procesoru: každé vlákno procesoru pořád dokola počítá úlohy, jejichž správný výsledek je předem známý, a každý výsledek kontroluje. Špatný výsledek znamená, že procesor – nebo jeho napájení, chlazení či nastavení v BIOSu – nepracuje spolehlivě. Zátěž používá instrukce AVX, celá čísla, plovoucí čárku i velké bloky dat a každé vlákno je připoutané ke svému jádru, takže program pozná, které jádro počítalo špatně." + nl +
                "•  Test paměti: program zabere volnou paměť, zamkne ji, aby ji Windows neodložil na disk, a pořád dokola do ní zapisuje vzory (náhodná data, samé nuly a jedničky, šachovnici, kráčející bit, adresu jako data) a čte je zpět. U každé chyby zapíše adresu, co zapsal a co přečetl." + nl +
                "•  Po celou dobu sleduje, jestli Windows nezaznamenal hardwarovou chybu (události WHEA-Logger v systémovém protokolu)." + nl + nl +
                "CO PROGRAM NEUMÍ" + nl +
                "•  Paměť, kterou právě používá Windows a spuštěné programy, otestovat nejde. Program proto prověří jen volnou část a před spuštěním ukáže, kolik procent instalované paměti to je. Pro konečný verdikt o vadném modulu použijte tester spouštěný z USB mimo Windows (například MemTest86 nebo Memtest86+) – ten vidí paměť celou." + nl +
                "•  Adresa chyby paměti je adresa uvnitř tohoto programu. Na kterém modulu chyba leží, se z Windows bez ovladače zjistit nedá – testujte moduly po jednom." + nl +
                "•  Teplotu jader procesoru Windows bez zvláštního ovladače neposkytuje. Program ukáže jen teplotu z tepelné zóny ACPI, pokud ji počítač má; na stolních počítačích většinou chybí. Teploty sledujte programem od výrobce desky nebo procesoru." + nl +
                "•  Zátěž nepoužívá instrukce AVX-512." + nl + nl +
                "NOTEBOOKY" + nl +
                "•  Připojte nabíječku. Na baterii procesor nejede naplno, takže test je mírnější, a baterie se rychle vybije. Program na běh z baterie upozorní." + nl +
                "•  Notebook při plné zátěži běžně sníží frekvenci procesoru, aby se nepřehřál. Není to chyba – program pokles ukáže v grafu (oranžová čára) a zapíše do protokolu. Zátěž je pak ale menší." + nl +
                "•  Položte notebook na pevnou podložku, aby měl volné větrací otvory." + nl + nl +
                "JAK ČÍST VÝSLEDEK" + nl +
                "•  Nalezená chyba je spolehlivý nález: bezchybný počítač tyto úlohy zvládne vždy." + nl +
                "•  Test bez chyb zvyšuje jistotu, ale stabilitu nedokazuje. Čím déle běží, tím víc vypovídá; po výměně modulů nebo procesoru a po zapnutí XMP/EXPO jej nechte běžet několik hodin." + nl +
                "•  Když počítač během testu zamrzne, restartuje se nebo ukáže modrou obrazovku, je to také výsledek: stabilní není. Protokol se ukládá průběžně a program při příštím spuštění oznámí, kdy test skončil.",

                "The program is meant for desktops and laptops running Windows." + nl + nl +
                "WHAT THE PROGRAM DOES" + nl +
                "•  CPU test: every processor thread keeps computing tasks whose correct result is known in advance and checks every result. A wrong result means that the processor – or its power delivery, cooling or BIOS settings – does not work reliably. The load uses AVX instructions, integers, floating point and large blocks of data, and each thread is pinned to its core, so the program can tell which core computed wrongly." + nl +
                "•  RAM test: the program takes the free memory, locks it so that Windows cannot page it out to disk, and keeps writing patterns into it (random data, all zeros and ones, checkerboard, walking bit, address as data) and reading them back. For every error it records the address, what was written and what was read." + nl +
                "•  All the while it watches whether Windows has logged a hardware error (WHEA-Logger events in the System event log)." + nl + nl +
                "WHAT THE PROGRAM CANNOT DO" + nl +
                "•  Memory currently used by Windows and running programs cannot be tested. The program therefore checks only the free part and shows before the start what share of the installed memory that is. For a definite verdict on a faulty module, use a tester that boots from USB outside Windows (for example MemTest86 or Memtest86+) – it sees all of the memory." + nl +
                "•  The address of a memory error is an address inside this program. Which module the error is on cannot be determined from Windows without a driver – test the modules one at a time." + nl +
                "•  Windows does not provide the processor core temperature without a special driver. The program shows only the temperature of an ACPI thermal zone, if the computer has one; desktops mostly do not. Watch temperatures with the tool from your motherboard or processor maker." + nl +
                "•  The load does not use AVX-512 instructions." + nl + nl +
                "LAPTOPS" + nl +
                "•  Plug in the charger. On battery the processor does not run at full power, so the test is lighter, and the battery drains quickly. The program warns you when the computer runs on battery." + nl +
                "•  Under full load a laptop commonly lowers the processor frequency to avoid overheating. That is not an error – the program shows the drop in the chart (orange line) and writes it to the log. The load is then lighter, though." + nl +
                "•  Put the laptop on a hard surface so that its vents stay clear." + nl + nl +
                "HOW TO READ THE RESULT" + nl +
                "•  An error found is a reliable finding: a sound computer always gets these tasks right." + nl +
                "•  A test without errors raises confidence but does not prove stability. The longer it runs, the more it tells; after replacing modules or the processor and after enabling XMP/EXPO, let it run for several hours." + nl +
                "•  If the computer freezes, restarts or shows a blue screen during the test, that is a result too: it is not stable. The log is saved continuously and the program tells you at its next start when the test broke off.");
        }

        // ------------------------------------------------------------------ údaje o počítači, upozornění, protokol

        void Post(MethodInvoker a)
        {
            if (closing) return;
            try { if (IsHandleCreated) BeginInvoke(a); }
            catch (InvalidOperationException) { }
        }

        void UpdateInfo()
        {
            lblInfo.Text = SysInfo.CpuSummary + "   ·   " + SysInfo.RamSummary + "   ·   " + SysInfo.OsName;
        }

        void Log(string text)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + text;
            txtLog.AppendText(line + "\r\n");
            if (runLog != null) runLog.Line(line);
        }

        void LogStartup()
        {
            Log(App.NameVersion + "  ·  " + DateTime.Now.ToString(L.DateTimeFormat));
            Log(L.T("Procesor: ", "Processor: ") + SysInfo.CpuSummary);
            Log(L.T("Paměť: ", "Memory: ") + Fmt.Mem(SysInfo.InstalledBytes) + L.T(" instalováno, ", " installed, ") + Fmt.Mem(SysInfo.VisibleBytes) + L.T(" dostupno pro Windows", " usable by Windows"));
            Log(L.T("Systém: ", "System: ") + SysInfo.OsName);
            Log(Kernels.AvxAvailable ? L.T("Zátěž AVX: k dispozici", "AVX load: available") : L.T("Zátěž AVX: není k dispozici – ", "AVX load: not available – ") + Kernels.AvxProblem);
            if (Kernels.SelfTestError != null) Log("✖  " + Kernels.SelfTestError);

            // Co si Windows zapsal o hardwarových chybách dřív – jen pro souvislost, čte se na pozadí.
            Thread t = new Thread(delegate()
            {
                List<EventNote> list = EventWatch.Query(DateTime.Now.AddDays(-30), false, false);
                if (list == null) notes.Enqueue(L.T("Protokol událostí Windows se nepodařilo přečíst – hardwarové chyby (WHEA) nebude možné sledovat.", "The Windows event log could not be read – hardware errors (WHEA) cannot be watched."));
                else if (list.Count == 0) notes.Enqueue(L.T("Windows za posledních 30 dní nezaznamenal žádnou hardwarovou chybu (WHEA).", "Windows has logged no hardware error (WHEA) in the last 30 days."));
                else notes.Enqueue(L.T("Pozor: Windows za posledních 30 dní zaznamenal hardwarové chyby (WHEA): ", "Caution: Windows has logged hardware errors (WHEA) in the last 30 days: ") + list.Count +
                                   L.T(", poslední ", ", the last one on ") + list[list.Count - 1].Time.ToString(L.DateTimeFormat) + ".");
            });
            t.IsBackground = true;
            t.Start();
        }

        /// <summary>Minulý test neskončil řádně: zapsat do protokolu a zjistit, co o tom ví Windows.</summary>
        void ReportUnfinished()
        {
            UnfinishedRun u = unfinished;
            Log("⚠  " + UnfinishedText(u, false));
            Thread t = new Thread(delegate()
            {
                List<EventNote> list = EventWatch.Query(u.Started.AddSeconds(-5), true, true);
                Post(delegate
                {
                    u.Events = list ?? new List<EventNote>();
                    foreach (EventNote n in u.Events) Log(L.T("   Windows si zapsal: ", "   Windows logged: ") + n.Describe());
                    UpdateBanner();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        static string UnfinishedText(UnfinishedRun u, bool withEvents)
        {
            StringBuilder s = new StringBuilder();
            s.Append(L.T("Minulý test", "The previous test"));
            if (u.Mode.Length > 0) s.Append(" (" + u.Mode + ")");
            s.Append(L.T(" neskončil řádně. Spuštěn ", " did not finish properly. Started ") + u.Started.ToString(L.DateTimeFormat) +
                     L.T(", poslední známka běhu ", ", last sign of life ") + u.LastAlive.ToString(L.DateTimeFormat) +
                     L.T(" – po ", " – after ") + Fmt.Duration(u.RanFor) + L.T(" testu. ", " of testing. "));
            if (u.Rebooted)
                s.Append(L.T("Windows od té doby startoval znovu: počítač během testu nejspíš zamrzl, sám se restartoval nebo přišel o napájení. To je známka, že není stabilní.",
                             "Windows has started again since then: the computer most likely froze, restarted by itself or lost power during the test. That is a sign that it is not stable.") +
                         (u.OnBattery ? L.T(" Test ale běžel na baterii – příčinou může být i vybitá baterie.", " The test ran on battery, though – a drained battery may also be the cause.") : ""));
            else
                s.Append(L.T("Windows se od té doby nerestartoval: program byl ukončen násilím nebo sám spadl, počítač běžel dál.",
                             "Windows has not restarted since then: the program was terminated or crashed, and the computer kept running."));
            if (withEvents && u.Events != null)
            {
                int shown = 0;
                foreach (EventNote n in u.Events)
                {
                    if (shown++ >= 3) break;
                    s.Append("\r\n" + L.T("Windows si zapsal: ", "Windows logged: ") + n.Describe());
                }
                if (u.Events.Count > 3) s.Append("\r\n" + L.T("… a další záznamy, viz protokol.", "… and more records, see the log."));
            }
            if (withEvents && u.LogPath.Length > 0) s.Append("\r\n" + L.T("Protokol toho testu: ", "Log of that test: ") + u.LogPath);
            return s.ToString();
        }

        void UpdateBanner()
        {
            List<string> parts = new List<string>();
            bool bad = false;
            if (Kernels.SelfTestError != null)
            {
                parts.Add("✖  " + Kernels.SelfTestError + L.T(". Procesor počítá špatně už bez zátěže, nebo program tento procesor nepodporuje.", ". The processor computes wrongly even without load, or the program does not support this processor."));
                bad = true;
            }
            if (onBattery)
                parts.Add("⚠  " + L.T("Počítač běží na baterii. Připojte nabíječku: na baterii procesor nejede naplno, takže test je mírnější, a baterie se rychle vybije.",
                                      "The computer is running on battery. Plug in the charger: on battery the processor does not run at full power, so the test is lighter, and the battery drains quickly."));
            if (unfinished != null && !bannerDismissed)
            {
                parts.Add("⚠  " + UnfinishedText(unfinished, true));
                if (unfinished.Rebooted) bad = true;
            }
            lblBanner.Text = string.Join("\r\n\r\n", parts.ToArray());
            bannerPanel.BackColor = bad ? Theme.BannerBadBack : Theme.BannerBack;
            lblBanner.ForeColor = bad ? Theme.BannerBadText : Theme.BannerText;
            btnBannerClose.Visible = unfinished != null && !bannerDismissed;
            bannerPanel.Visible = parts.Count > 0;
        }

        // ------------------------------------------------------------------ nastavení testu

        int SelectedThreads
        {
            get
            {
                int n = SysInfo.Cpus.Length;
                int i = cbThreads.SelectedIndex;
                return i <= 0 ? n : Math.Max(1, n - i);
            }
        }

        CpuLoad SelectedLoad { get { return (CpuLoad)Math.Max(0, cbLoad.SelectedIndex); } }

        /// <summary>Kolik paměti má zůstat volné, aby Windows během testu nepřestal reagovat.</summary>
        static long Reserve()
        {
            long total = SysInfo.VisibleBytes;
            if (total <= 4 * Fmt.GB) return 512 * Fmt.MB;
            return Math.Max(Fmt.GB, Math.Min(4 * Fmt.GB, total / 20));
        }

        /// <summary>Velikost bloku velkých dat pro jedno vlákno testu procesoru.</summary>
        long CpuBigBytes(long available)
        {
            long per = available / 8 / Math.Max(1, SelectedThreads);
            per = Math.Max(4 * Fmt.MB, Math.Min(32 * Fmt.MB, per));
            return per / Fmt.MB * Fmt.MB;
        }

        /// <summary>Přepočítá, kolik paměti lze bezpečně testovat, podle toho, kolik je jí právě volné.</summary>
        void RefreshRamLimits()
        {
            if (running || numRam == null) return;
            Native.MEMORYSTATUSEX m = Native.MemoryStatus();
            availNow = (long)m.ullAvailPhys;
            long usable = (long)Math.Min(m.ullAvailPhys, m.ullAvailPageFile);
            if (!rbRam.Checked && SelectedLoad != CpuLoad.Heat) usable -= SelectedThreads * CpuBigBytes(availNow);
            ramSafeMb = Math.Max(0, usable - Reserve()) / Fmt.MB;
            long hard = Math.Max(0, usable - 256 * Fmt.MB) / Fmt.MB;
            suppressRam = true;
            numRam.Maximum = Math.Max(1, hard);
            if (ramAuto) numRam.Value = Math.Min(numRam.Maximum, ramSafeMb);
            suppressRam = false;
            UpdateRamLabel();
        }

        void UpdateRamLabel()
        {
            long bytes = (long)numRam.Value * Fmt.MB;
            lblRam.Text = "= " + (100.0 * bytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0") + L.T(" % z instalovaných ", " % of the installed ") + Fmt.Mem(SysInfo.InstalledBytes) +
                          L.T("   ·   volných je teď ", "   ·   free right now: ") + Fmt.Mem(availNow);
            if ((long)numRam.Value > ramSafeMb)
            {
                lblReserve.ForeColor = Theme.Warn;
                lblReserve.Text = L.T("Pozor: zůstane volných méně než doporučená rezerva ", "Caution: less than the recommended reserve of ") + Fmt.Mem(Reserve()) +
                                  L.T(". Windows a ostatní programy mohou během testu přestat reagovat.", " will stay free. Windows and other programs may stop responding during the test.");
            }
            else
            {
                lblReserve.ForeColor = Theme.Muted;
                lblReserve.Text = L.T("Rezerva ", "A reserve of ") + Fmt.Mem(Reserve()) +
                                  L.T(" zůstane volná, aby Windows a ostatní programy během testu nepřestaly reagovat. Paměť, kterou právě používají, otestovat nejde.",
                                      " stays free so that Windows and other programs keep responding during the test. Memory they are using right now cannot be tested.");
            }
        }

        void UpdateButtons()
        {
            bool idle = !running;
            bool c = !rbRam.Checked, r = !rbCpu.Checked;
            btnStart.Enabled = idle;
            btnStop.Enabled = running && !stopping;
            rbBoth.Enabled = idle; rbCpu.Enabled = idle; rbRam.Enabled = idle;
            cbDuration.Enabled = idle;
            cbLang.Enabled = idle;
            cbLoad.Enabled = idle && c;
            cbThreads.Enabled = idle && c;
            numRam.Enabled = idle && r;
            btnRamMax.Enabled = idle && r;
            lblLogPath.Text = running && runLogPath.Length > 0
                ? L.T("Protokol tohoto testu se průběžně ukládá do: ", "The log of this test is being saved to: ") + runLogPath
                : L.T("Protokol každého testu se průběžně ukládá do složky: ", "The log of every test is saved as it runs to the folder: ") + RunLog.LogDir;
        }

        void SetStatus(string text, Color color, bool bold)
        {
            Font f = bold ? statusBoldFont : statusFont;
            if (lblStatus.Font != f) lblStatus.Font = f;
            if (lblStatus.ForeColor != color) lblStatus.ForeColor = color;
            if (lblStatus.Text != text) lblStatus.Text = text;
        }

        /// <summary>Stav, když žádný test neběží: verdikt posledního testu, nebo výzva ke spuštění.</summary>
        void ShowIdle()
        {
            progress.Style = ProgressBarStyle.Blocks;
            RunSummary r = summary;
            if (r == null)
            {
                progress.Value = 0;
                SetStatus(L.T("Zvolte, co testovat a jak dlouho, a stiskněte Spustit test.", "Choose what to test and for how long, then press Start test."), Theme.Muted, false);
                lblAdvice.Text = "";
                lblRamStatus.Text = "";
                tileResult.Set(L.T("Výsledek", "Result"), L.T("Připraven", "Ready"), L.T("test ještě neběžel", "no test has run yet"), Theme.Gray, Theme.Muted);
                tileTime.Set(L.T("Čas testu", "Test time"), "—", L.T("test neběží", "no test running"), Theme.Gray, Theme.Muted);
                tileErrors.Set(L.T("Nalezené chyby", "Errors found"), "—", L.T("test ještě neběžel", "no test has run yet"), Theme.Gray, Theme.Muted);
                return;
            }
            int done = r.Limit.Ticks > 0 ? (int)Math.Max(0, Math.Min(1000, 1000.0 * r.Elapsed.Ticks / r.Limit.Ticks)) : 0;
            // Windows ukazatel při zvýšení dotahuje animací, snížení se projeví hned – proto o dílek výš a zpět.
            progress.Maximum = 1001; progress.Value = done + 1; progress.Value = done; progress.Maximum = 1000;
            Color c = r.Color;
            SetStatus(r.Headline, c == Theme.Gray ? Theme.Text : c, true);
            lblAdvice.Text = r.Advice;
            lblRamStatus.Text = RamSummaryLine(r);
            tileResult.Set(L.T("Výsledek", "Result"), r.Word, r.ModeName + ", " + Fmt.Duration(r.Elapsed), c, c == Theme.Gray ? Theme.Text : c);
            tileTime.Set(L.T("Čas testu", "Test time"), Fmt.Duration(r.Elapsed), r.Completed ? L.T("doběhl celý", "ran to the end") : L.T("zastaven dřív", "stopped early"), Theme.Gray, Theme.Text);
            SetErrorsTile(r.CpuErrors, r.RamErrors, r.WheaEvents);
        }

        void SetErrorsTile(long cpuErrors, long ramErrors, int whea)
        {
            long total = cpuErrors + ramErrors + whea;
            Color c = total == 0 ? Theme.Good : (cpuErrors + ramErrors > 0 ? Theme.Bad : Theme.Warn);
            tileErrors.Set(L.T("Nalezené chyby", "Errors found"), total.ToString("N0"),
                L.T("procesor ", "CPU ") + cpuErrors.ToString("N0") + L.T(" · paměť ", " · RAM ") + ramErrors.ToString("N0") + " · WHEA " + whea, c, total == 0 ? Theme.Text : c);
        }

        static string RamSummaryLine(RunSummary r)
        {
            if (!r.UseRam || r.RamBytes == 0) return "";
            return L.T("Test paměti: ", "RAM test: ") + Fmt.Mem(r.RamBytes) + " (" + (100.0 * r.RamBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0") +
                   L.T(" % instalované)   ·   úplných průchodů ", " % of installed)   ·   complete passes ") + r.RamPasses +
                   L.T("   ·   zapsáno a ověřeno ", "   ·   written and verified ") + Fmt.Mem(r.RamSwept) + L.T("   ·   chyb ", "   ·   errors ") + r.RamErrors.ToString("N0");
        }

        // ------------------------------------------------------------------ měření a průběh

        void OnUiTick()
        {
            tick++;
            Sample s = monitor.Latest;
            if (s != null && s.Seq != lastSeq) OnSample(s);

            string note;
            while (notes.TryDequeue(out note)) Log(note);
            if (!modulesLogged && SysInfo.Modules != null)
            {
                modulesLogged = true;
                if (SysInfo.Modules.Length > 0) Log(L.T("Paměťové moduly: ", "Memory modules: ") + SysInfo.Modules);
                UpdateInfo();
            }

            if (tick % 4 == 0) CheckPower();
            if (running) TickRun();
            else if (tick % 8 == 0) RefreshRamLimits();
        }

        /// <summary>Notebooky: sleduje, jestli počítač běží na baterii, a upozorní na to.</summary>
        void CheckPower()
        {
            bool now = Power.OnBattery;
            if (now == onBattery) return;
            onBattery = now;
            UpdateBanner();
            if (!running || stopping) return;
            if (now)
            {
                ranOnBattery = true;
                Log(L.T("⚠  Počítač přešel na baterii", "⚠  The computer switched to battery") + Power.PercentText +
                    L.T(". Na baterii procesor nejede naplno a test ji rychle vybije – připojte nabíječku.", ". On battery the processor does not run at full power and the test drains it quickly – plug in the charger."));
            }
            else Log(L.T("Nabíječka je znovu připojena.", "The charger is connected again."));
        }

        /// <summary>Frekvence procesoru za poslední minutu v procentech nejvyšší naměřené hodnoty (druhá čára grafu).</summary>
        PointF[] FreqPoints()
        {
            if (double.IsNaN(topMhz) || topMhz <= 0) return null;
            List<PointF> pts = new List<PointF>();
            for (int i = 0; i < mhzHist.Count; i++)
                if (!float.IsNaN(mhzHist[i])) pts.Add(new PointF(HistoryLength - mhzHist.Count + i, (float)(100.0 * mhzHist[i] / topMhz)));
            return pts.ToArray();
        }

        /// <summary>
        /// Pozná, když procesor během testu výrazně sníží frekvenci – typicky notebook, který se brání
        /// přehřátí nebo běží na baterii. Není to chyba, ale zátěž je pak menší, proto se to zapisuje.
        /// </summary>
        void TrackFrequency(double mhz)
        {
            if (cpu == null || double.IsNaN(maxMhz) || maxMhz <= 0) return;
            double ratio = mhz / maxMhz;
            if (!freqLow)
            {
                lowCount = ratio < 0.80 ? lowCount + 1 : 0;
                if (lowCount < 3) return;
                freqLow = true; okCount = 0; freqDropEvents++;
                if (freqDropEvents <= 5)
                    Log(L.T("▼  Frekvence procesoru klesla na ", "▼  The processor frequency fell to ") + Fmt.Ghz(mhz) + L.T(", tedy na ", ", that is to ") + (100 * ratio).ToString("0") +
                        L.T(" % nejvyšší hodnoty v tomto testu (", " % of the highest value in this test (") + Fmt.Ghz(maxMhz) +
                        L.T("). Procesor snižuje výkon podle teploty a napájení; u notebooků je to běžné. Není to chyba, jen je zátěž menší.",
                            "). The processor reduces its power according to temperature and power supply; this is common on laptops. It is not an error, the load is just lighter.") +
                        (freqDropEvents == 5 ? L.T(" Další poklesy se už nezapisují.", " Further drops are no longer logged.") : ""));
            }
            else
            {
                okCount = ratio >= 0.90 ? okCount + 1 : 0;
                if (okCount < 3) return;
                freqLow = false; lowCount = 0;
                if (freqDropEvents <= 5) Log(L.T("▲  Frekvence procesoru se vrátila na ", "▲  The processor frequency is back at ") + Fmt.Ghz(mhz) + ".");
            }
        }

        static PointF[] ToPoints(List<float> hist)
        {
            PointF[] pts = new PointF[hist.Count];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(HistoryLength - pts.Length + i, hist[i]);
            return pts;
        }

        void OnSample(Sample s)
        {
            last = s;
            lastSeq = s.Seq;
            if (opt.SimThrottle >= 0 && running && !stopping && runClock.Elapsed.TotalSeconds >= opt.SimThrottle && !double.IsNaN(s.Mhz))
                s.Mhz *= 0.6;       // vývojový přepínač --simthrottle: napodobit procesor, který snížil frekvenci
            if (!double.IsNaN(s.Mhz) && (double.IsNaN(topMhz) || s.Mhz > topMhz)) topMhz = s.Mhz;
            mhzHist.Add(double.IsNaN(s.Mhz) ? float.NaN : (float)s.Mhz);
            while (mhzHist.Count > HistoryLength) mhzHist.RemoveAt(0);
            chCpu.SetPoints2(FreqPoints());
            cpuHist.Add(s.Total);
            ramHist.Add(s.MemPercent);
            while (cpuHist.Count > HistoryLength) cpuHist.RemoveAt(0);
            while (ramHist.Count > HistoryLength) ramHist.RemoveAt(0);
            chCpu.SetPoints(ToPoints(cpuHist));
            chRam.SetPoints(ToPoints(ramHist));
            grid.Push(s.Core);
            ShowSample(s);

            if (running && !stopping)
            {
                sumLoad += s.Total;
                loadSamples++;
                if (!double.IsNaN(s.Mhz) && runClock.Elapsed.TotalSeconds >= 3)     // první sekundy ještě zahrnují dobu před zátěží
                {
                    if (double.IsNaN(minMhz) || s.Mhz < minMhz) minMhz = s.Mhz;
                    if (double.IsNaN(maxMhz) || s.Mhz > maxMhz) maxMhz = s.Mhz;
                    TrackFrequency(s.Mhz);
                }
                if (!double.IsNaN(s.TempC) && (double.IsNaN(maxTemp) || s.TempC > maxTemp)) maxTemp = s.TempC;
            }
        }

        /// <summary>Zobrazí poslední měření v nadpisech grafů a na dlaždicích.</summary>
        void ShowSample(Sample s)
        {
            if (s == null)
            {
                // První měření přijde asi za sekundu po spuštění; do té doby ať dlaždice nejsou prázdné.
                string wait = L.T("měřím…", "measuring…");
                tileCpu.Set(L.T("Vytížení procesoru", "CPU load"), "—", wait, Theme.Accent, Theme.Muted);
                tileRam.Set(L.T("Paměť RAM obsazena", "RAM in use"), "—", wait, Theme.Ram, Theme.Muted);
                tileTemp.Set(L.T("Teplota", "Temperature"), "—", wait, Theme.Gray, Theme.Muted);
                return;
            }
            bool haveMhz = !double.IsNaN(s.Mhz);
            // Během testu procesoru: kolik procent nejvyšší frekvence tohoto testu procesor právě drží.
            int dropPct = 100;
            if (haveMhz && running && cpu != null && !double.IsNaN(maxMhz) && maxMhz > 0) dropPct = (int)Math.Round(100.0 * s.Mhz / maxMhz);
            bool dropped = dropPct < 95;
            bool narrow = chCpu.Width < S(540);     // úzké okno: nadpis grafu bez jmenovité frekvence, aby se vešel
            lblCpuHdr.Text = L.T("Vytížení procesoru: ", "CPU load: ") + s.Total.ToString("0") + " %" +
                             (haveMhz ? L.T("   ·   frekvence ", "   ·   frequency ") + Fmt.Ghz(s.Mhz) +
                                        (dropped ? "  ▼ " + dropPct + (narrow ? L.T(" % maxima", " % of peak") : L.T(" % nejvyšší v tomto testu", " % of the highest in this test"))
                                                 : narrow ? "" : L.T(" (jmenovitá ", " (nominal ") + Fmt.Ghz(SysInfo.NominalMhz) + ")") : "");
            lblCpuHdr.ForeColor = running && freqLow ? Theme.Warn : Theme.Text;
            long used = s.MemTotal - s.MemAvail;
            RamTest rt = ram;
            lblRamHdr.Text = L.T("Paměť RAM: obsazeno ", "RAM: in use ") + s.MemPercent.ToString("0") + " % (" + Fmt.Mem(used) + L.T(" z ", " of ") + Fmt.Mem(s.MemTotal) + ")" +
                             (rt != null ? L.T("   ·   z toho test drží ", "   ·   of which the test holds ") + Fmt.Mem(rt.AllocatedBytes) : "");

            CpuTest ct = cpu;
            tileCpu.Set(L.T("Vytížení procesoru", "CPU load"), s.Total.ToString("0") + " %",
                (haveMhz ? Fmt.Ghz(s.Mhz) : L.T("frekvence neznámá", "frequency unknown")) +
                (dropped ? "  ▼ " + dropPct + L.T(" % maxima", " % of peak") : ct != null ? L.T(" · v testu ", " · testing ") + Fmt.Threads(ct.Cpus.Length) : ""),
                Theme.Accent, Theme.Text);
            tileRam.Set(L.T("Paměť RAM obsazena", "RAM in use"), s.MemPercent.ToString("0") + " %",
                rt != null ? L.T("v testu ", "testing ") + Fmt.Mem(rt.AllocatedBytes) + " (" + (100.0 * rt.AllocatedBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0") + " %)"
                           : L.T("volných ", "free ") + Fmt.Mem(s.MemAvail) + L.T(" z ", " of ") + Fmt.Mem(s.MemTotal),
                Theme.Ram, Theme.Text);
            if (double.IsNaN(s.TempC))
                tileTemp.Set(L.T("Teplota", "Temperature"), "—", L.T("Windows ji neposkytuje", "not provided by Windows"), Theme.Gray, Theme.Muted);
            else
                tileTemp.Set(L.T("Teplota", "Temperature"), s.TempC.ToString("0") + " °C", L.T("tepelná zóna ACPI", "ACPI thermal zone"), Theme.Hot, Theme.Text);
        }

        // ------------------------------------------------------------------ test

        void StartTest(bool automatic)
        {
            if (running) return;
            useCpu = !rbRam.Checked;
            useRam = !rbCpu.Checked;
            if (useRam) RefreshRamLimits();
            long ramBytes = useRam ? (long)numRam.Value * Fmt.MB : 0;
            if (useRam && ramBytes < 16 * Fmt.MB)
            {
                if (!automatic)
                    MessageBox.Show(this, L.T("Na test paměti není dost volné paměti. Zavřete ostatní programy a zkuste to znovu.", "There is not enough free memory for the memory test. Close other programs and try again."),
                        App.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!automatic)
            {
                using (StartConfirmDialog dlg = new StartConfirmDialog(useCpu, useRam, ramBytes, Power.OnBattery, k))
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
            }

            int seconds = durations[Math.Max(0, cbDuration.SelectedIndex)];
            runLimit = TimeSpan.FromSeconds(seconds);
            CpuLoad load = SelectedLoad;
            LogicalCpu[] order = SysInfo.LoadOrder();
            int threads = Math.Min(order.Length, SelectedThreads);
            LogicalCpu[] selected = new LogicalCpu[threads];
            Array.Copy(order, selected, threads);
            Array.Sort(selected, delegate(LogicalCpu a, LogicalCpu b) { return a.Index.CompareTo(b.Index); });
            long bigBytes = CpuBigBytes(availNow);
            ramThreads = opt.RamThreads > 0 ? opt.RamThreads : SysInfo.CoreCount;
            ramThreads = (int)Math.Max(1, Math.Min(Math.Min(ramThreads, 64), ramBytes / (16 * Fmt.MB)));

            summary = null;
            failure = null;
            completed = false; stopping = false;
            injectedSeen = false; cpuLogFull = false; ramLogFull = false; ramAllocLogged = false; cpuNotesLogged = false;
            wheaCount = 0;
            lock (wheaSeen) wheaSeen.Clear();
            sumLoad = 0; loadSamples = 0;
            minMhz = double.NaN; maxMhz = double.NaN; maxTemp = double.NaN;
            freqLow = false; lowCount = 0; okCount = 0; freqDropEvents = 0;
            hadBattery = Power.HasBattery;
            onBattery = Power.OnBattery;
            ranOnBattery = onBattery;
            UpdateBanner();
            lastSwept = 0; lastSweptTime = TimeSpan.Zero; ramSpeed = 0;
            for (int i = 0; i < errorCounts.Length; i++) { errorCounts[i] = 0; testedFlags[i] = false; }

            string mode = useCpu && useRam ? L.T("procesor i paměť", "CPU and RAM") : useCpu ? L.T("procesor", "CPU") : L.T("paměť RAM", "RAM");
            runStarted = DateTime.Now;
            runLog = RunLog.Start(mode, onBattery);
            runLogPath = runLog.LogPath;
            if (txtLog.TextLength > 0) txtLog.AppendText("\r\n");
            if (runLog.Problem == null)
            {
                // Protokol na disku je samostatný soubor, proto do něj patří i údaje o počítači.
                StringBuilder head = new StringBuilder();
                head.AppendLine(App.NameVersion + L.T(" – protokol testu", " – test log"));
                Report.AppendSystem(head);
                runLog.Line(head.ToString().TrimEnd());
            }
            Log("――― " + L.T("Spuštěn test: ", "Test started: ") + mode + ", " + (seconds > 0 ? L.T("doba ", "duration ") + Fmt.Duration(runLimit) : L.T("do zastavení", "until stopped")) +
                "  ·  " + runStarted.ToString(L.DateTimeFormat));
            if (runLog.Problem != null)
                Log(L.T("Pozor: protokol se nepodařilo založit na disku (", "Caution: the log could not be created on disk (") + runLog.Problem +
                    L.T("). Kdyby počítač během testu zamrzl, program to příště nepozná.", "). If the computer freezes during the test, the program will not be able to tell next time."));
            if (hadBattery) Log(L.T("Napájení: ", "Power: ") + Power.Describe() + (onBattery ? L.T(" – na baterii procesor nejede naplno, test je mírnější", " – on battery the processor does not run at full power, the test is lighter") : ""));
            if (opt.SimBattery) Log(L.T("VÝVOJOVÝ PŘEPÍNAČ --simbattery: program se chová, jako by počítač běžel na baterii.", "DEVELOPMENT SWITCH --simbattery: the program behaves as if the computer ran on battery."));
            if (opt.SimThrottle >= 0)
                Log(L.T("VÝVOJOVÝ PŘEPÍNAČ --simthrottle: po ", "DEVELOPMENT SWITCH --simthrottle: after ") + opt.SimThrottle +
                    L.T(" s se naměřená frekvence procesoru uměle sníží na 60 %.", " s the measured processor frequency is artificially lowered to 60 %."));
            if (opt.Inject >= 0)
                Log(L.T("VÝVOJOVÝ PŘEPÍNAČ --inject: po ", "DEVELOPMENT SWITCH --inject: after ") + opt.Inject +
                    L.T(" s bude uměle změněn jeden výsledek výpočtu a jeden bit v paměti, aby se ukázalo, že je test odhalí.", " s one calculation result and one bit in memory will be changed artificially to show that the test detects them."));

            if (useCpu)
            {
                cpu = new CpuTest(selected, load, bigBytes);
                if (opt.Inject >= 0) cpu.InjectAfterMs = opt.Inject * 1000;
                foreach (LogicalCpu c in selected) testedFlags[c.Index] = true;
                Log(L.T("Test procesoru: ", "CPU test: ") + Fmt.Threads(threads) + L.T(" z ", " of ") + order.Length + ", " + RunSummary.LoadName(load) +
                    (Kernels.AvxAvailable ? L.T(", s instrukcemi AVX", ", with AVX instructions") : L.T(", bez AVX (", ", without AVX (") + Kernels.AvxProblem + ")") +
                    (load != CpuLoad.Heat ? L.T(", velká data ", ", large data ") + Fmt.Mem(bigBytes) + L.T(" na vlákno", " per thread") : ""));
            }
            if (useRam)
            {
                ram = new RamTest(ramBytes, ramThreads);
                if (opt.Inject >= 0) ram.InjectAfterMs = opt.Inject * 1000;
                Log(L.T("Test paměti: ", "RAM test: ") + Fmt.Mem(ram.RequestedBytes) + " = " + (100.0 * ram.RequestedBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0") +
                    L.T(" % instalované paměti, ", " % of installed memory, ") + Fmt.Threads(ramThreads) + L.T("; volných bylo ", "; free memory was ") + Fmt.Mem(availNow) +
                    L.T(", rezerva ", ", reserve ") + Fmt.Mem(Reserve()));
            }

            running = true;
            runClock.Restart();
            lastAlive = TimeSpan.Zero;
            nextStatus = TimeSpan.FromSeconds(10);
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED);     // počítač během testu neusne
            if (cpu != null) cpu.Start();
            if (ram != null) ram.Start();
            StartWheaWatch();

            grid.SetState(testedFlags, errorCounts);
            tabs.SelectedIndex = opt.Tab >= 0 && opt.Tab < tabs.TabCount ? opt.Tab : 0;
            progress.Style = seconds > 0 ? ProgressBarStyle.Blocks : ProgressBarStyle.Marquee;
            progress.Value = 0;
            UpdateButtons();
            UpdateRunDisplay(TimeSpan.Zero);
        }

        void StartWheaWatch()
        {
            wheaStop = false;
            Thread t = new Thread(delegate()
            {
                int i = 0;
                while (!wheaStop && !closing)
                {
                    Thread.Sleep(250);
                    if (++i % 40 == 0) PollWhea();
                }
            });
            t.IsBackground = true;
            t.Name = "Sledování WHEA";
            t.Start();
        }

        /// <summary>Hardwarové chyby, které Windows zapsal od začátku testu.</summary>
        void PollWhea()
        {
            DateTime since = runStarted;
            List<EventNote> list = EventWatch.Query(since.AddSeconds(-2), false, true);
            if (list == null) return;
            lock (wheaSeen)
            {
                foreach (EventNote n in list)
                    if (n.Time >= since.AddSeconds(-1) && wheaSeen.Add(n.RecordId)) wheaQueue.Enqueue(n);
            }
        }

        void BeginStop(bool timeUp)
        {
            if (!running || stopping) return;
            stopping = true;
            stopClock.Restart();
            completed = timeUp;
            stopElapsed = timeUp ? runLimit : runClock.Elapsed;
            if (cpu != null) cpu.Stop();
            if (ram != null) ram.Stop();
            wheaStop = true;
            SetStatus(L.T("Zastavuji test a uvolňuji paměť…", "Stopping the test and releasing memory…"), Theme.Muted, false);
            UpdateButtons();
        }

        static string CoreName(LogicalCpu c)
        {
            return c.Name + L.T(" (jádro ", " (core ") + c.Core + ")";
        }

        /// <summary>Převezme nové chyby od testů a zapíše je do protokolu.</summary>
        void DrainErrors()
        {
            CpuTest ct = cpu;
            if (ct != null)
            {
                CpuError e;
                while (ct.NewErrors.TryDequeue(out e))
                {
                    if (e.Injected) injectedSeen = true;
                    string tail = e.Injected ? L.T("  [uměle vložená chyba]", "  [artificially injected error]") : "";
                    if (e.Index >= 0)
                        Log(L.T("✖  CHYBA PROCESORU – ", "✖  CPU ERROR – ") + CoreName(e.Cpu) + L.T(": velká data v paměti – neshod v bloku: ", ": large data in memory – mismatches in the block: ") + e.Count +
                            L.T(", první na pozici ", ", the first at position ") + e.Index + L.T(": správně ", ": expected ") + Fmt.Hex(e.Expected) + L.T(", přečteno ", ", read ") + Fmt.Hex(e.Actual) + tail);
                    else
                        Log(L.T("✖  CHYBA PROCESORU – ", "✖  CPU ERROR – ") + CoreName(e.Cpu) + L.T(": výpočet „", ": the “") + e.Kernel + L.T("“ vyšel špatně – správně ", "” calculation gave a wrong result – expected ") +
                            Fmt.Hex(e.Expected) + L.T(", vyšlo ", ", got ") + Fmt.Hex(e.Actual) + tail);
                }
                bool changed = false;
                for (int i = 0; i < ct.Cpus.Length; i++)
                {
                    int idx = ct.Cpus[i].Index, n = ct.Errors[i];
                    if (errorCounts[idx] != n) { errorCounts[idx] = n; changed = true; }
                    if (n > 50 && !cpuLogFull)
                    {
                        cpuLogFull = true;
                        Log(L.T("   Další chyby téhož vlákna procesoru se už nevypisují, jen počítají.", "   Further errors of the same processor thread are no longer listed, only counted."));
                    }
                }
                if (changed) grid.SetState(testedFlags, errorCounts);
            }

            RamTest rt = ram;
            if (rt != null)
            {
                RamError e;
                while (rt.NewErrors.TryDequeue(out e))
                {
                    if (e.Injected) injectedSeen = true;
                    string again = e.Reread == e.Expected ? L.T("už správná hodnota", "the correct value now")
                                 : e.Reread == e.Actual ? L.T("znovu stejná chyba", "the same error again")
                                 : L.T("jiná hodnota ", "a different value ") + Fmt.Hex(e.Reread);
                    Log(L.T("✖  CHYBA PAMĚTI – adresa ", "✖  RAM ERROR – address ") + Fmt.Hex(e.Address) + L.T(": zapsáno ", ": written ") + Fmt.Hex(e.Expected) + L.T(", přečteno ", ", read ") + Fmt.Hex(e.Actual) +
                        L.T(", liší se bity: ", ", differing bits: ") + Report.BitList(e.Expected ^ e.Actual) + L.T("; vzor „", "; pattern “") + e.Pattern + L.T("“, průchod ", "”, pass ") + e.Pass +
                        L.T(", vlákno ", ", thread ") + e.Thread + L.T("; při druhém čtení ", "; on the second read ") + again +
                        (e.Injected ? L.T("  [uměle vložená chyba]", "  [artificially injected error]") : ""));
                }
                if (rt.ErrorCount > 200 && !ramLogFull)
                {
                    ramLogFull = true;
                    Log(L.T("   Další chyby paměti se už nevypisují, jen počítají.", "   Further memory errors are no longer listed, only counted."));
                }
            }

            EventNote w;
            while (wheaQueue.TryDequeue(out w))
            {
                wheaCount++;
                Log(L.T("⚠  WINDOWS ZAZNAMENAL HARDWAROVOU CHYBU – ", "⚠  WINDOWS LOGGED A HARDWARE ERROR – ") + w.Describe());
            }
        }

        /// <summary>Jednorázové poznámky k rozběhu testů (přidělení paměti, připoutání vláken).</summary>
        void LogRunNotes()
        {
            RamTest rt = ram;
            if (rt != null && !ramAllocLogged && !rt.Allocating)
            {
                ramAllocLogged = true;
                long got = rt.AllocatedBytes, locked = rt.LockedBytes;
                if (got > 0)
                {
                    Log(L.T("Paměť přidělena: ", "Memory allocated: ") + Fmt.Mem(got) + L.T(", z toho zamknuto v RAM ", ", of which locked in RAM ") + Fmt.Mem(locked) +
                        L.T(" (trvalo to ", " (it took ") + runClock.Elapsed.TotalSeconds.ToString("0.0") + " s)");
                    if (got < rt.RequestedBytes)
                        Log(L.T("   Windows přidělil méně paměti, než bylo požadováno", "   Windows provided less memory than requested") + (rt.AllocError != 0 ? " – " + Native.ErrorText(rt.AllocError) : "") + ".");
                    if (locked < got)
                        Log(L.T("   Část paměti se nepodařilo zamknout", "   Part of the memory could not be locked") +
                            (rt.LockError != 0 ? " – " + Native.ErrorText(rt.LockError) : rt.QuotaError != 0 ? " – " + Native.ErrorText(rt.QuotaError) : "") +
                            L.T(". Windows ji může během testu odložit na disk; test pak poběží pomaleji a zatíží i disk.", ". Windows may page it out to disk during the test; the test then runs slower and also loads the disk."));
                }
            }
            CpuTest ct = cpu;
            if (ct != null && !cpuNotesLogged && runClock.ElapsedMilliseconds > 1500)
            {
                cpuNotesLogged = true;
                if (ct.PinFailed)
                    Log(L.T("   Některé vlákno testu se nepodařilo připoutat k jeho procesoru; chybu pak nelze spolehlivě připsat konkrétnímu jádru.", "   A test thread could not be pinned to its processor; an error then cannot be reliably attributed to a specific core."));
                if (ct.BigFailed)
                    Log(L.T("   Na velká data se nepodařilo získat paměť; vlákno počítá jen úlohy s malými daty.", "   Memory for the large data could not be obtained; the thread computes only the small-data tasks."));
            }
        }

        string RunHeadline(TimeSpan elapsed)
        {
            string mode = useCpu && useRam ? L.T("procesor i paměť", "CPU and RAM") : useCpu ? L.T("procesor", "CPU") : L.T("paměť RAM", "RAM");
            return L.T("Běží test (", "Test running (") + mode + "):  " + Fmt.Duration(elapsed) +
                   (runLimit.Ticks > 0 ? L.T(" z ", " of ") + Fmt.Duration(runLimit) : L.T(", do zastavení", ", until stopped"));
        }

        void UpdateRunDisplay(TimeSpan elapsed)
        {
            CpuTest ct = cpu;
            RamTest rt = ram;
            long cpuErrors = ct != null ? ct.TotalErrors : 0, ramErrors = rt != null ? rt.ErrorCount : 0;
            bool bad = cpuErrors + ramErrors > 0;

            if (runLimit.Ticks > 0) progress.Value = (int)Math.Max(0, Math.Min(1000, 1000.0 * elapsed.Ticks / runLimit.Ticks));
            if (!stopping)
            {
                if (bad)
                    SetStatus(RunHeadline(elapsed) + L.T("   ·   ✖ NALEZENY CHYBY – procesor: ", "   ·   ✖ ERRORS FOUND – CPU: ") + cpuErrors.ToString("N0") + L.T(", paměť: ", ", RAM: ") + ramErrors.ToString("N0"), Theme.Bad, true);
                else if (wheaCount > 0)
                    SetStatus(RunHeadline(elapsed) + L.T("   ·   ⚠ Windows zaznamenal hardwarové chyby (WHEA): ", "   ·   ⚠ Windows logged hardware errors (WHEA): ") + wheaCount, Theme.Warn, true);
                else
                    SetStatus(RunHeadline(elapsed) + L.T("   ·   zatím bez chyb", "   ·   no errors so far"), Theme.Text, true);
            }

            if (ct != null)
            {
                string now = ct.BigPhase ? L.T("velká data", "large data") : L.T("největší zahřátí", "maximum heat") + (Kernels.AvxAvailable ? " (AVX)" : "");
                lblAdvice.Text = L.T("Test procesoru: ", "CPU test: ") + Fmt.Threads(ct.Cpus.Length) + L.T(", právě ", ", now ") + now +
                                 L.T("   ·   ověřených výpočtů ", "   ·   verified calculations ") + ct.TotalBlocks.ToString("N0") + L.T("   ·   chyb ", "   ·   errors ") + cpuErrors.ToString("N0");
            }
            else lblAdvice.Text = "";

            if (rt != null)
            {
                string head = L.T("Test paměti: ", "RAM test: ");
                if (rt.Allocating)
                    lblRamStatus.Text = head + L.T("zabírám paměť… ", "taking memory… ") + Fmt.Mem(rt.AllocatedBytes) + L.T(" z ", " of ") + Fmt.Mem(rt.RequestedBytes);
                else
                {
                    long swept = rt.SweptBytes;
                    double dt = (elapsed - lastSweptTime).TotalSeconds;
                    if (dt >= 1.0)
                    {
                        ramSpeed = (swept - lastSwept) / dt;
                        lastSwept = swept;
                        lastSweptTime = elapsed;
                    }
                    lblRamStatus.Text = head + Fmt.Mem(rt.AllocatedBytes) + " (" + (100.0 * rt.AllocatedBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0") +
                                        L.T(" % instalované)   ·   průchod ", " % of installed)   ·   pass ") + (rt.Passes + 1) + L.T(", krok ", ", step ") + rt.CurrentSweep + "/" + RamTest.SweepsPerPass +
                                        ": " + rt.CurrentPattern + L.T("   ·   zapsáno a ověřeno ", "   ·   written and verified ") + Fmt.Mem(swept) +
                                        "   ·   " + (ramSpeed / Fmt.GB).ToString("0.0") + " GB/s" + L.T("   ·   chyb ", "   ·   errors ") + ramErrors.ToString("N0");
                }
            }
            else lblRamStatus.Text = "";

            Color rc = bad ? Theme.Bad : wheaCount > 0 ? Theme.Warn : Theme.Accent;
            tileResult.Set(L.T("Výsledek", "Result"), bad ? L.T("Chyby", "Errors") : L.T("Běží", "Running"),
                bad ? L.T("počítač není stabilní", "the computer is not stable") : wheaCount > 0 ? L.T("Windows hlásí chyby WHEA", "Windows reports WHEA errors") : L.T("zatím bez chyb", "no errors so far"), rc, rc);
            tileTime.Set(L.T("Čas testu", "Test time"), Fmt.Duration(elapsed),
                runLimit.Ticks > 0 ? L.T("zbývá ", "remaining ") + Fmt.Duration(runLimit - elapsed) : L.T("do zastavení", "until stopped"), Theme.Accent, Theme.Text);
            SetErrorsTile(cpuErrors, ramErrors, wheaCount);
        }

        void LogStatus(TimeSpan elapsed)
        {
            StringBuilder s = new StringBuilder();
            s.Append(L.T("Stav po ", "Status after ") + Fmt.Duration(elapsed) + ": ");
            Sample m = last;
            if (m != null)
            {
                s.Append(L.T("vytížení procesoru ", "CPU load ") + m.Total.ToString("0") + " %");
                if (!double.IsNaN(m.Mhz)) s.Append(", " + Fmt.Ghz(m.Mhz));
                s.Append(L.T(", paměť obsazena z ", ", memory in use ") + m.MemPercent.ToString("0") + " %");
                s.Append(double.IsNaN(m.TempC) ? L.T(", teplota není k dispozici", ", temperature not available") : L.T(", teplota ", ", temperature ") + m.TempC.ToString("0.0") + " °C");
            }
            if (cpu != null) s.Append(L.T("; procesor: ověřeno výpočtů ", "; CPU: calculations verified ") + cpu.TotalBlocks.ToString("N0") + L.T(", chyb ", ", errors ") + cpu.TotalErrors.ToString("N0"));
            if (ram != null)
                s.Append(L.T("; paměť: ", "; RAM: ") + (ram.Allocating ? L.T("přiděluje se", "being allocated")
                    : L.T("průchod ", "pass ") + (ram.Passes + 1) + L.T(", krok ", ", step ") + ram.CurrentSweep + "/" + RamTest.SweepsPerPass + L.T(", ověřeno ", ", verified ") + Fmt.Mem(ram.SweptBytes)) +
                    L.T(", chyb ", ", errors ") + ram.ErrorCount.ToString("N0"));
            s.Append("; WHEA " + wheaCount);
            Log(s.ToString());
        }

        void TickRun()
        {
            TimeSpan elapsed = stopping ? stopElapsed : runClock.Elapsed;
            if (!stopping && runLimit.Ticks > 0 && elapsed > runLimit) elapsed = runLimit;
            DrainErrors();
            LogRunNotes();
            if (runLog != null && runClock.Elapsed - lastAlive >= TimeSpan.FromSeconds(2))
            {
                lastAlive = runClock.Elapsed;
                runLog.Alive();
            }
            UpdateRunDisplay(elapsed);

            if (!stopping)
            {
                if (elapsed >= nextStatus)
                {
                    LogStatus(elapsed);
                    nextStatus += TimeSpan.FromSeconds(elapsed.TotalSeconds < 60 ? 10 : 60);
                }
                string fail = cpu != null ? cpu.Failure : null;
                if (fail == null && ram != null) fail = ram.Failure;
                if (fail != null) { failure = fail; BeginStop(false); }
                else if (opt.StopAfter >= 0 && runClock.Elapsed.TotalSeconds >= opt.StopAfter) BeginStop(false);      // vývojový přepínač: totéž co tlačítko Zastavit
                else if (ram != null && !ram.Allocating && ram.AllocatedBytes == 0) BeginStop(false);
                else if (runLimit.Ticks > 0 && runClock.Elapsed >= runLimit) BeginStop(true);
            }
            if (stopping && (cpu == null || cpu.Done) && (ram == null || ram.Done)) Finish();
        }

        void Finish()
        {
            DrainErrors();
            PollWhea();         // Windows zapisuje události se zpožděním – ještě jednou se podívat
            DrainErrors();

            RunSummary r = new RunSummary();
            r.UseCpu = useCpu; r.UseRam = useRam;
            r.Started = runStarted;
            r.Elapsed = stopElapsed;
            r.Limit = runLimit;
            r.Completed = completed;
            r.Injected = injectedSeen;
            r.Failure = failure;
            r.WheaEvents = wheaCount;
            r.LogPath = runLogPath;
            r.AvgLoad = loadSamples > 0 ? (float)(sumLoad / loadSamples) : 0f;
            r.MinMhz = minMhz; r.MaxMhz = maxMhz; r.MaxTemp = maxTemp;
            r.HasBattery = hadBattery; r.OnBattery = ranOnBattery;
            if (cpu != null)
            {
                r.CpuThreads = cpu.Cpus.Length;
                r.Load = cpu.Load;
                r.Avx = Kernels.AvxAvailable;
                r.CpuBlocks = cpu.TotalBlocks;
                r.CpuErrors = cpu.TotalErrors;
                List<string> badCpus = new List<string>();
                for (int i = 0; i < cpu.Cpus.Length; i++)
                    if (cpu.Errors[i] > 0) badCpus.Add(CoreName(cpu.Cpus[i]) + ": " + cpu.Errors[i]);
                r.BadCpus = string.Join(", ", badCpus.ToArray());
            }
            if (ram != null)
            {
                r.RamThreads = ram.ThreadCount;
                r.RamBytes = ram.AllocatedBytes;
                r.RamLocked = ram.LockedBytes;
                r.RamSwept = ram.SweptBytes;
                r.RamErrors = ram.ErrorCount;
                r.RamPasses = ram.Passes;
                r.RamBadBits = ram.BadBits;
                r.RamAllocError = ram.AllocError;
            }
            summary = r;

            Log(L.T("Test skončil. ", "The test has ended. ") + r.Headline);
            if (r.UseCpu)
                Log(L.T("   Procesor: ověřených výpočtů ", "   CPU: calculations verified ") + r.CpuBlocks.ToString("N0") + L.T(", chyb ", ", errors ") + r.CpuErrors.ToString("N0") +
                    (r.BadCpus.Length > 0 ? L.T(" – chybující vlákna: ", " – failing threads: ") + r.BadCpus : ""));
            if (r.UseRam && r.RamBytes > 0)
                Log(L.T("   Paměť: testováno ", "   RAM: tested ") + Fmt.Mem(r.RamBytes) + L.T(", úplných průchodů ", ", complete passes ") + r.RamPasses + L.T(", zapsáno a ověřeno ", ", written and verified ") + Fmt.Mem(r.RamSwept) +
                    L.T(", chyb ", ", errors ") + r.RamErrors.ToString("N0") + (r.RamErrors > 0 ? L.T(" – lišící se bity: ", " – differing bits: ") + Report.BitList(r.RamBadBits) : ""));
            Log(L.T("   Vytížení procesoru průměrně ", "   Average CPU load ") + r.AvgLoad.ToString("0") + " %" +
                (!double.IsNaN(r.MaxMhz) ? L.T(", frekvence ", ", frequency ") + Fmt.Ghz(r.MinMhz) + " – " + Fmt.Ghz(r.MaxMhz) : "") +
                (r.FreqDropped ? L.T(" (pokles na ", " (fell to ") + r.FreqPercent + L.T(" % nejvyšší hodnoty)", " % of the highest value)") : "") +
                (double.IsNaN(r.MaxTemp) ? L.T(", teplotu Windows neposkytuje", ", temperature not provided by Windows") : L.T(", teplota nejvýše ", ", temperature at most ") + r.MaxTemp.ToString("0.0") + " °C") +
                L.T(", události WHEA: ", ", WHEA events: ") + r.WheaEvents);
            Log("   " + r.Advice);
            if (opt.StopAfter >= 0)
                Log(L.T("VÝVOJOVÝ PŘEPÍNAČ --stopafter: od pokynu Zastavit do konce testu a uvolnění paměti uplynulo ", "DEVELOPMENT SWITCH --stopafter: from the Stop command to the end of the test and release of memory it took ") + stopClock.ElapsedMilliseconds + " ms");

            if (runLog != null) runLog.Finish();     // řádné ukončení: značka „test běží“ se smaže
            runLog = null;
            running = false; stopping = false;
            freqLow = false;
            cpu = null; ram = null;
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
            for (int i = 0; i < testedFlags.Length; i++) testedFlags[i] = false;
            grid.SetState(testedFlags, errorCounts);
            UpdateButtons();
            RefreshRamLimits();
            ShowIdle();
            ShowSample(last);

            if (opt.DoneShot != null)
            {
                // Vývojová pomůcka: po dokončení uložit snímek okna a zprávu.
                Refresh();
                SaveShot(opt.DoneShot);
                try { File.WriteAllText(opt.DoneShot + ".txt", Report.Build(summary, txtLog.Text), new UTF8Encoding(true)); }
                catch (Exception) { }
            }
            if (opt.ExitWhenDone) { forceClose = true; Close(); }
        }

        // ------------------------------------------------------------------ zpráva, zavření, vývojové pomůcky

        void SaveShot(string path)
        {
            try
            {
                using (Bitmap bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(path, ImageFormat.Png);
                }
            }
            catch (Exception) { }
        }

        void OpenLogFolder()
        {
            try
            {
                Directory.CreateDirectory(RunLog.LogDir);
                Process.Start("explorer.exe", "\"" + RunLog.LogDir + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, L.T("Složku se nepodařilo otevřít: ", "The folder could not be opened: ") + ex.Message, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void SaveReport()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = L.T("Textový soubor (*.txt)|*.txt", "Text file (*.txt)|*.txt");
                dlg.FileName = App.Name + " - " + DateTime.Now.ToString("yyyy-MM-dd HH-mm") + ".txt";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dlg.FileName, Report.Build(summary, txtLog.Text), new UTF8Encoding(true));
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, L.T("Zprávu se nepodařilo uložit: ", "The report could not be saved: ") + ex.Message, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (running && !forceClose && e.CloseReason == CloseReason.UserClosing)      // při vypínání Windows se neptat, jen řádně skončit
            {
                DialogResult dr = MessageBox.Show(this, L.T("Probíhá test. Opravdu jej chcete ukončit a zavřít program?", "A test is running. Do you really want to stop it and close the program?"),
                    App.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (dr != DialogResult.Yes) { e.Cancel = true; return; }
            }
            if (running)
            {
                // Řádné ukončení: zastavit vlákna, uvolnit paměť a smazat značku „test běží“.
                BeginStop(false);
                Stopwatch wait = Stopwatch.StartNew();
                while (wait.ElapsedMilliseconds < 5000 && !((cpu == null || cpu.Done) && (ram == null || ram.Done))) Thread.Sleep(20);
                opt.DoneShot = null;
                opt.ExitWhenDone = false;
                Log(e.CloseReason == CloseReason.WindowsShutDown
                    ? L.T("Windows se vypíná nebo odhlašuje uživatele – test byl ukončen.", "Windows is shutting down or signing the user out – the test was ended.")
                    : L.T("Program byl zavřen během testu.", "The program was closed during the test."));
                Finish();
            }
            closing = true;
            uiTimer.Stop();
            monitor.Stop();
        }

        /// <summary>
        /// Přepnutí jazyka: okno se zavře a hned otevře znovu v novém jazyce. Výsledek posledního testu,
        /// protokol i nastavení se předají dál, takže se o ně nepřijde.
        /// </summary>
        void ChangeLanguage(bool czech)
        {
            if (czech == L.Czech || running) return;
            L.Set(czech);
            L.Save();
            SessionState st = new SessionState();
            st.Log = txtLog.Text;
            st.Summary = summary;
            st.Unfinished = unfinished;
            st.BannerDismissed = bannerDismissed;
            st.WindowState = WindowState;
            st.Bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            st.Tab = tabs.SelectedIndex;
            st.Mode = rbBoth.Checked ? 0 : rbCpu.Checked ? 1 : 2;
            st.Duration = cbDuration.SelectedIndex;
            st.Load = cbLoad.SelectedIndex;
            st.Threads = cbThreads.SelectedIndex;
            st.RamAuto = ramAuto;
            st.RamMb = numRam.Value;
            st.ErrorCounts = errorCounts;
            st.ModulesLogged = modulesLogged;
            RestartState = st;
            forceClose = true;
            Close();
        }

        void Restore(SessionState st)
        {
            txtLog.Text = st.Log ?? "";
            txtLog.SelectionStart = txtLog.TextLength;
            summary = st.Summary;
            unfinished = st.Unfinished;
            bannerDismissed = st.BannerDismissed;
            modulesLogged = st.ModulesLogged;
            if (st.Tab >= 0 && st.Tab < tabs.TabCount) tabs.SelectedIndex = st.Tab;
            if (st.Mode == 1) rbCpu.Checked = true; else if (st.Mode == 2) rbRam.Checked = true; else rbBoth.Checked = true;
            if (st.Duration >= 0 && st.Duration < cbDuration.Items.Count) cbDuration.SelectedIndex = st.Duration;
            if (st.Load >= 0 && st.Load < cbLoad.Items.Count) cbLoad.SelectedIndex = st.Load;
            if (st.Threads >= 0 && st.Threads < cbThreads.Items.Count) cbThreads.SelectedIndex = st.Threads;
            ramAuto = st.RamAuto;
            if (!ramAuto)
            {
                suppressRam = true;
                numRam.Value = Math.Max(numRam.Minimum, Math.Min(numRam.Maximum, st.RamMb));
                suppressRam = false;
            }
            if (st.ErrorCounts != null && st.ErrorCounts.Length == errorCounts.Length)
            {
                errorCounts = st.ErrorCounts;
                grid.SetState(testedFlags, errorCounts);
            }
        }

        /// <summary>Vývojové přepínače, které předvolí nastavení testu.</summary>
        void ApplyOptions(bool first)
        {
            if (!first) return;
            int n = SysInfo.Cpus.Length;
            if (opt.Threads > 0 && opt.Threads < n) cbThreads.SelectedIndex = n - opt.Threads;
            if (opt.CpuLoad != null)
            {
                string l = opt.CpuLoad.ToLowerInvariant();
                cbLoad.SelectedIndex = l == "heat" ? 1 : l == "big" ? 2 : 0;
            }
            if (opt.Seconds > 0) cbDuration.SelectedIndex = durations.IndexOf(opt.Seconds);
            if (opt.Mb > 0)
            {
                suppressRam = true;
                numRam.Value = Math.Max(numRam.Minimum, Math.Min(numRam.Maximum, opt.Mb));
                suppressRam = false;
                ramAuto = false;
            }
            if (opt.AutoStart != null)
            {
                string a = opt.AutoStart.ToLowerInvariant();
                if (a == "cpu") rbCpu.Checked = true; else if (a == "ram") rbRam.Checked = true; else rbBoth.Checked = true;
            }
        }

        void StartAutomation()
        {
            if (opt.Tab >= 0 && opt.Tab < tabs.TabCount) tabs.SelectedIndex = opt.Tab;
            if (opt.DialogShot != null)
            {
                // Vývojová pomůcka: snímek upozornění před spuštěním testu.
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 600;
                t.Tick += delegate
                {
                    t.Stop();
                    using (StartConfirmDialog dlg = new StartConfirmDialog(true, true, (long)numRam.Value * Fmt.MB, Power.OnBattery, k))
                    {
                        dlg.StartPosition = FormStartPosition.Manual;
                        dlg.Location = new Point(Left + S(100), Top + S(100));
                        dlg.Show(this);
                        dlg.Refresh();
                        try
                        {
                            using (Bitmap bmp = new Bitmap(dlg.Width, dlg.Height))
                            {
                                dlg.DrawToBitmap(bmp, new Rectangle(0, 0, dlg.Width, dlg.Height));
                                bmp.Save(opt.DialogShot, ImageFormat.Png);
                            }
                        }
                        catch (Exception) { }
                    }
                    forceClose = true;
                    Close();
                };
                t.Start();
                return;
            }
            if (opt.AutoStart != null)
            {
                string auto = opt.AutoStart;
                opt.AutoStart = null;       // automatické spuštění se po přepnutí jazyka neopakuje
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 700;
                t.Tick += delegate
                {
                    t.Stop();
                    StartTest(true);
                    if (!running && opt.ExitWhenDone) { forceClose = true; Close(); }
                };
                t.Start();
            }
            if (opt.Shot != null)
            {
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = Math.Max(500, opt.ShotDelayMs);
                t.Tick += delegate
                {
                    t.Stop();
                    if (opt.SwitchLang)
                    {
                        // Vývojová pomůcka: místo snímku přepnout jazyk; snímek pořídí až znovu otevřené okno.
                        opt.SwitchLang = false;
                        ChangeLanguage(!L.Czech);
                        return;
                    }
                    Refresh();
                    SaveShot(opt.Shot);
                    try { File.WriteAllText(opt.Shot + ".txt", txtLog.Text, new UTF8Encoding(true)); }
                    catch (Exception) { }
                    if (opt.ExitAfterShot) { forceClose = true; Close(); }
                };
                t.Start();
            }
        }
    }

    /// <summary>Co se přenáší do znovu otevřeného okna při přepnutí jazyka.</summary>
    internal sealed class SessionState
    {
        public string Log;
        public RunSummary Summary;
        public UnfinishedRun Unfinished;
        public bool BannerDismissed, RamAuto, ModulesLogged;
        public Rectangle Bounds;
        public FormWindowState WindowState;
        public int Tab, Mode, Duration, Load, Threads;
        public decimal RamMb;
        public int[] ErrorCounts;
    }
}
