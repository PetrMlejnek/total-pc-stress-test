using System;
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
        CheckBox chkStopOnError;
        FlowLayoutPanel barFlow, cpuFlow, ramFlow;  // řádky s ovládáním; v úzkém okně nebo s delšími texty se zalomí
        Label lblWhat, lblDur;
        int barFullWidth = -1;
        bool barNarrow, avxShown = true;
        Button btnStart, btnStop, btnReport, btnLogs, btnRamMax, btnBannerClose;
        ThemedButton btnTheme;              // přepínač vzhledu: světlý, tmavý, nebo podle Windows
        NumericUpDown numRam;
        Label lblInfo, lblBanner, lblCpuHdr, lblRamHdr, lblAvx, lblRam, lblReserve, lblStatus, lblAdvice, lblCores, lblRamStatus, lblLogPath;
        TableLayoutPanel bannerPanel, rootTable, chartsTable, testTable;
        int compactLevel = -1;              // 0 = plné rozložení, 1 = nižší grafy, 2 = bez velkých grafů (malé obrazovky notebooků)
        Tile tileResult, tileTime, tileErrors, tileCpu, tileRam, tileTemp;
        ChartControl chCpu, chRam;
        CoreGridControl grid;
        ThemedProgress progress;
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
        bool freqNoteLogged;                // v tomto testu už je zapsáno, odkud se bere frekvence procesoru (během testu se okno znovu nestaví)
        readonly SafeQueue<string> notes = new SafeQueue<string>();

        // nastavení testu paměti
        bool ramAuto = true, suppressRam;
        long ramSafeMb, availNow;
        const long RamPiece = 64 * Fmt.MB;              // po takových kusech si test paměti paměť přiděluje
        long addressRoom = long.MaxValue, addressTotal; // 32bitový proces: místo v adresním prostoru programu
        bool addressLimited;

        // běžící test
        bool running, stopping, completed, forceClose;
        bool stopOnError, stoppedOnError, errorLogged;   // volba „Zastavit při první chybě“ a jestli kvůli ní test skončil
        volatile bool closing;
        bool useCpu, useRam;
        DateTime runStarted, runStartedUtc;
        long awakeStart = -1, sleptMs, lastBias;            // spánek počítače během testu (do času testu se nepočítá)
        int wheaRun;                                        // pořadí testu: vlákno sledování WHEA staršího testu podle něj pozná, že má skončit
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
        readonly SafeQueue<EventNote> wheaQueue = new SafeQueue<EventNote>();
        // teplo a škrcení procesoru během testu (poznámky k výsledku, nikdy chyba)
        readonly HashSet<long> fwSeen = new HashSet<long>();
        readonly SafeQueue<EventNote> fwQueue = new SafeQueue<EventNote>();
        double minLimit;                    // nejnižší limit výkonu procesoru, který Windows během testu hlásil
        int limitSeconds, limitNotes, fwLimitCount;
        bool limitLow, hotLogged, simNoted;
        volatile bool wheaStop;
        double sumLoad, minMhz, maxMhz, maxTemp, minTemp;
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
            // Měřítko zobrazení se zjišťuje z obrazovky, ne z okna: CreateGraphics by okno vytvořilo už teď,
            // dřív než má velikost a umístění, a Windows by ho pak neotevřely uprostřed obrazovky.
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f * Theme.Zoom;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Theme.DarkTitleBar(this);
            Theme.Style(tip);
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
                ApplyNarrow();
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
                ProbeAddressSpace();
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
            // Úklid až ve chvíli, kdy se okno opravdu zavřelo: vypínání Windows může někdo zrušit
            // a okno pak zůstává otevřené – nesmí z něj zbýt mrtvá skořápka bez měření a časovače.
            FormClosed += delegate
            {
                closing = true;
                uiTimer.Stop();
                monitor.Stop();
            };
            Program.CrashNote = delegate(string text) { WriteNow(DateTime.Now, text); };
            Resize += delegate { ApplyCompact(); ApplyNarrow(); };
        }

        /// <summary>
        /// Když se horní řádek do okna nevejde (obrazovka široká 1024 bodů se zvětšeným zobrazením), schová
        /// popisky „Co testovat“ a „Doba testu“. Jinak by výběr jazyka překryl tlačítka Spustit a Zastavit.
        /// </summary>
        void ApplyNarrow()
        {
            if (barFlow == null || WindowState == FormWindowState.Minimized) return;
            // Poznámka o AVX na konci řádku s nastavením procesoru: kdyby se nevešla celá, schová se (je i v protokolu).
            if (lblAvx != null && lblAvx.Parent != null)
            {
                bool fits = FlowNeed(cpuFlow) <= cpuFlow.ClientSize.Width;
                if (avxShown != fits) { avxShown = fits; lblAvx.Visible = fits; }
            }
            if (barFullWidth < 0) barFullWidth = FlowNeed(barFlow);      // potřebná šířka i s popisky; měří se jednou, dokud jsou vidět
            bool narrow = barFlow.ClientSize.Width < barFullWidth;
            if (narrow == barNarrow) return;
            barNarrow = narrow;
            barFlow.SuspendLayout();
            lblWhat.Visible = !narrow;
            lblDur.Visible = !narrow;
            barFlow.ResumeLayout();
        }

        /// <summary>Šířka, kterou by obsah řádku potřeboval, kdyby se neměl zalomit (i s právě schovanými prvky).</summary>
        static int FlowNeed(FlowLayoutPanel f)
        {
            int need = f.Padding.Horizontal;
            foreach (Control c in f.Controls) need += c.PreferredSize.Width + c.Margin.Horizontal;
            return need;
        }

        /// <summary>
        /// Řádek s ovládáním, jehož obsah se zalomil (úzké okno, delší texty v jiném jazyce), dostane potřebnou výšku.
        /// </summary>
        void FitFlowRow(TableLayoutPanel table, int row, FlowLayoutPanel f, int min)
        {
            if (table == null || f == null || f.Width <= 0) return;
            int h = Math.Max(min, f.GetPreferredSize(new Size(f.Width, 0)).Height);
            if ((int)table.RowStyles[row].Height != h) table.RowStyles[row].Height = h;
        }

        /// <summary>Prvky zalamovaného řádku dostanou svislý okraj, aby se řádky pod sebou nedotýkaly.</summary>
        void SpaceRows(FlowLayoutPanel f)
        {
            foreach (Control c in f.Controls) c.Margin = new Padding(c.Margin.Left, S(2), c.Margin.Right, S(2));
        }

        /// <summary>Rozbalovací seznam široký podle nejdelší položky (v jiných jazycích bývají delší), nejméně min bodů.</summary>
        void FitCombo(ComboBox c, int min)
        {
            int w = 0;
            // Písmo okna, ne c.Font: dokud prvek není v okně, hlásí výchozí písmo Windows Forms a šířka by nevyšla.
            foreach (object item in c.Items) w = Math.Max(w, TextRenderer.MeasureText(item.ToString(), Font).Width);
            c.Width = Math.Max(S(min), w + SystemInformation.VerticalScrollBarWidth + S(8));
        }

        /// <summary>Ukáže první znění, které se do popisku vejde celé; když žádné, poslední (nejkratší).</summary>
        static void SetFitting(Label l, params string[] variants)
        {
            string text = variants[variants.Length - 1];
            foreach (string v in variants)
            {
                if (TextRenderer.MeasureText(v, l.Font).Width > l.Width) continue;
                text = v;
                break;
            }
            if (l.Text != text) l.Text = text;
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
            lblCores.Visible = level == 0;          // řádek má výšku podle obsahu, schovaný popisek žádné místo nezabere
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

        /// <summary>Text, který se podle šířky okna zalomí na víc řádků; řádek tabulky (AutoSize) roste s ním.</summary>
        Label NewWrap(Color color, int minHeight, ContentAlignment align)
        {
            Label l = new Label();
            l.AutoSize = true;
            l.Dock = DockStyle.Fill;
            l.TextAlign = align;
            l.ForeColor = color;
            l.Margin = Padding.Empty;
            l.MinimumSize = new Size(0, S(minHeight));
            return l;
        }

        /// <summary>Jeden řádek textu; co se nevejde, skončí výpustkou (cesty k souborům, patička).</summary>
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
            Button b = new ThemedButton();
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
            RadioButton r = new ThemedRadio();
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
            ComboBox c = new ThemedCombo();
            if (Theme.Dark) c.ItemHeight = Font.Height + S(2);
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
            // Ovládání je v řádku, který se umí zalomit: v jiných jazycích bývají popisky delší a v úzkém okně
            // by jinak výběr jazyka překryl tlačítka. Výběr jazyka zůstává vpravo nahoře.
            TableLayoutPanel bar = NewTable(3, 1);
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            barFlow = NewFlow();
            barFlow.WrapContents = true;
            barFlow.Padding = new Padding(0, S(3), 0, 0);
            barFlow.Layout += delegate { FitFlowRow(rootTable, 0, barFlow, S(38)); };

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
                // Lehká zátěž má smysl jen bez testu paměti: ten by zatížil všechna jádra a zátěž by lehká nebyla.
                if (sender == rbBoth && cbLoad != null && SelectedLoad == CpuLoad.Light) cbLoad.SelectedIndex = 0;
                ProbeAddressSpace();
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
            FitCombo(cbDuration, 118);
            cbDuration.SelectedIndex = 2;

            btnStart = NewButton(L.T("►  Spustit test", "►  Start test"));      // znak, který má písmo Segoe UI i ve Windows 7
            btnStart.Font = Theme.NewFont("Segoe UI Semibold", 9f);
            btnStart.Click += delegate { StartTest(false); };
            btnStop = NewButton(L.T("■  Zastavit", "■  Stop"));
            btnStop.Click += delegate { BeginStop(false); };

            cbLang = new ThemedCombo();
            if (Theme.Dark) cbLang.ItemHeight = Font.Height + S(2);
            foreach (Language lang in L.Languages)
            {
                cbLang.Items.Add(lang.Name);        // názvy jazyků se nepřekládají
                if (lang.Code == L.Code) cbLang.SelectedIndex = cbLang.Items.Count - 1;
            }
            FitCombo(cbLang, 104);          // i nejdelší název jazyka je vidět celý
            cbLang.MaxDropDownItems = 20;
            cbLang.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            cbLang.Margin = new Padding(S(8), S(7), 0, 0);
            cbLang.SelectedIndexChanged += delegate
            {
                int i = cbLang.SelectedIndex;
                if (i >= 0 && i < L.Languages.Count) ChangeLanguage(L.Languages[i].Code);
            };

            lblWhat = NewLabel(L.T("Co testovat:", "What to test:"));
            lblDur = NewLabel(L.T("Doba testu:", "Duration:"));
            foreach (Control c in new Control[] { lblWhat, modes, lblDur, cbDuration, btnStart, btnStop }) barFlow.Controls.Add(c);
            SpaceRows(barFlow);
            // Přepínač vzhledu: světlý, tmavý, nebo podle nastavení Windows. Malé tlačítko se značkou vedle výběru jazyka.
            btnTheme = new ThemedButton();
            btnTheme.HalfCircle = true;
            btnTheme.UseVisualStyleBackColor = true;
            btnTheme.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnTheme.Margin = new Padding(S(6), S(7), 0, 0);
            btnTheme.Size = new Size(cbLang.Height + S(2), cbLang.Height);
            cbLang.SizeChanged += delegate { btnTheme.Size = new Size(cbLang.Height + S(2), cbLang.Height); };
            btnTheme.AccessibleName = L.T("Vzhled okna: světlý, tmavý nebo podle systému", "Window appearance: light, dark, or the same as the system");
            tip.SetToolTip(btnTheme, btnTheme.AccessibleName);
            btnTheme.Click += delegate { ShowThemeMenu(); };
            bar.Controls.Add(barFlow, 0, 0);
            bar.Controls.Add(cbLang, 1, 0);
            bar.Controls.Add(btnTheme, 2, 0);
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
            tabs = new ThemedTabs();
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
            if (Theme.Dark) about.ForeColor = Theme.Text;
            Theme.DarkScrollBars(about);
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
            version.Tag = MayShorten;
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

        /// <summary>Značka prvku, jehož text se smí zkrátit výpustkou (cesta k souboru, patička): kontrola rozvržení ho přeskočí.</summary>
        const string MayShorten = "may-shorten";

        /// <summary>
        /// Jen pro zkoušky (--shot, --doneshot): projde viditelné prvky okna a vypíše ty, jejichž text se nevešel celý
        /// nebo které přečnívají přes okraj. Hlídá překlady a úzká okna; první řádek končí slovem FITS, nebo DOES NOT FIT.
        /// </summary>
        string FitReport()
        {
            List<string> problems = new List<string>();
            int count = 0;
            CheckFit(this, problems, ref count);
            // Dlaždice ukazují podle stavu různé texty. Zkouší se všechny najednou, každý na své dlaždici, aby se
            // kvůli každému jazyku nemusel navozovat každý stav (chyby WHEA, teplota, zastavený test…). U řádků,
            // které mají kratší znění z čísel, se zkouší to nejkratší, které obsahuje překládaný text.
            string none = L.T("test ještě neběžel", "no test has run yet"), wait = L.T("měřím…", "measuring…");
            CheckTile(problems, ref count, tileResult, L.T("Výsledek", "Result"),
                new string[] { L.T("Připraven", "Ready"), L.T("Běží", "Running"), L.T("Chyby", "Errors"), L.T("Selhal", "Failed"),
                               L.T("Pozor", "Caution"), L.T("Bez chyb", "No errors"), L.T("Zastaveno", "Stopped") },
                new string[] { none, L.T("počítač není stabilní", "the computer is not stable"), L.T("Windows hlásí chyby WHEA", "Windows reports WHEA errors"),
                               L.T("zatím bez chyb", "no errors so far"), L.T("procesor i paměť", "CPU and RAM"), L.T("procesor", "CPU"), L.T("paměť RAM", "RAM") });
            CheckTile(problems, ref count, tileTime, L.T("Čas testu", "Test time"), null,
                new string[] { L.T("test neběží", "no test running"), L.T("doběhl celý", "ran to the end"), L.T("zastaven dřív", "stopped early"),
                               L.T("do zastavení", "until stopped"), string.Format(L.T("zbývá {0}", "remaining {0}"), Fmt.Duration(TimeSpan.FromSeconds(359999))) });
            CheckTile(problems, ref count, tileErrors, L.T("Nalezené chyby", "Errors found"), null, new string[] { none });
            CheckTile(problems, ref count, tileCpu, L.T("Vytížení procesoru", "CPU load"), null,
                new string[] { wait, L.T("frekvence neznámá", "frequency unknown"), Fmt.Ghz(4650) + " · " + Fmt.Threads(128) });
            CheckTile(problems, ref count, tileRam, L.T("Paměť RAM obsazena", "RAM in use"), null, new string[] { wait });
            CheckTile(problems, ref count, tileTemp, L.T("Teplota", "Temperature"), null,
                new string[] { wait, L.T("Windows ji neposkytují", "not provided by Windows"), L.T("tepelná zóna ACPI", "ACPI thermal zone") });
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("language " + L.Code + ", window " + Width + "x" + Height + ", tab " + tabs.SelectedIndex + ", checked " + count + " controls: " +
                          (problems.Count == 0 ? "FITS" : "DOES NOT FIT (" + problems.Count + ")"));
            foreach (string p in problems) sb.AppendLine("  " + p);
            return sb.ToString();
        }

        static void CheckTile(List<string> problems, ref int count, Tile tile, string title, string[] values, string[] lines)
        {
            string[][] texts = { new string[] { title }, values ?? new string[0], lines };
            for (int kind = 0; kind < texts.Length; kind++)
            {
                foreach (string text in texts[kind])
                {
                    count++;
                    if (!tile.Holds(kind, text))
                        problems.Add("Tile " + (kind == 0 ? "title" : kind == 1 ? "value" : "line") + " \"" + text + "\" would be cut (tile width " + tile.Width + ")");
                }
            }
        }

        static void CheckFit(Control parent, List<string> problems, ref int count)
        {
            foreach (Control c in parent.Controls)
            {
                if (!c.Visible || c.Width <= 0 || c.Height <= 0) continue;
                count++;
                string what = c.GetType().Name + " \"" + (c.Text.Length > 70 ? c.Text.Substring(0, 70) + "…" : c.Text) + "\"";
                // přečnívá přes okraj rodiče: část by nebyla vidět
                if (!(parent is TabControl) && (c.Right > parent.ClientSize.Width + 1 || c.Bottom > parent.ClientSize.Height + 1 || c.Left < -1 || c.Top < -1))
                    problems.Add(what + " reaches outside its parent: " + c.Bounds + " in " + parent.ClientSize);
                Tile tile = c as Tile;
                ComboBox combo = c as ComboBox;
                Label label = c as Label;
                if (tile != null)
                {
                    string p = tile.FitProblem();
                    if (p.Length > 0) problems.Add(p);
                }
                else if (combo != null)
                {
                    foreach (object item in combo.Items)
                    {
                        // v tmavém vzhledu kreslí zavřený seznam program a text má o okraje kresby méně místa
                        int room = combo.Width - SystemInformation.VerticalScrollBarWidth - (Theme.Dark ? ThemedCombo.Inset : 0);
                        if (TextRenderer.MeasureText(item.ToString(), combo.Font).Width <= room) continue;
                        problems.Add("ComboBox item \"" + item + "\" is wider than the box (" + combo.Width + ")");
                        break;
                    }
                }
                else if (label != null && !label.AutoSize)
                {
                    int need = TextRenderer.MeasureText(c.Text, c.Font).Width;
                    if (c.Text.Length > 0 && need > c.Width && c.Tag as string != MayShorten) problems.Add(what + " is cut: needs width " + need + ", has " + c.Width);
                }
                else if (c is ThemedButton && ((ThemedButton)c).HalfCircle) { }      // přepínač vzhledu: jen značka, žádný text
                else if (label != null || c is ButtonBase)
                {
                    // text, který se smí zalomit, se měří při skutečné šířce; tlačítka a volby bez omezení
                    Size need = c.GetPreferredSize(label != null && label.Dock == DockStyle.Fill ? new Size(c.Width, 0) : Size.Empty);
                    if (need.Width > c.Width + 1 || need.Height > c.Height + 1) problems.Add(what + " is cut: needs " + need.Width + "x" + need.Height + ", has " + c.Width + "x" + c.Height);
                }
                if (c.HasChildren && !(c is UpDownBase) && combo == null) CheckFit(c, problems, ref count);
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
            // Řádky s textem mají výšku podle obsahu: v užším okně nebo v jazyce s delšími slovy se text zalomí,
            // místo aby skončil třemi tečkami. Místo si berou od grafů jednotlivých vláken.
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(32)));        // zátěž procesoru (výšku hlídá FitFlowRow)
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(32)));        // testovaná paměť (výšku hlídá FitFlowRow)
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));               // rezerva paměti
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(18)));        // ukazatel průběhu
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));               // stav a verdikt
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));               // rada k výsledku, průběh testu procesoru
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));               // popisek grafů vláken
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));          // grafy vláken
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));               // průběh testu paměti
            testTable = t;
            page.Controls.Add(t);

            // nastavení testu procesoru
            FlowLayoutPanel cpuRow = cpuFlow = NewFlow();
            cpuRow.WrapContents = true;
            cpuRow.Layout += delegate { FitFlowRow(testTable, 0, cpuFlow, S(32)); };
            cbLoad = NewCombo(372);
            cbLoad.Items.Add(L.T("Střídavě: největší zahřátí a velká data (doporučeno)", "Alternating: maximum heat and large data (recommended)"));
            cbLoad.Items.Add(L.T("Největší zahřátí – malá data v mezipaměti procesoru", "Maximum heat – small data in the CPU cache"));
            cbLoad.Items.Add(L.T("Velká data – procesor, řadič paměti a RAM", "Large data – CPU, memory controller and RAM"));
            cbLoad.Items.Add(L.T("Lehká zátěž – jedno vlákno po druhém s pauzami (jen procesor)", "Light load – one thread at a time with pauses (CPU only)"));
            FitCombo(cbLoad, 372);
            cbLoad.SelectedIndex = 0;
            cbLoad.SelectedIndexChanged += delegate
            {
                if (SelectedLoad == CpuLoad.Light && rbBoth.Checked) rbCpu.Checked = true;      // s testem paměti by zátěž lehká nebyla
                ProbeAddressSpace();
                RefreshRamLimits();
            };
            cbThreads = NewCombo(124);
            int n = SysInfo.Cpus.Length;
            cbThreads.Items.Add(string.Format(L.T("Všechna ({0})", "All ({0})"), n));
            for (int i = n - 1; i >= 1; i--) cbThreads.Items.Add(i.ToString());
            FitCombo(cbThreads, 124);
            cbThreads.SelectedIndex = 0;
            cbThreads.SelectedIndexChanged += delegate { ProbeAddressSpace(); RefreshRamLimits(); };
            lblAvx = NewLabel(Kernels.AvxAvailable
                ? (Kernels.AvxNarrow ? L.T("Zátěž používá instrukce AVX (32bitový program: lehčí).", "The load uses AVX instructions (32-bit program: lighter).")
                                     : L.T("Zátěž používá instrukce AVX.", "The load uses AVX instructions."))
                : string.Format(L.T("Bez AVX: {0}.", "No AVX: {0}."), Kernels.AvxProblem));
            lblAvx.ForeColor = Theme.Muted;
            Label l1 = NewLabel(L.T("Zátěž procesoru:", "CPU load:"));
            cpuRow.Controls.Add(l1);
            cpuRow.Controls.Add(cbLoad);
            cpuRow.Controls.Add(NewLabel(L.T("Zatížit vláken:", "Threads to load:")));
            cpuRow.Controls.Add(cbThreads);
            chkStopOnError = new ThemedCheck();
            chkStopOnError.Text = L.T("Zastavit při první chybě", "Stop at the first error");
            chkStopOnError.AutoSize = true;
            chkStopOnError.Anchor = AnchorStyles.Left;
            chkStopOnError.Margin = new Padding(S(6), 0, S(12), 0);
            tip.SetToolTip(chkStopOnError, L.T("Test skončí hned, jak najde první chybu procesoru nebo paměti. Hodí se při ladění nastavení: nemusíte čekat na konec testu.",
                                               "The test ends as soon as it finds the first CPU or RAM error. Useful when tuning settings: no need to wait for the end of the test."));
            cpuRow.Controls.Add(chkStopOnError);
            cpuRow.Controls.Add(lblAvx);
            SpaceRows(cpuRow);
            t.Controls.Add(cpuRow, 0, 0);

            // nastavení testu paměti
            FlowLayoutPanel ramRow = ramFlow = NewFlow();
            ramRow.WrapContents = true;
            ramRow.Layout += delegate { FitFlowRow(testTable, 1, ramFlow, S(32)); };
            numRam = new ThemedNumber();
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
            btnRamMax.Click += delegate { ramAuto = true; ProbeAddressSpace(); RefreshRamLimits(); };
            lblRam = NewLabel("");
            Label l2 = NewLabel(L.T("Testovat paměti:", "Memory to test:"));
            ramRow.Controls.Add(l2);
            ramRow.Controls.Add(numRam);
            ramRow.Controls.Add(NewLabel("MB"));
            ramRow.Controls.Add(btnRamMax);
            ramRow.Controls.Add(lblRam);
            SpaceRows(ramRow);
            t.Controls.Add(ramRow, 0, 1);
            // oba popisky stejně široké, aby pole pod sebou lícovala i s delším překladem (měří se až v okně, kvůli písmu)
            l1.MinimumSize = l2.MinimumSize = new Size(Math.Max(S(112), Math.Max(l1.PreferredSize.Width, l2.PreferredSize.Width)), 0);

            lblReserve = NewWrap(Theme.Muted, 24, ContentAlignment.TopLeft);
            t.Controls.Add(lblReserve, 0, 2);

            progress = new ThemedProgress();
            progress.Minimum = 0; progress.Maximum = 1000;
            progress.Dock = DockStyle.Fill;
            progress.Margin = new Padding(0, S(2), 0, S(2));
            t.Controls.Add(progress, 0, 3);

            lblStatus = NewWrap(Theme.Muted, 30, ContentAlignment.MiddleLeft);
            t.Controls.Add(lblStatus, 0, 4);

            lblAdvice = new Label();
            lblAdvice.AutoSize = true;          // zalamuje se podle šířky okna a řádek tabulky roste s ním
            lblAdvice.Dock = DockStyle.Fill;
            lblAdvice.ForeColor = Theme.Text;
            lblAdvice.Margin = new Padding(0, 0, 0, S(2));
            lblAdvice.MinimumSize = new Size(0, S(36));
            t.Controls.Add(lblAdvice, 0, 5);

            lblCores = NewWrap(Theme.Muted, 22, ContentAlignment.BottomLeft);
            lblCores.Text = L.T("Vytížení jednotlivých vláken procesoru (logických procesorů) za poslední minutu. Červeně se vyznačí vlákno, které spočítalo chybný výsledek.",
                                "Load of the individual processor threads (logical processors) over the last minute. A thread that computed a wrong result is marked in red.");
            t.Controls.Add(lblCores, 0, 6);

            grid = new CoreGridControl();
            grid.Dock = DockStyle.Fill;
            grid.Margin = new Padding(0, S(4), 0, S(2));
            t.Controls.Add(grid, 0, 7);

            lblRamStatus = NewWrap(Theme.Text, 26, ContentAlignment.MiddleLeft);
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
            lblLogPath.Tag = MayShorten;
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
            if (Theme.Dark) txtLog.ForeColor = Theme.Text;
            Theme.DarkScrollBars(txtLog);
            txtLog.BorderStyle = BorderStyle.None;
            txtLog.Font = Theme.NewFont("Consolas", 9f);
            t.Controls.Add(txtLog, 0, 1);
        }

        static string AboutText()
        {
            // Každý odstavec je samostatný text, aby šel přeložit a opravit zvlášť.
            const string nl = "\r\n", dot = "•  ";
            StringBuilder s = new StringBuilder();
            s.Append(L.T("Program je určený pro stolní počítače i notebooky s Windows.",
                         "The program is meant for desktops and laptops running Windows.") + nl + nl);
            s.Append(L.T("CO PROGRAM DĚLÁ",
                         "WHAT THE PROGRAM DOES") + nl);
            s.Append(dot + L.T("Test procesoru: každé vlákno procesoru pořád dokola počítá úlohy, jejichž správný výsledek je předem známý, a každý výsledek kontroluje. Špatný výsledek znamená, že procesor – nebo jeho napájení, chlazení či nastavení v BIOSu – nepracuje spolehlivě. Zátěž používá instrukce AVX, celá čísla, plovoucí čárku i velké bloky dat a každé vlákno je připoutané ke svému jádru, takže program pozná, které jádro počítalo špatně.",
                               "CPU test: every processor thread keeps computing tasks whose correct result is known in advance and checks every result. A wrong result means that the processor – or its power delivery, cooling or BIOS settings – does not work reliably. The load uses AVX instructions, integers, floating point and large blocks of data, and each thread is pinned to its core, so the program can tell which core computed wrongly.") + nl);
            s.Append(dot + L.T("Test paměti: program zabere volnou paměť, zamkne ji, aby ji Windows neodložila na disk, a pořád dokola do ní zapisuje vzory (náhodná data, samé nuly a jedničky, šachovnici, kráčející bit, adresu jako data) a čte je zpět. U každé chyby zapíše adresu, co zapsal a co přečetl.",
                               "RAM test: the program takes the free memory, locks it so that Windows cannot page it out to disk, and keeps writing patterns into it (random data, all zeros and ones, checkerboard, walking bit, address as data) and reading them back. For every error it records the address, what was written and what was read.") + nl);
            s.Append(dot + L.T("Lehká zátěž (jedna z voleb zátěže procesoru): vlákna procesoru počítají jedno po druhém a mezi nimi jsou pauzy, kdy nepočítá nic. Počítač, který je nestabilní jen při lehké, měnící se zátěži – typicky po snížení napětí procesoru –, plnou zátěží často projde a chybu ukáže až tady. Tato zátěž procesor nezahřeje a plnou zátěž nenahrazuje.",
                               "Light load (one of the CPU load settings): the processor threads compute one after another, with pauses in between when nothing computes. A computer that is unstable only under a light, changing load – typically after undervolting the processor – often passes the full load and shows the error only here. This load does not heat the processor and does not replace the full load.") + nl);
            s.Append(dot + L.T("Po celou dobu sleduje, jestli Windows nezaznamenala hardwarovou chybu (události WHEA-Logger v systémovém protokolu).",
                               "All the while it watches whether Windows has logged a hardware error (WHEA-Logger events in the System event log).") + nl);
            s.Append(dot + L.T("Sleduje také, jestli Windows nebo firmware počítače neomezují výkon procesoru (limit výkonu, záznam Kernel-Processor-Power 37) a jestli tepelná zóna nehlásí vysokou teplotu. Není to chyba, jen poznámka k výsledku: zátěž byla menší, nebo je potřeba zkontrolovat chlazení.",
                               "It also watches whether Windows or the computer's firmware limit the processor performance (performance limit, Kernel-Processor-Power record 37) and whether the thermal zone reports a high temperature. That is not an error, only a note beside the result: the load was lighter, or the cooling needs a check.") + nl + nl);
            s.Append(L.T("CO PROGRAM NEUMÍ",
                         "WHAT THE PROGRAM CANNOT DO") + nl);
            s.Append(dot + L.T("Paměť, kterou právě používají Windows a spuštěné programy, otestovat nejde. Program proto prověří jen volnou část a před spuštěním ukáže, kolik procent instalované paměti to je. Pro konečný verdikt o vadném modulu použijte tester spouštěný z USB mimo Windows (například MemTest86 nebo Memtest86+) – ten vidí paměť celou.",
                               "Memory currently used by Windows and running programs cannot be tested. The program therefore checks only the free part and shows before the start what share of the installed memory that is. For a definite verdict on a faulty module, use a tester that boots from USB outside Windows (for example MemTest86 or Memtest86+) – it sees all of the memory.") + nl);
            s.Append(dot + L.T("Adresa chyby paměti je adresa uvnitř tohoto programu. Na kterém modulu chyba leží, se z Windows bez ovladače zjistit nedá – testujte moduly po jednom.",
                               "The address of a memory error is an address inside this program. Which module the error is on cannot be determined from Windows without a driver – test the modules one at a time.") + nl);
            s.Append(dot + L.T("Teplotu jader procesoru Windows bez zvláštního ovladače neposkytují. Program ukáže jen teplotu z tepelné zóny ACPI, pokud ji počítač má; na stolních počítačích většinou chybí. Teploty sledujte programem od výrobce desky nebo procesoru.",
                               "Windows does not provide the processor core temperature without a special driver. The program shows only the temperature of an ACPI thermal zone, if the computer has one; desktops mostly do not. Watch temperatures with the tool from your motherboard or processor maker.") + nl);
            s.Append(dot + L.T("Zátěž nepoužívá instrukce AVX-512.",
                               "The load does not use AVX-512 instructions.") + nl);
            s.Append(dot + L.T("V 32bitových Windows program otestuje najednou nejvýš asi 1 GB paměti – víc se do adresního prostoru 32bitového programu nevejde. Výpočty jsou tam také pomalejší, takže zátěž procesoru je o něco lehčí než v 64bitových Windows.",
                               "On 32-bit Windows the program tests at most about 1 GB of memory at once – no more fits into the address space of a 32-bit program. Calculations are also slower there, so the processor load is somewhat lighter than on 64-bit Windows.") + nl + nl);
            s.Append(L.T("NOTEBOOKY",
                         "LAPTOPS") + nl);
            s.Append(dot + L.T("Připojte nabíječku. Na baterii procesor nejede naplno, takže test je mírnější, a baterie se rychle vybije. Program na běh z baterie upozorní.",
                               "Plug in the charger. On battery the processor does not run at full power, so the test is lighter, and the battery drains quickly. The program warns you when the computer runs on battery.") + nl);
            s.Append(dot + L.T("Notebook při plné zátěži běžně sníží frekvenci procesoru, aby se nepřehřál. Není to chyba – program pokles ukáže v grafu (oranžová čára) a zapíše do protokolu. Zátěž je pak ale menší.",
                               "Under full load a laptop commonly lowers the processor frequency to avoid overheating. That is not an error – the program shows the drop in the chart (orange line) and writes it to the log. The load is then lighter, though.") + nl);
            s.Append(dot + L.T("Položte notebook na pevnou podložku, aby měl volné větrací otvory.",
                               "Put the laptop on a hard surface so that its vents stay clear.") + nl + nl);
            s.Append(L.T("JAK ČÍST VÝSLEDEK",
                         "HOW TO READ THE RESULT") + nl);
            s.Append(dot + L.T("Nalezená chyba je spolehlivý nález: bezchybný počítač tyto úlohy zvládne vždy.",
                               "An error found is a reliable finding: a sound computer always gets these tasks right.") + nl);
            s.Append(dot + L.T("Test bez chyb zvyšuje jistotu, ale stabilitu nedokazuje. Výsledek proto zní „V tomto testu nebyly nalezeny chyby“ a uvádí rozsah testu: jak dlouho běžel, kolik vláken zatížil, jakou zátěží a kolik paměti prověřil. Čím déle běží, tím víc vypovídá; po výměně modulů nebo procesoru a po zapnutí XMP/EXPO jej nechte běžet několik hodin.",
                               "A test without errors raises confidence but does not prove stability. The result therefore reads “No errors found in this test” and states the scope of the test: how long it ran, how many threads it loaded, with which load and how much memory it checked. The longer it runs, the more it tells; after replacing modules or the processor and after enabling XMP/EXPO, let it run for several hours.") + nl);
            s.Append(dot + L.T("Když počítač během testu zamrzne, restartuje se nebo ukáže modrou obrazovku, je to také výsledek: stabilní není. Protokol se ukládá průběžně a program při příštím spuštění oznámí, kdy test skončil.",
                               "If the computer freezes, restarts or shows a blue screen during the test, that is a result too: it is not stable. The log is saved continuously and the program tells you at its next start when the test broke off."));
            return s.ToString();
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
            // Popis Windows drží pohromadě pevné mezery: když se řádek do okna nevejde, přejde na další řádek
            // celý popis, a nezůstane tam osamocené „32-bit“.
            lblInfo.Text = SysInfo.CpuSummary + "   ·   " + SysInfo.RamSummary + "   ·   " + SysInfo.OsName.Replace(' ', '\u00A0');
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
            Log(L.T("Paměť: ", "Memory: ") + string.Format(L.T("{0} instalováno, {1} dostupno pro Windows", "{0} installed, {1} usable by Windows"), Fmt.Mem(SysInfo.InstalledBytes), Fmt.Mem(SysInfo.VisibleBytes)));
            Log(L.T("Systém: ", "System: ") + SysInfo.OsName);
            Log(L.T("Program: ", "Program: ") + SysInfo.Runtime);
            Log(Kernels.AvxAvailable ? L.T("Zátěž AVX: k dispozici", "AVX load: available") : string.Format(L.T("Zátěž AVX: není k dispozici – {0}", "AVX load: not available – {0}"), Kernels.AvxProblem));
            if (Kernels.SelfTestError != null) Log("✖  " + Kernels.SelfTestError);
            if (opt.Switches.Length > 0) Log(L.T("VÝVOJOVÉ PŘEPÍNAČE při spuštění programu: ", "DEVELOPMENT SWITCHES at program start: ") + opt.Switches);

            // Co si Windows zapsal o hardwarových chybách dřív – jen pro souvislost, čte se na pozadí.
            Thread t = new Thread(delegate()
            {
                List<EventNote> all = EventWatch.Query(DateTime.UtcNow.AddDays(-30), false, false);
                List<EventNote> list = null;
                if (all != null)
                {
                    list = new List<EventNote>();
                    foreach (EventNote n in all) if (n.IsHardwareError) list.Add(n);      // informační záznamy WHEA chyby nejsou
                }
                if (list == null) notes.Enqueue(L.T("Protokol událostí Windows se nepodařilo přečíst – hardwarové chyby (WHEA) nebude možné sledovat.", "The Windows event log could not be read – hardware errors (WHEA) cannot be watched."));
                else if (list.Count == 0) notes.Enqueue(L.T("Windows za posledních 30 dní nezaznamenala žádnou hardwarovou chybu (WHEA).", "Windows has logged no hardware error (WHEA) in the last 30 days."));
                else notes.Enqueue(string.Format(L.T("Pozor: Windows za posledních 30 dní zaznamenala hardwarové chyby (WHEA): {0}, poslední {1}.",
                                                     "Caution: Windows has logged hardware errors (WHEA) in the last 30 days: {0}, the last one on {1}."),
                                                 list.Count, list[list.Count - 1].Time.ToString(L.DateTimeFormat)));
            });
            L.Apply(t);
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
                List<EventNote> list = EventWatch.Query(u.StartedUtc.AddSeconds(-5), true, true);
                Post(delegate
                {
                    u.EventsFailed = list == null;
                    u.Events = list ?? new List<EventNote>();
                    foreach (EventNote n in u.Events) Log("   " + L.T("Windows si zapsala: ", "Windows logged: ") + n.Describe());
                    if (u.Rebooted) Log("   " + RebootText(u));       // teprve podle záznamů Windows jde říct, co nový start znamená
                    UpdateBanner();
                });
            });
            L.Apply(t);
            t.IsBackground = true;
            t.Start();
        }

        static string UnfinishedText(UnfinishedRun u, bool withEvents)
        {
            StringBuilder s = new StringBuilder();
            // {0} je druh testu v závorce s mezerou před ní, nebo nic.
            s.Append(string.Format(L.T("Minulý test{0} neskončil řádně. Spuštěn {1}, poslední známka běhu {2} – po {3} testu.",
                                       "The previous test{0} did not finish properly. Started {1}, last sign of life {2} – after {3} of testing."),
                                   u.Mode.Length > 0 ? " (" + u.Mode + ")" : "", u.Started.ToString(L.DateTimeFormat), u.LastAlive.ToString(L.DateTimeFormat), Fmt.Duration(u.RanFor)));
            s.Append(" " + RebootText(u));
            if (withEvents && u.Events != null)
            {
                int shown = 0;
                foreach (EventNote n in u.Events)
                {
                    if (shown++ >= 3) break;
                    s.Append("\r\n" + L.T("Windows si zapsala: ", "Windows logged: ") + n.Describe());
                }
                if (u.Events.Count > 3) s.Append("\r\n" + L.T("… a další záznamy, viz protokol.", "… and more records, see the log."));
            }
            if (withEvents && u.LogPath.Length > 0) s.Append("\r\n" + L.T("Protokol toho testu: ", "Log of that test: ") + u.LogPath);
            return s.ToString();
        }

        /// <summary>
        /// Co o nedokončeném testu říká to, jestli Windows od té doby startoval znovu. Samotný nový start
        /// nestabilitu nedokazuje (program mohl být ukončen a počítač později řádně vypnut); rozhoduje,
        /// jestli si Windows zapsal neočekávané vypnutí nebo pád systému.
        /// </summary>
        static string RebootText(UnfinishedRun u)
        {
            if (!u.Rebooted)
                return L.T("Windows se od té doby nerestartovala: program byl ukončen násilím nebo sám spadl, počítač běžel dál.",
                           "Windows has not restarted since then: the program was terminated or crashed, and the computer kept running.");
            string battery = u.OnBattery ? " " + L.T("Test ale běžel na baterii – příčinou může být i vybitá baterie.", "The test ran on battery, though – a drained battery may also be the cause.") : "";
            if (u.CrashLogged)
                return L.T("Windows od té doby startovala znovu a zapsala si neočekávané vypnutí nebo pád systému: počítač během testu nejspíš zamrzl, sám se restartoval nebo přišel o napájení. To je známka, že není stabilní.",
                           "Windows has started again since then and logged an unexpected shutdown or a system crash: the computer most likely froze, restarted by itself or lost power during the test. That is a sign that it is not stable.") + battery;
            if (u.Events == null)
                return L.T("Windows od té doby startovala znovu; co si o tom zapsala, se právě zjišťuje.", "Windows has started again since then; what it logged about that is being looked up.");
            if (u.EventsFailed)
                return L.T("Windows od té doby startovala znovu. Protokol událostí Windows se nepodařilo přečíst, takže nejde poznat, jestli byl počítač vypnut řádně, nebo během testu zamrzl či spadl – to druhé by znamenalo, že není stabilní.",
                           "Windows has started again since then. The Windows event log could not be read, so it cannot be told whether the computer was shut down properly or froze or crashed during the test – the latter would mean that it is not stable.") + battery;
            return L.T("Windows od té doby startovala znovu, ale neočekávané vypnutí ani pád systému si nezapsala: program byl nejspíš ukončen a počítač potom vypnut nebo restartován řádně. O stabilitě počítače to samo nic neříká.",
                       "Windows has started again since then, but it logged no unexpected shutdown or system crash: most likely the program was ended and the computer was then shut down or restarted properly. By itself this says nothing about the stability of the computer.");
        }

        void UpdateBanner()
        {
            List<string> parts = new List<string>();
            bool bad = false;
            if (Kernels.SelfTestError != null)
            {
                parts.Add("✖  " + Kernels.SelfTestError + ". " + L.T("Procesor počítá špatně už bez zátěže, nebo program tento procesor nepodporuje.", "The processor computes wrongly even without load, or the program does not support this processor."));
                bad = true;
            }
            if (onBattery)
                parts.Add("⚠  " + L.T("Počítač běží na baterii. Připojte nabíječku: na baterii procesor nejede naplno, takže test je mírnější, a baterie se rychle vybije.",
                                      "The computer is running on battery. Plug in the charger: on battery the processor does not run at full power, so the test is lighter, and the battery drains quickly."));
            if (unfinished != null && !bannerDismissed)
            {
                parts.Add("⚠  " + UnfinishedText(unfinished, true));
                if (unfinished.Rebooted && unfinished.CrashLogged) bad = true;      // červeně jen tehdy, když pád nebo neočekávané vypnutí zapsal i Windows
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

        /// <summary>Počet vláken testu paměti: jedno na každé fyzické jádro.</summary>
        int PlannedRamThreads
        {
            get { return Math.Max(1, Math.Min(64, opt.RamThreads > 0 ? opt.RamThreads : SysInfo.CoreCount)); }
        }

        /// <summary>
        /// 32bitový proces: zjistí, kolik souvislých kusů po 64 MB (v nich se testovaná paměť přiděluje)
        /// se ještě vejde do adresního prostoru programu. V 64bitovém procesu se nic neměří.
        /// </summary>
        void ProbeAddressSpace()
        {
            if (IntPtr.Size == 8 || running || rbRam == null) return;
            // Velká data testu procesoru si program bere dřív než testovanou paměť, proto se při měření zamluví také.
            bool cpuBigData = !rbRam.Checked && CpuTest.UsesBigData(SelectedLoad);
            Native.MEMORYSTATUSEX m = Native.MemoryStatus();
            addressRoom = SysInfo.ReservableBytes(RamPiece, cpuBigData ? SelectedThreads : 0, CpuBigBytes((long)m.ullAvailPhys));
            addressTotal = (long)m.ullTotalVirtual;
        }

        /// <summary>
        /// Kolik paměti nejvýš se vejde do adresního prostoru programu vedle všeho ostatního.
        /// Poslední neúplný kus každého vlákna testu paměti může rozdělit jedno volné místo pro celý kus;
        /// dva kusy zůstávají pro běh programu.
        /// </summary>
        long AddressLimit()
        {
            if (IntPtr.Size == 8) return long.MaxValue;
            long pieces = addressRoom / RamPiece - PlannedRamThreads - 2;
            return Math.Max(0, pieces) * RamPiece;
        }

        /// <summary>Přepočítá, kolik paměti lze bezpečně testovat, podle toho, kolik je jí právě volné.</summary>
        void RefreshRamLimits()
        {
            if (running || numRam == null) return;
            Native.MEMORYSTATUSEX m = Native.MemoryStatus();
            availNow = (long)m.ullAvailPhys;
            long usable = (long)Math.Min(m.ullAvailPhys, m.ullAvailPageFile);
            bool cpuBigData = !rbRam.Checked && CpuTest.UsesBigData(SelectedLoad);
            if (cpuBigData) usable -= SelectedThreads * CpuBigBytes(availNow);
            long room = AddressLimit();
            addressLimited = room < usable - Reserve();        // strop určuje adresní prostor 32bitového procesu, ne volná paměť
            ramSafeMb = Math.Max(0, Math.Min(usable - Reserve(), room)) / Fmt.MB;
            long hard = Math.Max(0, Math.Min(usable - 256 * Fmt.MB, room)) / Fmt.MB;
            suppressRam = true;
            numRam.Maximum = Math.Max(1, hard);
            // Dokud uživatel v poli píše, hodnota se mu pod rukama nepřepisuje: rozepsané číslo ještě není
            // potvrzené, takže by ho automatické maximum bez varování nahradilo.
            if (ramAuto && !numRam.Focused) numRam.Value = Math.Min(numRam.Maximum, ramSafeMb);
            suppressRam = false;
            UpdateRamLabel();
        }

        void UpdateRamLabel()
        {
            long bytes = (long)numRam.Value * Fmt.MB;
            lblRam.Text = string.Format(L.T("= {0} % z instalovaných {1}   ·   volných je teď {2}", "= {0} % of the installed {1}   ·   free right now: {2}"),
                                        (100.0 * bytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0"), Fmt.Mem(SysInfo.InstalledBytes), Fmt.Mem(availNow));
            if ((long)numRam.Value > ramSafeMb)
            {
                lblReserve.ForeColor = Theme.Warn;
                lblReserve.Text = string.Format(L.T("Pozor: zůstane volných méně než doporučená rezerva {0}. Windows a ostatní programy mohou během testu přestat reagovat.",
                                                    "Caution: less than the recommended reserve of {0} will stay free. Windows and other programs may stop responding during the test."), Fmt.Mem(Reserve()));
            }
            else if (addressLimited)
            {
                lblReserve.ForeColor = Theme.Muted;
                lblReserve.Text = string.Format(L.T("Najednou lze otestovat nejvýš {0}: program běží jako 32bitový a pro sebe i pro testovanou paměť má jen {1} adres. V 64bitových Windows toto omezení není.",
                                                    "At most {0} can be tested at once: the program runs as 32-bit, with only {1} of addresses for itself and the tested memory. 64-bit Windows has no such limit."),
                                                Fmt.Mem(AddressLimit()), Fmt.Mem(addressTotal));
            }
            else
            {
                lblReserve.ForeColor = Theme.Muted;
                lblReserve.Text = string.Format(L.T("Rezerva {0} zůstane volná, aby Windows a ostatní programy během testu nepřestaly reagovat. Paměť, kterou právě používají, otestovat nejde.",
                                                    "A reserve of {0} stays free so that Windows and other programs keep responding during the test. Memory they are using right now cannot be tested."), Fmt.Mem(Reserve())) +
                                  L.T(" Kvůli rezervě zůstává obsazení paměti během testu pod 100 %.", " Because of the reserve, memory in use stays below 100 % during the test.");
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
            btnTheme.Enabled = idle;
            cbLoad.Enabled = idle && c;
            cbThreads.Enabled = idle && c;
            chkStopOnError.Enabled = idle;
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
            lblAdvice.Text = r.ScreenAdvice;
            lblRamStatus.Text = RamSummaryLine(r);
            // kratší znění pro úzké dlaždice: jen co se testovalo (čas je na vedlejší dlaždici)
            tileResult.Set(L.T("Výsledek", "Result"), r.Word, r.ModeName + ", " + Fmt.Duration(r.Elapsed) + "\n" + r.ModeName, c, c == Theme.Gray ? Theme.Text : c);
            tileTime.Set(L.T("Čas testu", "Test time"), Fmt.Duration(r.Elapsed), r.Completed ? L.T("doběhl celý", "ran to the end") : L.T("zastaven dřív", "stopped early"), Theme.Gray, Theme.Text);
            SetErrorsTile(r.CpuErrors, r.RamErrors, r.WheaEvents);
        }

        void SetErrorsTile(long cpuErrors, long ramErrors, int whea)
        {
            long total = cpuErrors + ramErrors + whea;
            Color c = total == 0 ? Theme.Good : (cpuErrors + ramErrors > 0 ? Theme.Bad : Theme.Warn);
            tileErrors.Set(L.T("Nalezené chyby", "Errors found"), total.ToString("N0"),
                string.Format(L.T("procesor {0} · paměť {1} · WHEA {2}", "CPU {0} · RAM {1} · WHEA {2}"), cpuErrors.ToString("N0"), ramErrors.ToString("N0"), whea) +
                "\nCPU " + cpuErrors.ToString("N0") + " · RAM " + ramErrors.ToString("N0") + " · WHEA " + whea +             // kratší znění pro úzké dlaždice
                "\nCPU " + cpuErrors.ToString("N0") + " · RAM " + ramErrors.ToString("N0") + (whea > 0 ? " · WHEA " + whea : ""),
                c, total == 0 ? Theme.Text : c);
        }

        static string RamSummaryLine(RunSummary r)
        {
            if (!r.UseRam || r.RamBytes == 0) return "";
            return string.Format(L.T("Test paměti: {0} ({1} % instalované)   ·   úplných průchodů {2}   ·   zapsáno a ověřeno {3}   ·   chyb {4}",
                                     "RAM test: {0} ({1} % of installed)   ·   complete passes {2}   ·   written and verified {3}   ·   errors {4}"),
                                 Fmt.Mem(r.RamBytes), (100.0 * r.RamBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0"), r.RamPasses, Fmt.Mem(r.RamSwept), r.RamErrors.ToString("N0"));
        }

        // ------------------------------------------------------------------ měření a průběh

        void OnUiTick()
        {
            tick++;
            Sample s = monitor.Latest;
            if (s != null && s.Seq != lastSeq) OnSample(s);

            string note;
            while (notes.TryDequeue(out note)) Log(note);
            if (runLog != null && !freqNoteLogged && monitor.MhzFromPowerInfo)
            {
                freqNoteLogged = true;
                Log(L.T("Frekvence procesoru: čítač výkonu Windows ji nesdělil, údaj se proto bere z informací Windows o napájení. Změny frekvence v něm nemusí být vidět.",
                        "Processor frequency: the Windows performance counter did not provide it, so the figure comes from the Windows power information. Changes in frequency may not show in it."));
            }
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
                // {0} je stav baterie v závorce s mezerou před ní, nebo nic.
                Log(string.Format(L.T("⚠  Počítač přešel na baterii{0}. Na baterii procesor nejede naplno a test ji rychle vybije – připojte nabíječku.",
                                      "⚠  The computer switched to battery{0}. On battery the processor does not run at full power and the test drains it quickly – plug in the charger."), Power.PercentText));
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
            // Při lehké zátěži většina jader zahálí a průměrná frekvence kolísá sama od sebe: pokles tam nic neznamená.
            if (cpu == null || cpu.Load == CpuLoad.Light || double.IsNaN(maxMhz) || maxMhz <= 0) return;
            double ratio = mhz / maxMhz;
            if (!freqLow)
            {
                lowCount = ratio < 0.80 ? lowCount + 1 : 0;
                if (lowCount < 3) return;
                freqLow = true; okCount = 0; freqDropEvents++;
                if (freqDropEvents <= 5)
                    Log(string.Format(L.T("▼  Frekvence procesoru klesla na {0}, tedy na {1} % nejvyšší hodnoty v tomto testu ({2}). Procesor snižuje výkon podle teploty a napájení; u notebooků je to běžné. Není to chyba, jen je zátěž menší.",
                                          "▼  The processor frequency fell to {0}, that is to {1} % of the highest value in this test ({2}). The processor reduces its power according to temperature and power supply; this is common on laptops. It is not an error, the load is just lighter."),
                                      Fmt.Ghz(mhz), (100 * ratio).ToString("0"), Fmt.Ghz(maxMhz)) +
                        (freqDropEvents == 5 ? " " + L.T("Další poklesy se už nezapisují.", "Further drops are no longer logged.") : ""));
            }
            else
            {
                okCount = ratio >= 0.90 ? okCount + 1 : 0;
                if (okCount < 3) return;
                freqLow = false; lowCount = 0;
                if (freqDropEvents <= 5) Log(string.Format(L.T("▲  Frekvence procesoru se vrátila na {0}.", "▲  The processor frequency is back at {0}."), Fmt.Ghz(mhz)));
            }
        }

        /// <summary>
        /// Limit výkonu procesoru pod 100 %: procesor právě nesmí podat plný výkon. Omezuje ho firmware počítače
        /// (teplota, napájení) nebo plán napájení Windows. Není to chyba, ale zátěž je pak menší, proto se to zapisuje.
        /// </summary>
        void TrackLimit(double limit)
        {
            bool low = limit < 99.5;
            if (low) limitSeconds++;
            if (low == limitLow) return;
            limitLow = low;
            if (low)
            {
                limitNotes++;
                if (limitNotes > 5) return;
                Log(string.Format(L.T("▼  Výkon procesoru je omezen na {0} % jmenovitého (údaj Windows „% Performance Limit“). Omezuje ho firmware počítače kvůli teplotě nebo napájení, případně plán napájení Windows. Není to chyba, jen je zátěž menší.",
                                      "▼  The processor performance is limited to {0} % of nominal (the Windows “% Performance Limit” figure). It is limited by the computer's firmware because of temperature or power supply, or by the Windows power plan. It is not an error, the load is just lighter."),
                                  limit.ToString("0")));
                if (limitNotes == 5) Log("   " + L.T("Další omezení výkonu se už nezapisují.", "Further performance limits are no longer logged."));
            }
            else if (limitNotes <= 5) Log(L.T("▲  Omezení výkonu procesoru skončilo.", "▲  The limit on processor performance has ended."));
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
            if (opt.SimThrottle >= 0 && running && !stopping && runClock.Elapsed.TotalSeconds >= opt.SimThrottle)
            {
                // Vývojový přepínač --simthrottle: napodobit přehřátý procesor, který snížil frekvenci a kterému firmware omezil výkon.
                if (!double.IsNaN(s.Mhz)) s.Mhz *= 0.6;
                s.PerfLimit = 60;
                s.TempC = 94 + s.Seq % 3;
                if (!simNoted)
                {
                    simNoted = true;
                    EventNote made = new EventNote();
                    made.Time = DateTime.Now; made.Provider = "Microsoft-Windows-Kernel-Processor-Power"; made.Id = 37; made.Level = 3;
                    made.Text = L.T("[uměle vložený záznam]", "[made-up record]");
                    fwQueue.Enqueue(made);
                }
            }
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
                if (!double.IsNaN(s.TempC))
                {
                    if (double.IsNaN(maxTemp) || s.TempC > maxTemp) maxTemp = s.TempC;
                    if (double.IsNaN(minTemp) || s.TempC < minTemp) minTemp = s.TempC;
                    if (!hotLogged && s.TempC >= RunSummary.HotTemp)
                    {
                        hotLogged = true;
                        Log(string.Format(L.T("▲  Tepelná zóna počítače hlásí {0} °C. Počítač je hodně zahřátý – zkontrolujte chlazení. Program sám test kvůli teplotě nezastaví.",
                                              "▲  The computer's thermal zone reports {0} °C. The computer is very hot – check the cooling. The program itself does not stop the test because of temperature."),
                                          s.TempC.ToString("0")));
                    }
                }
                if (!double.IsNaN(s.PerfLimit))
                {
                    if (double.IsNaN(minLimit) || s.PerfLimit < minLimit) minLimit = s.PerfLimit;
                    TrackLimit(s.PerfLimit);
                }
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
            // Nadpis grafu má několik znění od nejdelšího po nejkratší a ukáže se první, které se vejde celé
            // (úzké okno, delší texty v jiném jazyce). Co v něm chybí, je na dlaždicích nad grafy.
            string cpuHead = string.Format(L.T("Vytížení procesoru: {0} %", "CPU load: {0} %"), s.Total.ToString("0"));
            string freq = haveMhz ? "   ·   " + string.Format(L.T("frekvence {0}", "frequency {0}"), Fmt.Ghz(s.Mhz)) : "";
            string detail = !haveMhz ? "" : dropped ? "  ▼ " + string.Format(L.T("{0} % nejvyšší v tomto testu", "{0} % of the highest in this test"), dropPct)
                                                    : SysInfo.NominalMhz > 0 ? " " + string.Format(L.T("(jmenovitá {0})", "(nominal {0})"), Fmt.Ghz(SysInfo.NominalMhz)) : "";
            string brief = haveMhz && dropped ? "  ▼ " + string.Format(L.T("{0} % maxima", "{0} % of peak"), dropPct) : "";
            string limit = running && limitLow && !double.IsNaN(s.PerfLimit)
                ? "   ·   " + string.Format(L.T("limit výkonu {0} %", "performance limit {0} %"), s.PerfLimit.ToString("0")) : "";
            SetFitting(lblCpuHdr, cpuHead + freq + detail + limit, cpuHead + freq + brief + limit, cpuHead + freq + brief, cpuHead + brief, cpuHead);
            lblCpuHdr.ForeColor = running && (freqLow || limitLow) ? Theme.Warn : Theme.Text;
            long used = s.MemTotal - s.MemAvail;
            RamTest rt = ram;
            string ramHead = string.Format(L.T("Paměť RAM: obsazeno {0} % ({1} z {2})", "RAM: in use {0} % ({1} of {2})"), s.MemPercent.ToString("0"), Fmt.Mem(used), Fmt.Mem(s.MemTotal));
            string held = rt != null ? "   ·   " + string.Format(L.T("z toho test drží {0}", "of which the test holds {0}"), Fmt.Mem(rt.AllocatedBytes)) : "";
            SetFitting(lblRamHdr, ramHead + held, ramHead);

            CpuTest ct = cpu;
            tileCpu.Set(L.T("Vytížení procesoru", "CPU load"), s.Total.ToString("0") + " %",
                (haveMhz ? Fmt.Ghz(s.Mhz) : L.T("frekvence neznámá", "frequency unknown")) +
                (dropped ? "  ▼ " + string.Format(L.T("{0} % maxima", "{0} % of peak"), dropPct) : ct != null ? " · " + string.Format(L.T("v testu {0}", "testing {0}"), Fmt.Threads(ct.Cpus.Length)) : "") +
                // kratší znění pro úzké dlaždice
                (dropped ? "\n" + Fmt.Ghz(s.Mhz) + "  ▼ " + dropPct + " %" : ct != null ? "\n" + (haveMhz ? Fmt.Ghz(s.Mhz) + " · " : "") + Fmt.Threads(ct.Cpus.Length) : ""),
                Theme.Accent, Theme.Text);
            tileRam.Set(L.T("Paměť RAM obsazena", "RAM in use"), s.MemPercent.ToString("0") + " %",
                rt != null ? string.Format(L.T("v testu {0}", "testing {0}"), Fmt.Mem(rt.AllocatedBytes)) + " (" + (100.0 * rt.AllocatedBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0") + " %)" +
                             "\n" + Fmt.Mem(rt.AllocatedBytes) + " (" + (100.0 * rt.AllocatedBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0") + " %)"      // kratší znění pro úzké dlaždice
                           : string.Format(L.T("volných {0} z {1}", "free {0} of {1}"), Fmt.Mem(s.MemAvail), Fmt.Mem(s.MemTotal)) + "\n" + Fmt.Mem(s.MemAvail) + " / " + Fmt.Mem(s.MemTotal),
                Theme.Ram, Theme.Text);
            if (double.IsNaN(s.TempC))
                tileTemp.Set(L.T("Teplota", "Temperature"), "—", L.T("Windows ji neposkytují", "not provided by Windows"), Theme.Gray, Theme.Muted);
            else
                tileTemp.Set(L.T("Teplota", "Temperature"), s.TempC.ToString("0") + " °C", L.T("tepelná zóna ACPI", "ACPI thermal zone"), Theme.Hot, Theme.Text);
        }

        // ------------------------------------------------------------------ test

        void StartTest(bool automatic)
        {
            if (running) return;
            useCpu = !rbRam.Checked;
            useRam = !rbCpu.Checked;
            if (useRam) { ProbeAddressSpace(); RefreshRamLimits(); }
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
                using (StartConfirmDialog dlg = new StartConfirmDialog(useCpu, useRam, ramBytes, Power.OnBattery, k, WorkArea()))
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
            }

            int seconds = durations[Math.Max(0, cbDuration.SelectedIndex)];
            runLimit = TimeSpan.FromSeconds(seconds);
            CpuLoad load = SelectedLoad;
            LogicalCpu[] order = AllowedCpus(SysInfo.LoadOrder());
            int threads = Math.Min(order.Length, SelectedThreads);
            LogicalCpu[] selected = new LogicalCpu[threads];
            Array.Copy(order, selected, threads);
            Array.Sort(selected, delegate(LogicalCpu a, LogicalCpu b) { return a.Index.CompareTo(b.Index); });
            long bigBytes = CpuBigBytes(availNow);
            ramThreads = (int)Math.Max(1, Math.Min(PlannedRamThreads, ramBytes / (16 * Fmt.MB)));

            summary = null;
            failure = null;
            completed = false; stopping = false;
            stopOnError = chkStopOnError.Checked; stoppedOnError = false; errorLogged = false;
            injectedSeen = false; cpuLogFull = false; ramLogFull = false; ramAllocLogged = false; cpuNotesLogged = false;
            wheaCount = 0;
            lock (wheaSeen) { wheaSeen.Clear(); fwSeen.Clear(); }
            EventNote stale;
            while (wheaQueue.TryDequeue(out stale)) { }       // záznam, který dorazil až po konci minulého testu, do tohoto nepatří
            while (fwQueue.TryDequeue(out stale)) { }
            minLimit = double.NaN; limitSeconds = 0; limitNotes = 0; fwLimitCount = 0;
            limitLow = false; hotLogged = false; simNoted = false;
            sumLoad = 0; loadSamples = 0;
            minMhz = double.NaN; maxMhz = double.NaN; maxTemp = double.NaN; minTemp = double.NaN;
            freqLow = false; lowCount = 0; okCount = 0; freqDropEvents = 0;
            hadBattery = Power.HasBattery;
            onBattery = Power.OnBattery;
            ranOnBattery = onBattery;
            UpdateBanner();
            lastSwept = 0; lastSweptTime = TimeSpan.Zero; ramSpeed = 0;
            for (int i = 0; i < errorCounts.Length; i++) { errorCounts[i] = 0; testedFlags[i] = false; }

            string mode = useCpu && useRam ? L.T("procesor i paměť", "CPU and RAM") : useCpu ? L.T("procesor", "CPU") : L.T("paměť RAM", "RAM");
            runStarted = DateTime.Now;
            runStartedUtc = runStarted.ToUniversalTime();
            runLog = RunLog.Start(mode, onBattery);
            freqNoteLogged = false;
            SystemMonitor.TestStarted();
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
            Log("――― " + L.T("Spuštěn test: ", "Test started: ") + mode + ", " + (seconds > 0 ? string.Format(L.T("doba {0}", "duration {0}"), Fmt.Duration(runLimit)) : L.T("do zastavení", "until stopped")) +
                "  ·  " + runStarted.ToString(L.DateTimeFormat));
            if (runLog.Problem != null)
                Log(string.Format(L.T("Pozor: protokol se nepodařilo založit na disku ({0}). Kdyby počítač během testu zamrzl, program to příště nepozná.",
                                      "Caution: the log could not be created on disk ({0}). If the computer freezes during the test, the program will not be able to tell next time."), runLog.Problem));
            if (opt.Switches.Length > 0) Log(L.T("VÝVOJOVÉ PŘEPÍNAČE při spuštění programu: ", "DEVELOPMENT SWITCHES at program start: ") + opt.Switches);
            if (stopOnError) Log(L.T("Volba „Zastavit při první chybě“ je zapnuta: test skončí hned po první chybě procesoru nebo paměti.", "The “Stop at the first error” option is on: the test ends right after the first CPU or RAM error."));
            if (order.Length < SysInfo.Cpus.Length)
                Log(string.Format(L.T("⚠  Windows tomuto programu dovolují běžet jen na {0} z {1} vláken procesoru (omezená afinita procesu). Test zatíží jen ta; ostatní zůstanou neotestovaná.",
                                      "⚠  Windows lets this program run on only {0} of {1} processor threads (restricted process affinity). The test loads only those; the others stay untested."),
                                  order.Length, SysInfo.Cpus.Length));
            if (hadBattery) Log(L.T("Napájení: ", "Power: ") + Power.Describe() + (onBattery ? " – " + L.T("na baterii procesor nejede naplno, test je mírnější", "on battery the processor does not run at full power, the test is lighter") : ""));
            if (opt.SimBattery) Log(L.T("VÝVOJOVÝ PŘEPÍNAČ --simbattery: program se chová, jako by počítač běžel na baterii.", "DEVELOPMENT SWITCH --simbattery: the program behaves as if the computer ran on battery."));
            if (opt.SimThrottle >= 0)
                Log(string.Format(L.T("VÝVOJOVÝ PŘEPÍNAČ --simthrottle: po {0} s se uměle sníží naměřená frekvence i limit výkonu procesoru na 60 %, teplota se nastaví nad 90 °C a vloží se jeden záznam o omezení firmwarem.",
                                      "DEVELOPMENT SWITCH --simthrottle: after {0} s the measured processor frequency and performance limit are artificially lowered to 60 %, the temperature is set above 90 °C and one firmware-limit record is made up."), opt.SimThrottle));
            if (opt.Inject >= 0)
                Log(string.Format(L.T("VÝVOJOVÝ PŘEPÍNAČ --inject: po {0} s bude uměle změněn jeden výsledek výpočtu a jeden bit v paměti, aby se ukázalo, že je test odhalí.",
                                      "DEVELOPMENT SWITCH --inject: after {0} s one calculation result and one bit in memory will be changed artificially to show that the test detects them."), opt.Inject));

            if (useCpu)
            {
                cpu = new CpuTest(selected, load, bigBytes);
                cpu.OnError = delegate(CpuError e) { e.Line = WriteNow(e.Time, CpuErrorText(e)); };
                if (opt.Inject >= 0) cpu.InjectAfterMs = opt.Inject * 1000;
                foreach (LogicalCpu c in selected) testedFlags[c.Index] = true;
                Log(L.T("Test procesoru: ", "CPU test: ") + string.Format(L.T("{0} z {1}", "{0} of {1}"), Fmt.Threads(threads), SysInfo.Cpus.Length) + ", " + RunSummary.LoadName(load) + ", " +
                    (Kernels.AvxAvailable ? L.T("s instrukcemi AVX", "with AVX instructions") : string.Format(L.T("bez AVX ({0})", "without AVX ({0})"), Kernels.AvxProblem)) +
                    (CpuTest.UsesBigData(load) ? ", " + string.Format(L.T("velká data {0} na vlákno", "large data {0} per thread"), Fmt.Mem(bigBytes)) : ""));
            }
            if (useRam)
            {
                ram = new RamTest(ramBytes, ramThreads);
                ram.OnError = delegate(RamError e) { e.Line = WriteNow(e.Time, RamErrorText(e)); };
                if (opt.Inject >= 0) ram.InjectAfterMs = opt.Inject * 1000;
                Log(L.T("Test paměti: ", "RAM test: ") + string.Format(L.T("{0} = {1} % instalované paměti, {2}; volných bylo {3}, rezerva {4}", "{0} = {1} % of installed memory, {2}; free memory was {3}, reserve {4}"),
                        Fmt.Mem(ram.RequestedBytes), (100.0 * ram.RequestedBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0"), Fmt.Threads(ramThreads), Fmt.Mem(availNow), Fmt.Mem(Reserve())));
                if (IntPtr.Size == 4)
                    Log("   " + string.Format(L.T("Program běží jako 32bitový: do jeho adresního prostoru ({0}) se vejde nejvýš {1} testované paměti.",
                                                  "The program runs as 32-bit: its address space ({0}) has room for at most {1} of tested memory."), Fmt.Mem(addressTotal), Fmt.Mem(AddressLimit())));
            }

            running = true;
            Native.Restart(runClock);
            awakeStart = Native.AwakeMilliseconds();
            sleptMs = 0; lastBias = 0;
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
            int run = Interlocked.Increment(ref wheaRun);
            Thread t = new Thread(delegate()
            {
                int i = 0;
                while (!wheaStop && !closing && Thread.VolatileRead(ref wheaRun) == run)
                {
                    Thread.Sleep(250);
                    if (++i % 40 == 0) PollWhea(run);
                }
            });
            L.Apply(t);
            t.IsBackground = true;
            t.Name = "Sledování WHEA";
            try { t.Start(); }
            catch (Exception ex)
            {
                Log(L.T("Sledování hardwarových chyb Windows (WHEA) se nepodařilo spustit: ", "Watching for Windows hardware errors (WHEA) could not be started: ") + ex.Message);
            }
        }

        /// <summary>
        /// Hardwarové chyby, které Windows zapsal od začátku testu. Počítají se jen záznamy, které chybu
        /// opravdu hlásí (kritická, chyba, upozornění), ne informační záznamy téhož zdroje.
        /// </summary>
        void PollWhea(int run)
        {
            DateTime since = runStartedUtc;
            List<EventNote> list = EventWatch.Query(since.AddSeconds(-2), false, true);
            // Záznamy, že firmware počítače omezuje rychlost procesoru: poznámka k výsledku, ne chyba.
            List<EventNote> limits = EventWatch.QueryFirmwareLimit(since.AddSeconds(-2));
            lock (wheaSeen)
            {
                if (Thread.VolatileRead(ref wheaRun) != run) return;      // mezitím začal jiný test
                if (list != null)
                    foreach (EventNote n in list)
                        if (n.IsHardwareError && n.Time.ToUniversalTime() >= since.AddSeconds(-1) && wheaSeen.Add(n.RecordId)) wheaQueue.Enqueue(n);
                if (limits != null)
                    foreach (EventNote n in limits)
                        if (n.IsFirmwareLimit && n.Time.ToUniversalTime() >= since.AddSeconds(-1) && fwSeen.Add(n.RecordId)) fwQueue.Enqueue(n);
            }
        }

        /// <summary>
        /// Procesory, na kterých Windows tomuto programu dovolují běžet. Když někdo programu omezí afinitu
        /// (Správce úloh, start /affinity, nástroje výrobce), vlákno testu se na zakázaný procesor připoutat
        /// nedá a všechna by se tísnila na těch povolených: test by hlásil víc zatížených vláken, než kolik
        /// jich opravdu zatěžuje.
        /// </summary>
        static LogicalCpu[] AllowedCpus(LogicalCpu[] cpus)
        {
            try
            {
                if (Native.GetActiveProcessorGroupCount() > 1) return cpus;      // u více skupin procesorů se maska týká jen jedné z nich
                UIntPtr proc, sys;
                if (!Native.GetProcessAffinityMask(Native.GetCurrentProcess(), out proc, out sys)) return cpus;
                ulong mask = proc.ToUInt64();
                if (mask == 0) return cpus;
                List<LogicalCpu> list = new List<LogicalCpu>();
                foreach (LogicalCpu c in cpus)
                    if (c.Number < 64 && (mask >> c.Number & 1) != 0) list.Add(c);
                return list.Count > 0 ? list.ToArray() : cpus;
            }
            catch (Exception) { return cpus; }
        }

        /// <summary>Čas testu. Doba, kdy počítač spal, se do něj nepočítá.</summary>
        TimeSpan RunTime()
        {
            TimeSpan t = runClock.Elapsed - TimeSpan.FromMilliseconds(sleptMs);
            return t.Ticks > 0 ? t : TimeSpan.Zero;
        }

        /// <summary>
        /// Pozná, že počítač během testu spal (zavřené víko notebooku, tlačítko spánku): stopky testu běží
        /// i během spánku, kdežto čas, kdy Windows bděly, ne. Bez toho by test, který většinu doby prospal,
        /// skončil jako řádně doběhlý. Prospaná doba se od času testu odečte a test pokračuje.
        /// </summary>
        void CheckSleep()
        {
            if (awakeStart < 0) return;
            long awake = Native.AwakeMilliseconds();
            if (awake < 0) return;
            long bias = runClock.ElapsedMilliseconds - (awake - awakeStart);      // o kolik stopky předběhly čas, kdy počítač bděl
            long gap = bias - lastBias;
            lastBias = bias;
            if (gap < 2000) return;
            sleptMs += gap;
            Log(string.Format(L.T("⚠  Počítač během testu spal: {0}. Tato doba se do času testu nepočítá; test pokračuje.",
                                  "⚠  The computer was asleep during the test: {0}. That time is not counted in the test time; the test continues."), Fmt.Duration(TimeSpan.FromMilliseconds(gap))));
        }

        /// <summary>
        /// Zapíše řádek rovnou do protokolu na disku. Volají to vlákna testu ve chvíli, kdy najdou chybu:
        /// nestabilní počítač může hned potom zamrznout a okno by chybu zapsat nestihlo.
        /// Vrací zapsaný řádek, nebo null, když protokol na disku není.
        /// </summary>
        string WriteNow(DateTime time, string text)
        {
            RunLog rl = runLog;
            if (rl == null || !rl.Open) return null;
            string line = time.ToString("HH:mm:ss") + "  " + text;
            rl.Line(line);
            return line;
        }

        static string CpuErrorText(CpuError e)
        {
            string tail = e.Injected ? "  " + L.T("[uměle vložená chyba]", "[artificially injected error]") : "";
            if (e.Index >= 0)
                return string.Format(L.T("✖  CHYBA VE VELKÝCH DATECH – vlákno na {0}: neshod v bloku: {1}, první na pozici {2}: správně {3}, přečteno {4}. Příčinou může být jádro procesoru, řadič paměti i sama paměť RAM.",
                                         "✖  ERROR IN LARGE DATA – thread on {0}: mismatches in the block: {1}, the first at position {2}: expected {3}, read {4}. The cause may be the processor core, the memory controller or the RAM itself."),
                                     CoreName(e.Cpu), e.Count, e.Index, Fmt.Hex(e.Expected), Fmt.Hex(e.Actual)) + tail;
            return string.Format(L.T("✖  CHYBA PROCESORU – {0}: výpočet „{1}“ vyšel špatně – správně {2}, vyšlo {3}", "✖  CPU ERROR – {0}: the “{1}” calculation gave a wrong result – expected {2}, got {3}"),
                                 CoreName(e.Cpu), e.Kernel, Fmt.Hex(e.Expected), Fmt.Hex(e.Actual)) + tail;
        }

        static string RamErrorText(RamError e)
        {
            string again = e.Reread == e.Expected ? L.T("už správná hodnota", "the correct value now")
                         : e.Reread == e.Actual ? L.T("znovu stejná chyba", "the same error again")
                         : string.Format(L.T("jiná hodnota {0}", "a different value {0}"), Fmt.Hex(e.Reread));
            return string.Format(L.T("✖  CHYBA PAMĚTI – adresa {0}: zapsáno {1}, přečteno {2}, liší se bity: {3}; vzor „{4}“, průchod {5}, vlákno {6}; při druhém čtení {7}",
                                     "✖  RAM ERROR – address {0}: written {1}, read {2}, differing bits: {3}; pattern “{4}”, pass {5}, thread {6}; on the second read {7}"),
                                 Fmt.Hex(e.Address), Fmt.Hex(e.Expected), Fmt.Hex(e.Actual), Report.BitList(e.Expected ^ e.Actual), e.Pattern, e.Pass, e.Thread, again) +
                   (e.Injected ? "  " + L.T("[uměle vložená chyba]", "[artificially injected error]") : "");
        }

        /// <summary>Chyba testu do okna; na disk ji zapsalo už vlákno testu (když ne, zapíše se teď).</summary>
        void LogError(string writtenLine, DateTime time, string text)
        {
            if (writtenLine != null) txtLog.AppendText(writtenLine + "\r\n");
            else
            {
                string line = time.ToString("HH:mm:ss") + "  " + text;
                txtLog.AppendText(line + "\r\n");
                if (runLog != null) runLog.Line(line);
            }
        }

        void BeginStop(bool timeUp)
        {
            if (!running || stopping) return;
            stopping = true;
            Native.Restart(stopClock);
            completed = timeUp;
            stopElapsed = timeUp ? runLimit : RunTime();
            if (cpu != null) cpu.Stop();
            if (ram != null) ram.Stop();
            wheaStop = true;
            SetStatus(L.T("Zastavuji test a uvolňuji paměť…", "Stopping the test and releasing memory…"), Theme.Muted, false);
            UpdateButtons();
        }

        static string CoreName(LogicalCpu c)
        {
            return string.Format(L.T("{0} (jádro {1})", "{0} (core {1})"), c.Name, c.Core);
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
                    errorLogged = true;
                    if (e.Injected) injectedSeen = true;
                    LogError(e.Line, e.Time, e.Line != null ? null : CpuErrorText(e));
                }
                bool changed = false;
                for (int i = 0; i < ct.Cpus.Length; i++)
                {
                    int idx = ct.Cpus[i].Index, n = ct.Errors[i];
                    if (errorCounts[idx] != n) { errorCounts[idx] = n; changed = true; }
                    if (n > 50 && !cpuLogFull)
                    {
                        cpuLogFull = true;
                        Log("   " + L.T("Další chyby téhož vlákna procesoru se už nevypisují, jen počítají.", "Further errors of the same processor thread are no longer listed, only counted."));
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
                    errorLogged = true;
                    if (e.Injected) injectedSeen = true;
                    LogError(e.Line, e.Time, e.Line != null ? null : RamErrorText(e));
                }
                if (rt.ErrorCount > 200 && !ramLogFull)
                {
                    ramLogFull = true;
                    Log("   " + L.T("Další chyby paměti se už nevypisují, jen počítají.", "Further memory errors are no longer listed, only counted."));
                }
            }

            EventNote w;
            while (wheaQueue.TryDequeue(out w))
            {
                wheaCount++;
                Log(L.T("⚠  WINDOWS ZAZNAMENAL HARDWAROVOU CHYBU – ", "⚠  WINDOWS LOGGED A HARDWARE ERROR – ") + w.Describe());
            }
            while (fwQueue.TryDequeue(out w))
            {
                fwLimitCount++;
                if (fwLimitCount > 3) continue;       // Windows zapisuje záznam za každý procesor zvlášť
                Log(L.T("▼  WINDOWS ZAPSAL OMEZENÍ PROCESORU – ", "▼  WINDOWS LOGGED A PROCESSOR LIMIT – ") + w.Describe());
                if (fwLimitCount == 3) Log("   " + L.T("Další takové záznamy se už nevypisují, jen počítají.", "Further such records are no longer listed, only counted."));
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
                    Log(string.Format(L.T("Paměť přidělena: {0}, z toho zamknuto v RAM {1} (trvalo to {2} s)", "Memory allocated: {0}, of which locked in RAM {1} (it took {2} s)"),
                                      Fmt.Mem(got), Fmt.Mem(locked), runClock.Elapsed.TotalSeconds.ToString("0.0")));
                    if (got < rt.RequestedBytes)
                        Log("   " + L.T("Windows přidělila méně paměti, než bylo požadováno", "Windows provided less memory than requested") + (rt.AllocError != 0 ? " – " + Native.ErrorText(rt.AllocError) : "") + "." +
                            (IntPtr.Size == 4 ? " " + L.T("Program běží jako 32bitový a víc se do jeho adresního prostoru nevešlo; testuje se to, co přiděleno bylo.",
                                                          "The program runs as 32-bit and no more fitted into its address space; what was allocated is being tested.") : ""));
                    if (locked < got)
                        Log("   " + L.T("Část paměti se nepodařilo zamknout", "Part of the memory could not be locked") +
                            (rt.LockError != 0 ? " – " + Native.ErrorText(rt.LockError) : rt.QuotaError != 0 ? " – " + Native.ErrorText(rt.QuotaError) : "") +
                            ". " + L.T("Windows ji mohou během testu odložit na disk; test pak poběží pomaleji a zatíží i disk.", "Windows may page it out to disk during the test; the test then runs slower and also loads the disk."));
                }
            }
            CpuTest ct = cpu;
            if (ct != null && !cpuNotesLogged && runClock.ElapsedMilliseconds > 1500)
            {
                cpuNotesLogged = true;
                if (ct.PinFailed)
                    Log("   " + L.T("Některé vlákno testu se nepodařilo připoutat k jeho procesoru; chybu pak nelze spolehlivě připsat konkrétnímu jádru.", "A test thread could not be pinned to its processor; an error then cannot be reliably attributed to a specific core."));
                if (ct.BigFailed)
                    Log("   " + L.T("Na velká data se nepodařilo získat paměť; vlákno počítá jen úlohy s malými daty.", "Memory for the large data could not be obtained; the thread computes only the small-data tasks."));
            }
        }

        string RunHeadline(TimeSpan elapsed)
        {
            string mode = useCpu && useRam ? L.T("procesor i paměť", "CPU and RAM") : useCpu ? L.T("procesor", "CPU") : L.T("paměť RAM", "RAM");
            return runLimit.Ticks > 0
                ? string.Format(L.T("Běží test ({0}):  {1} z {2}", "Test running ({0}):  {1} of {2}"), mode, Fmt.Duration(elapsed), Fmt.Duration(runLimit))
                : string.Format(L.T("Běží test ({0}):  {1}, do zastavení", "Test running ({0}):  {1}, until stopped"), mode, Fmt.Duration(elapsed));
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
                    SetStatus(RunHeadline(elapsed) + "   ·   " + string.Format(L.T("✖ NALEZENY CHYBY – procesor: {0}, paměť: {1}", "✖ ERRORS FOUND – CPU: {0}, RAM: {1}"), cpuErrors.ToString("N0"), ramErrors.ToString("N0")), Theme.Bad, true);
                else if (wheaCount > 0)
                    SetStatus(RunHeadline(elapsed) + "   ·   " + string.Format(L.T("⚠ Windows zaznamenala hardwarové chyby (WHEA): {0}", "⚠ Windows logged hardware errors (WHEA): {0}"), wheaCount), Theme.Warn, true);
                else
                    SetStatus(RunHeadline(elapsed) + "   ·   " + L.T("zatím bez chyb", "no errors so far"), Theme.Text, true);
            }

            if (ct != null)
            {
                string now;
                if (ct.Load == CpuLoad.Light)
                {
                    int active = ct.LightActive;
                    now = active >= 0 ? string.Format(L.T("lehká zátěž, počítá {0}", "light load, {0} is computing"), ct.Cpus[active].Name) : L.T("lehká zátěž, pauza", "light load, pause");
                }
                else now = ct.BigPhase ? L.T("velká data", "large data") : L.T("největší zahřátí", "maximum heat") + (Kernels.AvxAvailable ? " (AVX)" : "");
                lblAdvice.Text = string.Format(L.T("Test procesoru: {0}, právě {1}   ·   ověřených výpočtů {2}   ·   chyb {3}", "CPU test: {0}, now {1}   ·   verified calculations {2}   ·   errors {3}"),
                                               Fmt.Threads(ct.Cpus.Length), now, ct.TotalBlocks.ToString("N0"), cpuErrors.ToString("N0"));
            }
            else lblAdvice.Text = "";

            if (rt != null)
            {
                if (rt.Allocating)
                    lblRamStatus.Text = string.Format(L.T("Test paměti: zabírám paměť… {0} z {1}", "RAM test: taking memory… {0} of {1}"), Fmt.Mem(rt.AllocatedBytes), Fmt.Mem(rt.RequestedBytes));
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
                    lblRamStatus.Text = string.Format(L.T("Test paměti: {0} ({1} % instalované)   ·   průchod {2}, krok {3}: {4}   ·   zapsáno a ověřeno {5}   ·   {6} GB/s   ·   chyb {7}",
                                                          "RAM test: {0} ({1} % of installed)   ·   pass {2}, step {3}: {4}   ·   written and verified {5}   ·   {6} GB/s   ·   errors {7}"),
                                                      Fmt.Mem(rt.AllocatedBytes), (100.0 * rt.AllocatedBytes / Math.Max(1, SysInfo.InstalledBytes)).ToString("0"), rt.Passes + 1,
                                                      rt.CurrentSweep + "/" + RamTest.SweepsPerPass, rt.CurrentPattern, Fmt.Mem(swept), (ramSpeed / Fmt.GB).ToString("0.0"), ramErrors.ToString("N0"));
                }
            }
            else lblRamStatus.Text = "";

            Color rc = bad ? Theme.Bad : wheaCount > 0 ? Theme.Warn : Theme.Accent;
            tileResult.Set(L.T("Výsledek", "Result"), bad ? L.T("Chyby", "Errors") : L.T("Běží", "Running"),
                bad ? L.T("počítač není stabilní", "the computer is not stable") : wheaCount > 0 ? L.T("Windows hlásí chyby WHEA", "Windows reports WHEA errors") : L.T("zatím bez chyb", "no errors so far"), rc, rc);
            tileTime.Set(L.T("Čas testu", "Test time"), Fmt.Duration(elapsed),
                runLimit.Ticks > 0 ? string.Format(L.T("zbývá {0}", "remaining {0}"), Fmt.Duration(runLimit - elapsed)) : L.T("do zastavení", "until stopped"), Theme.Accent, Theme.Text);
            SetErrorsTile(cpuErrors, ramErrors, wheaCount);
        }

        void LogStatus(TimeSpan elapsed)
        {
            StringBuilder s = new StringBuilder();
            s.Append(string.Format(L.T("Stav po {0}:", "Status after {0}:"), Fmt.Duration(elapsed)) + " ");
            Sample m = last;
            if (m != null)
            {
                s.Append(string.Format(L.T("vytížení procesoru {0} %", "CPU load {0} %"), m.Total.ToString("0")));
                if (!double.IsNaN(m.Mhz)) s.Append(", " + Fmt.Ghz(m.Mhz));
                s.Append(", " + string.Format(L.T("paměť obsazena z {0} %", "memory in use {0} %"), m.MemPercent.ToString("0")));
                s.Append(", " + (double.IsNaN(m.TempC) ? L.T("teplota není k dispozici", "temperature not available") : string.Format(L.T("teplota {0} °C", "temperature {0} °C"), m.TempC.ToString("0.0"))));
            }
            if (cpu != null)
                s.Append("; " + string.Format(L.T("procesor: ověřeno výpočtů {0}, chyb {1}", "CPU: verified {0} calculations, errors {1}"), cpu.TotalBlocks.ToString("N0"), cpu.TotalErrors.ToString("N0")));
            if (ram != null)
                s.Append("; " + (ram.Allocating
                    ? string.Format(L.T("paměť: přiděluje se, chyb {0}", "RAM: being allocated, errors {0}"), ram.ErrorCount.ToString("N0"))
                    : string.Format(L.T("paměť: průchod {0}, krok {1}, ověřeno {2}, chyb {3}", "RAM: pass {0}, step {1}, verified {2}, errors {3}"),
                                    ram.Passes + 1, ram.CurrentSweep + "/" + RamTest.SweepsPerPass, Fmt.Mem(ram.SweptBytes), ram.ErrorCount.ToString("N0"))));
            s.Append("; WHEA " + wheaCount);
            Log(s.ToString());
        }

        void TickRun()
        {
            if (!stopping) CheckSleep();
            TimeSpan elapsed = stopping ? stopElapsed : RunTime();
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
                else if (stopOnError && errorLogged)      // až když je chyba vypsaná v protokolu, aby zpráva o zastavení přišla po ní
                {
                    stoppedOnError = true;
                    Log(L.T("Test našel chybu a zastavuje se, protože je zapnuta volba „Zastavit při první chybě“.", "The test found an error and is stopping, because the “Stop at the first error” option is on."));
                    BeginStop(false);
                }
                else if (opt.StopAfter >= 0 && runClock.Elapsed.TotalSeconds >= opt.StopAfter) BeginStop(false);      // vývojový přepínač: totéž co tlačítko Zastavit
                else if (ram != null && !ram.Allocating && ram.AllocatedBytes == 0) BeginStop(false);
                else if (runLimit.Ticks > 0 && RunTime() >= runLimit) BeginStop(true);
            }
            if (stopping && (cpu == null || cpu.Done) && (ram == null || ram.Done)) Finish();
        }

        void Finish()
        {
            DrainErrors();
            PollWhea(wheaRun);  // Windows zapisuje události se zpožděním – ještě jednou se podívat
            DrainErrors();

            RunSummary r = new RunSummary();
            r.UseCpu = useCpu; r.UseRam = useRam;
            r.Started = runStarted;
            r.Elapsed = stopElapsed;
            r.Limit = runLimit;
            r.Completed = completed;
            r.Injected = injectedSeen;
            r.Failure = failure;
            r.StoppedOnError = stoppedOnError;
            r.WheaEvents = wheaCount;
            r.LogPath = runLogPath;
            r.AvgLoad = loadSamples > 0 ? (float)(sumLoad / loadSamples) : 0f;
            r.MinMhz = minMhz; r.MaxMhz = maxMhz; r.MaxTemp = maxTemp; r.MinTemp = minTemp;
            r.Slept = TimeSpan.FromMilliseconds(sleptMs);
            r.MinPerfLimit = minLimit; r.LimitSeconds = limitSeconds; r.FirmwareLimitEvents = fwLimitCount;
            r.HasBattery = hadBattery; r.OnBattery = ranOnBattery;
            if (cpu != null)
            {
                r.CpuThreads = cpu.Cpus.Length;
                r.Load = cpu.Load;
                r.Avx = Kernels.AvxAvailable;
                r.CpuBlocks = cpu.TotalBlocks;
                r.CpuErrors = cpu.TotalErrors;
                r.CpuBigErrors = cpu.BigErrors;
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

            Log(L.T("Test skončil.", "The test has ended.") + " " + r.Headline);
            if (r.UseCpu)
                Log("   " + string.Format(L.T("Procesor: ověřených výpočtů {0}, chyb {1}", "CPU: calculations verified {0}, errors {1}"), r.CpuBlocks.ToString("N0"), r.CpuErrors.ToString("N0")) +
                    (r.BadCpus.Length > 0 ? " – " + string.Format(L.T("chybující vlákna: {0}", "failing threads: {0}"), r.BadCpus) : "") +
                    (r.CpuBigErrors > 0 ? "; " + RunSummary.BigErrorsNote(r.CpuBigErrors) : ""));
            if (r.UseRam && r.RamBytes > 0)
                Log("   " + string.Format(L.T("Paměť: testováno {0}, úplných průchodů {1}, zapsáno a ověřeno {2}, chyb {3}", "RAM: tested {0}, complete passes {1}, written and verified {2}, errors {3}"),
                                          Fmt.Mem(r.RamBytes), r.RamPasses, Fmt.Mem(r.RamSwept), r.RamErrors.ToString("N0")) +
                    (r.RamErrors > 0 ? " – " + string.Format(L.T("lišící se bity: {0}", "differing bits: {0}"), Report.BitList(r.RamBadBits)) : ""));
            Log("   " + string.Format(L.T("Vytížení procesoru průměrně {0} %", "Average CPU load {0} %"), r.AvgLoad.ToString("0")) + r.FrequencyNote + ", " +
                (double.IsNaN(r.MaxTemp) ? L.T("teplotu Windows neposkytují", "temperature not provided by Windows")
                    : string.Format(L.T("teplota nejvýše {0} °C", "temperature at most {0} °C"), r.MaxTemp.ToString("0.0")) + (r.TempFrozen ? " (" + RunSummary.FrozenNote + ")" : "")) +
                ", " + string.Format(L.T("události WHEA: {0}", "WHEA events: {0}"), r.WheaEvents));
            if (r.LimitText.Length > 0) Log("   " + r.LimitText);
            Log("   " + r.Scope);
            Log("   " + r.Advice);
            if (opt.StopAfter >= 0)
                Log(string.Format(L.T("VÝVOJOVÝ PŘEPÍNAČ --stopafter: od pokynu Zastavit do konce testu a uvolnění paměti uplynulo {0} ms",
                                  "DEVELOPMENT SWITCH --stopafter: from the Stop command to the end of the test and release of memory it took {0} ms"), stopClock.ElapsedMilliseconds));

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
                try
                {
                    File.WriteAllText(opt.DoneShot + ".txt", Report.Build(summary, txtLog.Text), new UTF8Encoding(true));
                    File.WriteAllText(opt.DoneShot + ".fit.txt", FitReport(), new UTF8Encoding(true));
                }
                catch (Exception) { }
            }
            if (opt.ExitWhenDone) { forceClose = true; Close(); }
        }

        // ------------------------------------------------------------------ zpráva, zavření, vývojové pomůcky

        /// <summary>Pracovní plocha obrazovky, na které okno je (nebo zadaná vývojovým přepínačem --workarea).</summary>
        Rectangle WorkArea()
        {
            return opt.WorkW > 0 && opt.WorkH > 0 ? new Rectangle(0, 0, opt.WorkW, opt.WorkH) : Screen.FromControl(this).WorkingArea;
        }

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
                    ? L.T("Windows se vypínají nebo odhlašují uživatele – test byl ukončen.", "Windows is shutting down or signing the user out – the test was ended.")
                    : L.T("Program byl zavřen během testu.", "The program was closed during the test."));
                Finish();
            }
        }

        /// <summary>
        /// Přepnutí jazyka: okno se zavře a hned otevře znovu v novém jazyce. Výsledek posledního testu,
        /// protokol i nastavení se předají dál, takže se o ně nepřijde.
        /// </summary>
        void ChangeLanguage(string code)
        {
            if (code == L.Code || running) return;
            L.Set(code);
            L.Save();
            Rebuild();
        }

        /// <summary>Uloží zvolený vzhled ("system", "light", "dark") a je-li jiný než dosud, postaví okno znovu.</summary>
        void ChangeTheme(string mode)
        {
            if (closing || forceClose || running) return;
            Settings.Set("theme", mode);        // nejde-li volbu uložit, platí jen pro toto spuštění
            bool was = Theme.Dark;
            Theme.Init(mode);
            if (Theme.Dark != was) Rebuild();
        }

        /// <summary>Windows přepnuly světlý a tmavý režim a program se jimi řídí: okno se postaví znovu. Během testu se nic nemění.</summary>
        void FollowWindowsTheme()
        {
            if (closing || forceClose || running || !CanFocus || Theme.Mode != "system") return;
            if (Theme.SystemDark() == Theme.Dark) return;
            Theme.Init("system");
            Rebuild();
        }

        /// <summary>Nabídka vzhledu; zvolená položka vzhled změní, až nabídka zmizí.</summary>
        ContextMenuStrip NewThemeMenu()
        {
            return ThemeMenu.Build(delegate(string mode)
            {
                if (IsHandleCreated && !closing) BeginInvoke((MethodInvoker)delegate { ChangeTheme(mode); });
            });
        }

        void ShowThemeMenu()
        {
            ContextMenuStrip menu = NewThemeMenu();
            menu.Closed += delegate
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate { menu.Dispose(); });
            };
            menu.Show(btnTheme, new Point(btnTheme.Width, btnTheme.Height), ToolStripDropDownDirection.BelowLeft);
        }

        /// <summary>
        /// Vývojová pomůcka --thememenu: nabídku vzhledu vykreslí do obrázku, aniž ji otevře na obrazovce, a zvolí v ní položku
        /// stejnou cestou jako kliknutí uživatele (volba se uloží). Vrací false, když volba neexistuje.
        /// </summary>
        bool TryThemeMenu(string pick, string png, MethodInvoker then)
        {
            int index = Array.IndexOf(ThemeMenu.Modes, pick);
            if (index < 0) return false;
            ContextMenuStrip menu = NewThemeMenu();
            try
            {
                IntPtr handle = menu.Handle;        // okno nabídky vznikne, ale neukáže se
                menu.PerformLayout();
                using (Bitmap bmp = new Bitmap(Math.Max(1, menu.Width), Math.Max(1, menu.Height)))
                {
                    menu.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
                    bmp.Save(png, ImageFormat.Png);
                }
            }
            catch (Exception) { }
            menu.Items[index].PerformClick();
            BeginInvoke((MethodInvoker)delegate { menu.Dispose(); then(); });       // až po změně vzhledu, kterou položka objednala
            return true;
        }

        /// <summary>Windows touto zprávou oznamují změnu nastavení; „ImmersiveColorSet“ je přepnutí světlého a tmavého režimu.</summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x001A && m.LParam != IntPtr.Zero && Theme.Mode == "system" && !closing && IsHandleCreated)      // WM_SETTINGCHANGE
            {
                string what = null;
                try { what = System.Runtime.InteropServices.Marshal.PtrToStringUni(m.LParam); } catch (Exception) { }
                if (what == "ImmersiveColorSet") BeginInvoke((MethodInvoker)delegate { FollowWindowsTheme(); });
            }
            base.WndProc(ref m);
        }

        /// <summary>Zavře okno a nechá ho otevřít znovu se stejným nastavením, výsledkem a protokolem (jiný jazyk nebo vzhled).</summary>
        void Rebuild()
        {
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
            st.StopOnError = chkStopOnError.Checked;
            st.RamAuto = ramAuto;
            st.RamMb = numRam.Value;
            st.ErrorCounts = errorCounts;
            st.ModulesLogged = modulesLogged;
            // Grafy: poslední minuta měření, aby nové okno nezačínalo s prázdnými grafy.
            st.CpuHist = cpuHist.ToArray();
            st.RamHist = ramHist.ToArray();
            st.MhzHist = mhzHist.ToArray();
            st.TopMhz = topMhz;
            st.CoreHist = grid.SaveHistory(out st.CoreSamples);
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
            chkStopOnError.Checked = st.StopOnError;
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
            if (st.CpuHist != null && st.RamHist != null && st.MhzHist != null)
            {
                cpuHist.AddRange(st.CpuHist);
                ramHist.AddRange(st.RamHist);
                mhzHist.AddRange(st.MhzHist);
                topMhz = st.TopMhz;
                chCpu.SetPoints(ToPoints(cpuHist));
                chCpu.SetPoints2(FreqPoints());
                chRam.SetPoints(ToPoints(ramHist));
            }
            grid.LoadHistory(st.CoreHist, st.CoreSamples);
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
                cbLoad.SelectedIndex = l == "heat" ? 1 : l == "big" ? 2 : l == "light" ? 3 : 0;
            }
            if (opt.StopOnError) chkStopOnError.Checked = true;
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
                    // Kontrola, že se texty do okna vešly, pro obě podoby: bez upozornění na baterii a s ním (ta je nejdelší).
                    string fit = "";
                    foreach (bool battery in new bool[] { false, true })
                    {
                        using (StartConfirmDialog probe = new StartConfirmDialog(true, true, (long)numRam.Value * Fmt.MB, battery, k, WorkArea()))
                            fit += "language " + L.Code + ", dialog " + (battery ? "with" : "without") + " the battery warning: " + probe.FitReport + "\r\n";
                    }
                    try { File.WriteAllText(opt.DialogShot + ".fit.txt", fit, new UTF8Encoding(true)); }
                    catch (Exception) { }
                    using (StartConfirmDialog dlg = new StartConfirmDialog(true, true, (long)numRam.Value * Fmt.MB, true, k, WorkArea()))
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
                    if (opt.SwitchTheme && !running)
                    {
                        // Vývojová pomůcka: místo snímku přepnout vzhled (bez uložení); snímek pořídí až znovu otevřené okno.
                        opt.SwitchTheme = false;
                        Theme.Init(Theme.Dark ? "light" : "dark");
                        Rebuild();
                        return;
                    }
                    if (opt.ThemeMenu != null && !running)
                    {
                        // Vývojová pomůcka: zvolit vzhled v nabídce. Postaví-li se okno znovu, snímek pořídí až to nové;
                        // jinak (vzhled se nezměnil) ho po další prodlevě pořídí toto okno.
                        string pick = opt.ThemeMenu;
                        opt.ThemeMenu = null;
                        if (TryThemeMenu(pick, opt.Shot + ".menu.png", delegate { if (!forceClose && !closing) t.Start(); })) return;
                    }
                    if (opt.SwitchLang)
                    {
                        // Vývojová pomůcka: místo snímku přepnout jazyk; snímek pořídí až znovu otevřené okno.
                        opt.SwitchLang = false;
                        ChangeLanguage(opt.SwitchTo ?? (L.Czech ? "en" : "cs"));
                        return;
                    }
                    Refresh();
                    SaveShot(opt.Shot);
                    try
                    {
                        File.WriteAllText(opt.Shot + ".txt", txtLog.Text, new UTF8Encoding(true));
                        File.WriteAllText(opt.Shot + ".fit.txt", FitReport(), new UTF8Encoding(true));
                    }
                    catch (Exception) { }
                    if (opt.ExitAfterShot) { forceClose = true; Close(); }
                };
                t.Start();
            }
        }
    }

    /// <summary>Co se přenáší do znovu otevřeného okna při přepnutí jazyka nebo vzhledu.</summary>
    internal sealed class SessionState
    {
        public string Log;
        public RunSummary Summary;
        public UnfinishedRun Unfinished;
        public bool BannerDismissed, RamAuto, ModulesLogged, StopOnError;
        public Rectangle Bounds;
        public FormWindowState WindowState;
        public int Tab, Mode, Duration, Load, Threads;
        public decimal RamMb;
        public int[] ErrorCounts;
        public float[] CpuHist, RamHist, MhzHist;   // historie grafů za poslední minutu
        public double TopMhz;
        public float[][] CoreHist;                  // historie vytížení jednotlivých logických procesorů
        public int CoreSamples;
    }
}
