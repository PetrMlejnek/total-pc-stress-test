using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TotalPcStressTest
{
    /// <summary>Dlaždice s jedním velkým údajem (výsledek, čas, chyby, procesor, paměť, teplota).</summary>
    internal sealed class Tile : Control
    {
        string title = "", value = "", sub = "";
        Color accent = Theme.Gray, valueColor = Theme.Text;
        // Velký údaj se má vejít celý: delší slovo (v jiných jazycích) dostane menší písmo.
        readonly Font[] valueFonts = { Theme.NewFont("Segoe UI Semibold", 19f), Theme.NewFont("Segoe UI Semibold", 16f),
                                       Theme.NewFont("Segoe UI Semibold", 13.5f), Theme.NewFont("Segoe UI Semibold", 11.5f) };
        const TextFormatFlags Measure = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        // Nadpis a spodní řádek: běžné písmo, a když se text nevejde (delší překlad, úzké okno), o stupeň menší.
        readonly Font smallFont = Theme.NewFont("Segoe UI", 8.25f), tinyFont = Theme.NewFont("Segoe UI", 7.5f);

        public Tile()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public void Set(string newTitle, string newValue, string newSub, Color newAccent, Color newValueColor)
        {
            if (newTitle == title && newValue == value && newSub == sub && newAccent == accent && newValueColor == valueColor) return;
            title = newTitle; value = newValue; sub = newSub; accent = newAccent; valueColor = newValueColor;
            Invalidate();
        }

        static int TextWidth(Graphics g, string text, Font font)
        {
            return TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue), Measure).Width;
        }

        /// <summary>
        /// Jen pro zkoušky: vešel by se text na tuto dlaždici? Druh je 0 = nadpis, 1 = velký údaj (i nejmenším písmem),
        /// 2 = spodní řádek. Hlídá i texty, které se zrovna neukazují (jiný výsledek testu, jiný stav měření).
        /// </summary>
        public bool Holds(int kind, string text)
        {
            using (Graphics g = CreateGraphics())
            {
                float k = g.DpiX / 96f * Theme.Zoom;
                int w = Width - (int)(16 * k) - (int)(8 * k);
                return TextWidth(g, text, kind == 1 ? valueFonts[valueFonts.Length - 1] : tinyFont) <= w;
            }
        }

        /// <summary>Jen pro zkoušky: které texty dlaždice se nevešly celé (prázdný text = vešlo se vše).</summary>
        public string FitProblem()
        {
            using (Graphics g = CreateGraphics())
            {
                float k = g.DpiX / 96f * Theme.Zoom;
                int w = Width - (int)(16 * k) - (int)(8 * k);
                string[] lines = sub.Split('\n');
                string shortest = lines[lines.Length - 1];
                string p = "";
                if (TextWidth(g, title, tinyFont) > w) p += " title \"" + title + "\"";
                if (TextWidth(g, value, valueFonts[valueFonts.Length - 1]) > w) p += " value \"" + value + "\"";
                if (TextWidth(g, shortest, tinyFont) > w) p += " line \"" + shortest + "\"";
                return p.Length == 0 ? "" : "Tile (text width " + w + ") is cut:" + p;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float k = g.DpiX / 96f * Theme.Zoom;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush b = new SolidBrush(Theme.Card)) g.FillRectangle(b, r);
            using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, r);
            using (SolidBrush b = new SolidBrush(accent)) g.FillRectangle(b, 0, 0, (int)(5 * k), Height);

            int x = (int)(16 * k);
            int w = Width - x - (int)(8 * k);
            TextFormatFlags f = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding |
                                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, title, TextWidth(g, title, smallFont) <= w ? smallFont : tinyFont, new Rectangle(x, (int)(7 * k), w, (int)(18 * k)), Theme.Muted, f);
            Font valueFont = valueFonts[valueFonts.Length - 1];
            foreach (Font font in valueFonts)
            {
                if (TextWidth(g, value, font) > w) continue;
                valueFont = font;
                break;
            }
            int lower = (valueFonts[0].Height - valueFont.Height) * 4 / 5;        // menší písmo zůstane na stejné základní lince
            TextRenderer.DrawText(g, value, valueFont, new Rectangle(x - (int)(1 * k), (int)(22 * k) + lower, w, (int)(42 * k)), valueColor, f);
            // Spodní řádek smí mít víc znění oddělených znakem nového řádku, od nejdelšího po nejkratší:
            // vypíše se první, které se do dlaždice vejde (úzké okno na obrazovce 1024 × 768). Když se běžným
            // písmem nevejde žádné, zkusí se totéž menším písmem; teprve pak skončí nejkratší znění výpustkou.
            string[] variants = sub.Split('\n');
            string line = variants[variants.Length - 1];
            Font lineFont = tinyFont;
            bool found = false;
            foreach (Font font in new Font[] { smallFont, tinyFont })
            {
                foreach (string variant in variants)
                {
                    if (found || TextWidth(g, variant, font) > w) continue;
                    line = variant; lineFont = font; found = true;
                }
            }
            TextRenderer.DrawText(g, line, lineFont, new Rectangle(x, Height - (int)(24 * k) + (smallFont.Height - lineFont.Height) * 4 / 5, w, (int)(18 * k)), Theme.Muted, f);
        }
    }

    /// <summary>Jednoduchý čárový graf s výplní, podobný grafům ve Správci úloh.</summary>
    internal sealed class ChartControl : Control
    {
        PointF[] points = new PointF[0];
        PointF[] points2 = new PointF[0];       // druhá čára bez výplně (frekvence procesoru)
        readonly Font labelFont = Theme.NewFont("Segoe UI", 7.5f);

        public float XMin = 0, XMax = 59, YMin = 0, YMax = 100;
        public Color LineColor = Theme.Accent;
        public Color Line2Color = Theme.Hot;
        public string EmptyText = "";

        public ChartControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }

        public void SetPoints(PointF[] p)
        {
            points = p ?? new PointF[0];
            Invalidate();
        }

        public void SetPoints2(PointF[] p)
        {
            points2 = p ?? new PointF[0];
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float k = g.DpiX / 96f * Theme.Zoom;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            int left = (int)(38 * k), pad = (int)(5 * k);
            Rectangle plot = new Rectangle(left, pad, Width - left - pad, Height - 2 * pad);
            if (plot.Width < 20 || plot.Height < 20) return;
            using (SolidBrush b = new SolidBrush(Theme.Card)) g.FillRectangle(b, plot);

            float ymin = YMin, ymax = YMax;
            PointF[] pts = points;
            float xspan = Math.Max(1e-6f, XMax - XMin), yspan = Math.Max(1e-6f, ymax - ymin);

            using (Pen grid = new Pen(Theme.Grid))
            {
                for (int i = 1; i < 4; i++)
                {
                    int y = plot.Top + plot.Height * i / 4;
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                }
                for (int i = 1; i < 6; i++)
                {
                    int x = plot.Left + plot.Width * i / 6;
                    g.DrawLine(grid, x, plot.Top, x, plot.Bottom);
                }
            }

            TextFormatFlags rf = TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int lw = left - (int)(4 * k), lh = (int)(14 * k);
            TextRenderer.DrawText(g, ymax.ToString("0.#"), labelFont, new Rectangle(0, plot.Top - 2, lw, lh), Theme.Muted, rf | TextFormatFlags.Top);
            TextRenderer.DrawText(g, ((ymin + ymax) / 2).ToString("0.#"), labelFont, new Rectangle(0, plot.Top + plot.Height / 2 - lh / 2, lw, lh), Theme.Muted, rf | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, ymin.ToString("0.#"), labelFont, new Rectangle(0, plot.Bottom - lh + 2, lw, lh), Theme.Muted, rf | TextFormatFlags.Bottom);

            if (pts.Length >= 1)
            {
                PointF[] line = new PointF[Math.Max(2, pts.Length)];
                for (int i = 0; i < pts.Length; i++)
                {
                    float x = plot.Left + (pts[i].X - XMin) / xspan * plot.Width;
                    float y = plot.Bottom - (pts[i].Y - ymin) / yspan * plot.Height;
                    if (x < plot.Left) x = plot.Left;
                    if (x > plot.Right) x = plot.Right;
                    if (y < plot.Top) y = plot.Top;
                    if (y > plot.Bottom) y = plot.Bottom;
                    line[i] = new PointF(x, y);
                }
                if (pts.Length == 1) line[1] = new PointF(line[0].X + 1, line[0].Y);

                PointF[] area = new PointF[line.Length + 2];
                Array.Copy(line, area, line.Length);
                area[line.Length] = new PointF(line[line.Length - 1].X, plot.Bottom);
                area[line.Length + 1] = new PointF(line[0].X, plot.Bottom);
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(38, LineColor))) g.FillPolygon(fill, area);
                using (Pen pen = new Pen(LineColor, 1.6f * k)) { pen.LineJoin = LineJoin.Round; g.DrawLines(pen, line); }
                g.SmoothingMode = old;
            }
            else if (EmptyText.Length > 0)
            {
                TextRenderer.DrawText(g, EmptyText, Font, plot, Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }

            PointF[] pts2 = points2;
            if (pts2.Length >= 2)
            {
                PointF[] line2 = new PointF[pts2.Length];
                for (int i = 0; i < pts2.Length; i++)
                {
                    float x = plot.Left + (pts2[i].X - XMin) / xspan * plot.Width;
                    float y = plot.Bottom - (pts2[i].Y - ymin) / yspan * plot.Height;
                    line2[i] = new PointF(Math.Max(plot.Left, Math.Min(plot.Right, x)), Math.Max(plot.Top, Math.Min(plot.Bottom, y)));
                }
                SmoothingMode old2 = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(Line2Color, 1.4f * k)) { pen.LineJoin = LineJoin.Round; g.DrawLines(pen, line2); }
                g.SmoothingMode = old2;
            }

            using (Pen border = new Pen(Theme.Border)) g.DrawRectangle(border, plot.Left, plot.Top, plot.Width, plot.Height);
        }
    }

    /// <summary>
    /// Mřížka malých grafů, jeden pro každý logický procesor – jako ve Správci úloh.
    /// Vlákno, které spočítalo chybný výsledek, je vyznačené červeně.
    /// </summary>
    internal sealed class CoreGridControl : Control
    {
        const int History = 60;

        LogicalCpu[] cpus = new LogicalCpu[0];
        float[][] hist = new float[0][];
        int samples;
        int[] errors = new int[0];
        bool[] tested = new bool[0];
        readonly Font smallFont = Theme.NewFont("Segoe UI", 7.5f);
        readonly Font boldFont = Theme.NewFont("Segoe UI Semibold", 8.25f);

        public CoreGridControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public void Setup(LogicalCpu[] list)
        {
            cpus = list;
            hist = new float[list.Length][];
            for (int i = 0; i < list.Length; i++) hist[i] = new float[History];
            errors = new int[list.Length];
            tested = new bool[list.Length];
            samples = 0;
            Invalidate();
        }

        /// <summary>Přidá nové měření vytížení všech logických procesorů.</summary>
        public void Push(float[] load)
        {
            if (load == null || load.Length != cpus.Length) return;
            for (int i = 0; i < cpus.Length; i++)
            {
                Array.Copy(hist[i], 1, hist[i], 0, History - 1);
                hist[i][History - 1] = load[i];
            }
            if (samples < History) samples++;
            Invalidate();
        }

        /// <summary>Kopie historie vytížení, aby ji mohlo převzít znovu postavené okno (přepnutí jazyka nebo vzhledu).</summary>
        public float[][] SaveHistory(out int count)
        {
            count = samples;
            float[][] copy = new float[hist.Length][];
            for (int i = 0; i < hist.Length; i++) copy[i] = (float[])hist[i].Clone();
            return copy;
        }

        /// <summary>Vrátí historii uloženou metodou SaveHistory. Nesedí-li počet procesorů, nechá grafy prázdné.</summary>
        public void LoadHistory(float[][] saved, int count)
        {
            if (saved == null || saved.Length != hist.Length) return;
            for (int i = 0; i < saved.Length; i++)
                if (saved[i] == null || saved[i].Length != History) return;
            for (int i = 0; i < saved.Length; i++) Array.Copy(saved[i], hist[i], History);
            samples = Math.Max(0, Math.Min(History, count));
            Invalidate();
        }

        /// <summary>Která vlákna test právě zatěžuje a kolik chyb na nich našel.</summary>
        public void SetState(bool[] newTested, int[] newErrors)
        {
            bool changed = false;
            for (int i = 0; i < cpus.Length; i++)
            {
                bool t = newTested != null && newTested[i];
                int e = newErrors != null ? newErrors[i] : 0;
                if (tested[i] != t || errors[i] != e) { tested[i] = t; errors[i] = e; changed = true; }
            }
            if (changed) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float k = g.DpiX / 96f * Theme.Zoom;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            int n = cpus.Length;
            if (n == 0 || Width < 40 || Height < 30) return;

            // Počet sloupců volíme tak, aby byly grafy přibližně dvaapůlkrát širší než vyšší.
            int cols = 1;
            double best = double.MaxValue;
            for (int c = 1; c <= n; c++)
            {
                int r = (n + c - 1) / c;
                double shape = ((double)Width / c) / ((double)Height / r);
                double score = Math.Abs(Math.Log(shape / 2.5)) + (c * r - n) * 0.1;      // prázdná místa v mřížce vypadají hůř než jiný poměr stran
                if (score < best) { best = score; cols = c; }
            }
            int rows = (n + cols - 1) / cols;
            int gap = (int)(4 * k);
            float cw = (Width - 1 + gap) / (float)cols, ch = (Height - 1 + gap) / (float)rows;      // o bod méně, aby se vešel i pravý a dolní okraj
            bool roomy = ch - gap >= 34 * k && cw - gap >= 86 * k;      // vejde se popisek „CPU 11“ i „100 %“

            TextFormatFlags lf = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            TextFormatFlags rf = TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            SmoothingMode old = g.SmoothingMode;
            for (int i = 0; i < n; i++)
            {
                int col = i % cols, row = i / cols;
                Rectangle cell = new Rectangle((int)(col * cw), (int)(row * ch), (int)((col + 1) * cw) - (int)(col * cw) - gap, (int)((row + 1) * ch) - (int)(row * ch) - gap);
                if (cell.Width < 8 || cell.Height < 8) continue;
                bool bad = errors[i] > 0;
                Color lineColor = bad ? Theme.Bad : tested[i] ? Theme.Accent : Theme.Gray;
                using (SolidBrush b = new SolidBrush(bad ? Theme.BadCell : Theme.Card)) g.FillRectangle(b, cell);

                if (samples > 0)
                {
                    int count = Math.Max(2, samples);
                    PointF[] line = new PointF[count];
                    for (int s = 0; s < count; s++)
                    {
                        int idx = History - count + s;
                        float v = samples == 1 ? hist[i][History - 1] : hist[i][idx];
                        float x = cell.Left + (float)(History - count + s) / (History - 1) * cell.Width;
                        // Když je místo, zůstane nahoře pruh pro popisek – čára grafu pak neprochází číslem.
                        float y = cell.Bottom - v / 100f * (cell.Height - 1 - (roomy ? 18 * k : 0));
                        line[s] = new PointF(x, y);
                    }
                    PointF[] area = new PointF[count + 2];
                    Array.Copy(line, area, count);
                    area[count] = new PointF(line[count - 1].X, cell.Bottom);
                    area[count + 1] = new PointF(line[0].X, cell.Bottom);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(40, lineColor))) g.FillPolygon(fill, area);
                    using (Pen pen = new Pen(lineColor, 1.3f * k)) { pen.LineJoin = LineJoin.Round; g.DrawLines(pen, line); }
                    g.SmoothingMode = old;
                }

                using (Pen border = new Pen(bad ? Theme.Bad : Theme.Border)) g.DrawRectangle(border, cell.Left, cell.Top, cell.Width, cell.Height);

                if (roomy)
                {
                    int pad = (int)(5 * k), th = (int)(16 * k);
                    Rectangle top = new Rectangle(cell.Left + pad, cell.Top + (int)(3 * k), cell.Width - 2 * pad, th);
                    TextRenderer.DrawText(g, cpus[i].Name, smallFont, top, Theme.Muted, lf);
                    string pct = samples > 0 ? hist[i][History - 1].ToString("0") + " %" : "";
                    TextRenderer.DrawText(g, pct, boldFont, top, bad ? Theme.Bad : Theme.Text, rf);
                    if (bad)
                    {
                        Rectangle bottom = new Rectangle(cell.Left + pad, cell.Bottom - th - (int)(2 * k), cell.Width - 2 * pad, th);
                        TextRenderer.DrawText(g, string.Format(L.T("chyby: {0}", "errors: {0}"), errors[i]), boldFont, bottom, Theme.Bad, lf);
                    }
                }
            }
        }
    }

    /// <summary>Upozornění před spuštěním testu: uložit práci, zkontrolovat chlazení.</summary>
    internal sealed class StartConfirmDialog : Form
    {
        /// <summary>
        /// Jen pro zkoušky (--dialogshot): rozměry okna a jeho částí a na konci slovo FITS, nebo DOES NOT FIT,
        /// podle toho, jestli se text i popisky tlačítek vešly celé a okno se vejde na obrazovku.
        /// </summary>
        public readonly string FitReport;

        public StartConfirmDialog(bool cpu, bool ram, long ramBytes, bool onBattery, float k, Rectangle screen)
        {
            Text = L.T("Než test spustíte", "Before you start the test");
            Font = Theme.NewFont("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Card;
            if (Theme.Dark) ForeColor = Theme.Text;
            Theme.DarkTitleBar(this);

            PictureBox pic = new PictureBox();
            pic.Image = SystemIcons.Warning.ToBitmap();
            pic.SizeMode = PictureBoxSizeMode.Zoom;
            pic.SetBounds((int)(18 * k), (int)(18 * k), (int)(36 * k), (int)(36 * k));

            Label title = new Label();
            title.Text = L.T("Nejdřív si uložte rozdělanou práci", "Save your work first");
            title.Font = Theme.NewFont("Segoe UI Semibold", 12f);
            title.ForeColor = Theme.Text;
            title.AutoSize = true;
            title.Location = new Point((int)(66 * k), (int)(20 * k));

            const string gap = "\r\n\r\n";
            Label info = new Label();
            string text = L.T("Nestabilní počítač může během testu zamrznout nebo se sám restartovat. Neuložená práce v ostatních programech by se ztratila – uložte ji a programy raději zavřete.",
                              "An unstable computer may freeze or restart by itself during the test. Unsaved work in other programs would be lost – save it and preferably close those programs.");
            if (onBattery)
                // {0} je stav baterie v závorce s mezerou před ní, nebo nic.
                text += gap + string.Format(L.T("⚠ Počítač teď běží na baterii{0}. Připojte nabíječku: na baterii procesor nejede naplno a test baterii rychle vybije.",
                                                "⚠ The computer is running on battery{0}. Plug in the charger: on battery the processor does not run at full power and the test drains the battery quickly."),
                                            Power.PercentText);
            if (cpu)
                text += gap + L.T("Test zahřeje procesor na maximum. Ujistěte se, že chlazení funguje; notebook připojte k nabíječce a položte na pevnou podložku.",
                                  "The test heats the processor to its maximum. Make sure the cooling works; plug a laptop into its charger and put it on a hard surface.");
            if (ram)
                text += gap + string.Format(L.T("Test zabere téměř všechnu volnou paměť ({0}). Windows a ostatní programy budou po dobu testu reagovat pomaleji.",
                                                "The test takes almost all free memory ({0}). Windows and other programs will respond more slowly while it runs."), Fmt.Mem(ramBytes));
            text += gap + L.T("Protokol se průběžně ukládá na disk. Kdyby počítač během testu zamrzl nebo se restartoval, program při příštím spuštění oznámí, kdy test skončil.",
                              "The log is saved to disk as the test runs. If the computer freezes or restarts during the test, the program will tell you at its next start when the test broke off.");
            info.Text = text;

            Button ok = new ThemedButton();
            ok.Text = L.T("Spustit test", "Start test");
            ok.DialogResult = DialogResult.OK;

            Button cancel = new ThemedButton();
            cancel.Text = L.T("Zrušit", "Cancel");
            cancel.DialogResult = DialogResult.Cancel;

            // Texty jsou v každém jazyce jinak dlouhé: okno se jim přizpůsobí, aby nic nezůstalo uříznuté.
            TextFormatFlags wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
            int left = (int)(66 * k), pad = (int)(18 * k), btnH = (int)(30 * k);
            int cancelW = Math.Max((int)(104 * k), TextRenderer.MeasureText(cancel.Text, Font).Width + (int)(28 * k));
            int okW = Math.Max((int)(130 * k), TextRenderer.MeasureText(ok.Text, Font).Width + (int)(28 * k));
            int titleW = TextRenderer.MeasureText(title.Text, title.Font).Width + (int)(8 * k);
            int wide = Math.Max((int)(496 * k), Math.Max(titleW, okW + (int)(10 * k) + cancelW));
            int infoH = TextRenderer.MeasureText(text, Font, new Size(wide, 0), wrap).Height + (int)(8 * k);
            // Na nízké obrazovce se okno raději rozšíří, než aby se nevešlo na výšku.
            int room = screen.Height - (int)(54 * k) - btnH - 2 * pad - SystemInformation.CaptionHeight - (int)(24 * k);
            while (infoH > room && left + wide + pad + (int)(60 * k) < screen.Width)
            {
                wide += (int)(60 * k);
                infoH = TextRenderer.MeasureText(text, Font, new Size(wide, 0), wrap).Height + (int)(8 * k);
            }
            info.SetBounds(left, (int)(54 * k), wide, infoH);
            ClientSize = new Size(left + wide + pad, info.Bottom + (int)(12 * k) + btnH + pad);
            cancel.SetBounds(ClientSize.Width - pad - cancelW, info.Bottom + (int)(12 * k), cancelW, btnH);
            ok.SetBounds(cancel.Left - (int)(10 * k) - okW, cancel.Top, okW, btnH);

            Controls.Add(pic); Controls.Add(title); Controls.Add(info); Controls.Add(ok); Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            ActiveControl = ok;

            // Kontrola nezávislá na výpočtu výše: kolik místa chtějí samy ovládací prvky.
            int needH = info.GetPreferredSize(new Size(info.Width, 0)).Height;
            int needOk = ok.GetPreferredSize(Size.Empty).Width, needCancel = cancel.GetPreferredSize(Size.Empty).Width;
            bool fits = needH <= info.Height && needOk <= ok.Width && needCancel <= cancel.Width && title.Left + title.PreferredWidth <= ClientSize.Width &&
                        Width <= screen.Width && Height <= screen.Height;
            FitReport = "window " + Width + "x" + Height + " (screen " + screen.Width + "x" + screen.Height + "), text " + info.Width + "x" + info.Height + " needs height " + needH +
                        ", start button " + ok.Width + " needs " + needOk + ", cancel button " + cancel.Width + " needs " + needCancel +
                        ", title needs " + title.PreferredWidth + " of " + (ClientSize.Width - title.Left) + ": " + (fits ? "FITS" : "DOES NOT FIT");
        }
    }
}
