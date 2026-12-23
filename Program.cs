// Escrever na Tela v1.2
// Ferramenta de captura estilo Windows, com desenho livre por cima da tela.
// Codigo compativel com o csc.exe que ja vem no Windows (.NET Framework 4.x).
// Compilar: ver compilar-e-abrir.bat
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace EscreverNaTela
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            // GitHub exige TLS 1.2+; o padrao antigo do .NET Framework pode falhar.
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    internal enum ToolKind
    {
        Pen, Highlight, Line, Arrow, Rect, Ellipse, Text, Eraser
    }

    internal sealed class DrawingState
    {
        public ToolKind Tool = ToolKind.Pen;
        public Color Color = Color.FromArgb(255, 230, 40, 40);
        public float Width = 5f;
        public readonly List<DrawItem> Items = new List<DrawItem>();
    }

    internal sealed class DrawItem
    {
        public ToolKind Tool;
        public Color Color;
        public float Width;
        public float FontSize = 28f;
        public string Text = "";
        public readonly List<PointF> Points = new List<PointF>();

        public DrawItem Clone()
        {
            DrawItem c = new DrawItem();
            c.Tool = Tool; c.Color = Color; c.Width = Width;
            c.FontSize = FontSize; c.Text = Text;
            c.Points.AddRange(Points);
            return c;
        }

        public void Render(Graphics g)
        {
            if (Points.Count == 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (Tool == ToolKind.Text)
            {
                using (Font font = new Font("Segoe UI", FontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    // Sombra para o texto continuar legivel sobre qualquer fundo.
                    using (Brush shadow = new SolidBrush(Color.FromArgb(160, 0, 0, 0)))
                        g.DrawString(Text, font, shadow, Points[0].X + 2, Points[0].Y + 2);
                    using (Brush brush = new SolidBrush(Color))
                        g.DrawString(Text, font, brush, Points[0]);
                }
                return;
            }

            Color penColor = Color;
            float penWidth = Width;
            if (Tool == ToolKind.Highlight)
            {
                penColor = Color.FromArgb(110, Color.R, Color.G, Color.B);
                penWidth = Width * 3.2f;
            }

            using (Pen pen = new Pen(penColor, penWidth))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (Tool == ToolKind.Pen || Tool == ToolKind.Highlight)
                {
                    if (Points.Count == 1)
                    {
                        float r = penWidth / 2f;
                        using (Brush brush = new SolidBrush(penColor))
                            g.FillEllipse(brush, Points[0].X - r, Points[0].Y - r, penWidth, penWidth);
                    }
                    else
                    {
                        g.DrawLines(pen, Points.ToArray());
                    }
                }
                else if (Tool == ToolKind.Line || Tool == ToolKind.Arrow)
                {
                    if (Points.Count < 2) return;
                    g.DrawLine(pen, Points[0], Points[1]);
                    if (Tool == ToolKind.Arrow)
                    {
                        double angle = Math.Atan2(Points[1].Y - Points[0].Y, Points[1].X - Points[0].X);
                        double head = Math.Max(14.0, Width * 3.5);
                        double spread = 0.45;
                        PointF a = new PointF(
                            (float)(Points[1].X - head * Math.Cos(angle - spread)),
                            (float)(Points[1].Y - head * Math.Sin(angle - spread)));
                        PointF b = new PointF(
                            (float)(Points[1].X - head * Math.Cos(angle + spread)),
                            (float)(Points[1].Y - head * Math.Sin(angle + spread)));
                        g.DrawLine(pen, Points[1], a);
                        g.DrawLine(pen, Points[1], b);
                    }
                }
                else if (Tool == ToolKind.Rect || Tool == ToolKind.Ellipse)
                {
                    if (Points.Count < 2) return;
                    RectangleF r = RectFromPoints(Points[0], Points[1]);
                    if (Tool == ToolKind.Rect) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                    else g.DrawEllipse(pen, r);
                }
            }
        }

        public bool HitTest(PointF p)
        {
            float tolerance = Math.Max(9f, Width / 2f + 5f);
            if (Tool == ToolKind.Text)
            {
                if (Points.Count == 0) return false;
                float w = Math.Max(30f, Text.Length * FontSize * 0.62f);
                RectangleF r = new RectangleF(Points[0].X - 6, Points[0].Y - 6, w + 12, FontSize * 1.35f + 12);
                return r.Contains(p);
            }
            if (Points.Count == 1)
                return Distance(p, Points[0]) <= tolerance;
            if (Tool == ToolKind.Rect || Tool == ToolKind.Ellipse)
            {
                RectangleF r = RectFromPoints(Points[0], Points[1]);
                PointF tl = new PointF(r.Left, r.Top);
                PointF tr = new PointF(r.Right, r.Top);
                PointF br = new PointF(r.Right, r.Bottom);
                PointF bl = new PointF(r.Left, r.Bottom);
                return DistanceToSegment(p, tl, tr) <= tolerance
                    || DistanceToSegment(p, tr, br) <= tolerance
                    || DistanceToSegment(p, br, bl) <= tolerance
                    || DistanceToSegment(p, bl, tl) <= tolerance;
            }
            for (int i = 0; i < Points.Count - 1; i++)
                if (DistanceToSegment(p, Points[i], Points[i + 1]) <= tolerance) return true;
            return false;
        }

        // Area ocupada pelo item, para recortar o desenho ao salvar so ele.
        public RectangleF Bounds()
        {
            if (Points.Count == 0) return RectangleF.Empty;
            float minX = Points[0].X, minY = Points[0].Y, maxX = Points[0].X, maxY = Points[0].Y;
            foreach (PointF p in Points)
            {
                minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y);
                maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y);
            }
            if (Tool == ToolKind.Text)
            {
                maxX += Math.Max(30f, Text.Length * FontSize * 0.62f);
                maxY += FontSize * 1.35f;
            }
            float pad = Math.Max(6f, Width);
            if (Tool == ToolKind.Arrow) pad = Math.Max(pad, Width * 3.5f);
            return new RectangleF(minX - pad, minY - pad, (maxX - minX) + pad * 2, (maxY - minY) + pad * 2);
        }

        public static RectangleF RectFromPoints(PointF a, PointF b)
        {
            return new RectangleF(
                Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        public static float Distance(PointF a, PointF b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public static float DistanceToSegment(PointF p, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float lenSq = dx * dx + dy * dy;
            if (lenSq < 0.001f) return Distance(p, a);
            float t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq;
            t = Math.Max(0f, Math.Min(1f, t));
            PointF proj = new PointF(a.X + t * dx, a.Y + t * dy);
            return Distance(p, proj);
        }
    }

    // Logica de desenho compartilhada entre o overlay (tela ao vivo) e o editor (imagem).
    internal sealed class DrawingController
    {
        public readonly DrawingState State;
        public DrawItem Current;
        public bool IsDrawing;
        public event EventHandler Changed;
        public Func<PointF, string> TextRequested;

        public DrawingController(DrawingState state) { State = state; }

        private void RaiseChanged()
        {
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void MouseDown(PointF p)
        {
            if (State.Tool == ToolKind.Text)
            {
                string text = TextRequested != null ? TextRequested(p) : null;
                if (!string.IsNullOrEmpty(text))
                {
                    DrawItem item = new DrawItem();
                    item.Tool = ToolKind.Text;
                    item.Color = State.Color;
                    item.Width = State.Width;
                    item.FontSize = Math.Max(18f, State.Width * 5.5f);
                    item.Text = text;
                    item.Points.Add(p);
                    State.Items.Add(item);
                    RaiseChanged();
                }
                return;
            }
            if (State.Tool == ToolKind.Eraser)
            {
                IsDrawing = true;
                EraseAt(p);
                return;
            }
            Current = new DrawItem();
            Current.Tool = State.Tool;
            Current.Color = State.Color;
            Current.Width = State.Width;
            Current.Points.Add(p);
            if (State.Tool == ToolKind.Line || State.Tool == ToolKind.Arrow
                || State.Tool == ToolKind.Rect || State.Tool == ToolKind.Ellipse)
                Current.Points.Add(p);
            IsDrawing = true;
            RaiseChanged();
        }

        public void MouseMove(PointF p)
        {
            if (!IsDrawing) return;
            if (State.Tool == ToolKind.Eraser) { EraseAt(p); return; }
            if (Current == null) return;
            if (Current.Tool == ToolKind.Pen || Current.Tool == ToolKind.Highlight)
            {
                PointF last = Current.Points[Current.Points.Count - 1];
                if (DrawItem.Distance(last, p) < 1.2f) return;
                Current.Points.Add(p);
            }
            else
            {
                Current.Points[1] = p;
            }
            RaiseChanged();
        }

        public void MouseUp(PointF p)
        {
            if (!IsDrawing) return;
            IsDrawing = false;
            if (Current != null)
            {
                if (Current.Tool != ToolKind.Pen && Current.Tool != ToolKind.Highlight)
                    Current.Points[1] = p;
                State.Items.Add(Current);
                Current = null;
            }
            RaiseChanged();
        }

        public void EraseAt(PointF p)
        {
            for (int i = State.Items.Count - 1; i >= 0; i--)
            {
                if (State.Items[i].HitTest(p))
                {
                    State.Items.RemoveAt(i);
                    RaiseChanged();
                    return;
                }
            }
        }

        public void Undo()
        {
            if (State.Items.Count == 0) return;
            State.Items.RemoveAt(State.Items.Count - 1);
            RaiseChanged();
        }

        public void Clear()
        {
            if (State.Items.Count == 0) return;
            State.Items.Clear();
            RaiseChanged();
        }

        public void RenderAll(Graphics g)
        {
            foreach (DrawItem item in State.Items) item.Render(g);
            if (Current != null) Current.Render(g);
        }
    }

    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(24, 28, 38);
        public static readonly Color Panel = Color.FromArgb(34, 40, 54);
        public static readonly Color ButtonBg = Color.FromArgb(47, 55, 74);
        public static readonly Color Accent = Color.FromArgb(45, 125, 210);
        public static readonly Color Text = Color.FromArgb(240, 244, 250);
        public static readonly Color Muted = Color.FromArgb(165, 176, 196);

        public static Button MakeButton(string text, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = 36;
            b.Margin = new Padding(3);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = ButtonBg;
            b.ForeColor = Text;
            b.Font = new Font("Segoe UI", 10f);
            b.Cursor = Cursors.Hand;
            return b;
        }

        public static Label MakeLabel(string text, float size, Color color, bool bold)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = color;
            l.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            l.Margin = new Padding(3, 10, 3, 3);
            return l;
        }
    }

    internal static class ImageHelper
    {
        public static Bitmap Capture(Rectangle bounds)
        {
            Bitmap bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
            return bmp;
        }

        public static Bitmap CloneBitmap(Image img)
        {
            Bitmap bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
                g.DrawImage(img, 0, 0, img.Width, img.Height);
            return bmp;
        }

        public static Bitmap Composite(Bitmap baseImage, List<DrawItem> items)
        {
            Bitmap bmp = CloneBitmap(baseImage);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                foreach (DrawItem item in items) item.Render(g);
            }
            return bmp;
        }

        public static bool SaveAs(IWin32Window owner, Bitmap bmp)
        {
            return SaveAs(owner, bmp, "captura");
        }

        public static bool SaveAs(IWin32Window owner, Bitmap bmp, string prefix)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "Salvar como";
                dlg.Filter = "Imagem PNG|*.png|Imagem JPG|*.jpg|Imagem BMP|*.bmp";
                dlg.DefaultExt = "png";
                dlg.FileName = prefix + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png";
                try { dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures); }
                catch { }
                if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
                string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                ImageFormat format = ImageFormat.Png;
                if (ext == ".jpg" || ext == ".jpeg") format = ImageFormat.Jpeg;
                else if (ext == ".bmp") format = ImageFormat.Bmp;
                bmp.Save(dlg.FileName, format);
                return true;
            }
        }
    }

    // Barra de ferramentas: caneta, marca-texto, formas, texto, borracha, cores e espessura.
    internal sealed class ToolBarPanel : FlowLayoutPanel
    {
        private readonly DrawingController controller;
        private readonly Dictionary<ToolKind, Button> toolButtons = new Dictionary<ToolKind, Button>();
        private readonly List<Button> colorButtons = new List<Button>();

        public ToolBarPanel(DrawingController controller)
        {
            this.controller = controller;
            Dock = DockStyle.Fill;
            WrapContents = true;
            BackColor = Theme.Panel;
            Padding = new Padding(5);

            AddToolButton(ToolKind.Pen, "✏ Caneta", 96);
            AddToolButton(ToolKind.Highlight, "🖍 Marca", 92);
            AddToolButton(ToolKind.Line, "╱ Linha", 84);
            AddToolButton(ToolKind.Arrow, "➜ Seta", 80);
            AddToolButton(ToolKind.Rect, "▭ Caixa", 84);
            AddToolButton(ToolKind.Ellipse, "○ Círculo", 92);
            AddToolButton(ToolKind.Text, "T Texto", 80);
            AddToolButton(ToolKind.Eraser, "⌫ Borracha", 104);

            Controls.Add(Theme.MakeLabel("Cor:", 10f, Theme.Muted, false));
            Color[] colors = new Color[]
            {
                Color.FromArgb(230, 40, 40), Color.FromArgb(245, 130, 30),
                Color.FromArgb(250, 210, 40), Color.FromArgb(50, 190, 80),
                Color.FromArgb(40, 130, 240), Color.FromArgb(150, 80, 220),
                Color.Black, Color.White
            };
            foreach (Color c in colors) AddColorButton(c);

            Button custom = Theme.MakeButton("🎨", 42);
            custom.Click += delegate
            {
                using (ColorDialog dlg = new ColorDialog())
                {
                    dlg.Color = controller.State.Color;
                    dlg.FullOpen = true;
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        controller.State.Color = dlg.Color;
                        RefreshSelection();
                    }
                }
            };
            Controls.Add(custom);

            Controls.Add(Theme.MakeLabel("Traço:", 10f, Theme.Muted, false));
            ComboBox widthBox = new ComboBox();
            widthBox.DropDownStyle = ComboBoxStyle.DropDownList;
            widthBox.Width = 58;
            widthBox.Height = 36;
            widthBox.Margin = new Padding(3, 5, 3, 3);
            widthBox.Font = new Font("Segoe UI", 10f);
            widthBox.Items.AddRange(new object[] { "2", "3", "5", "8", "12", "20" });
            widthBox.SelectedItem = "5";
            widthBox.SelectedIndexChanged += delegate
            {
                float w;
                if (float.TryParse(widthBox.SelectedItem.ToString(), out w))
                    controller.State.Width = w;
            };
            Controls.Add(widthBox);

            Button undo = Theme.MakeButton("↩ Desfazer", 104);
            undo.Click += delegate { controller.Undo(); };
            Controls.Add(undo);

            Button clear = Theme.MakeButton("🗑 Limpar", 92);
            clear.Click += delegate { controller.Clear(); };
            Controls.Add(clear);

            RefreshSelection();
        }

        private void AddToolButton(ToolKind tool, string text, int width)
        {
            Button b = Theme.MakeButton(text, width);
            ToolKind captured = tool;
            b.Click += delegate
            {
                controller.State.Tool = captured;
                RefreshSelection();
            };
            toolButtons[tool] = b;
            Controls.Add(b);
        }

        private void AddColorButton(Color color)
        {
            Button b = new Button();
            b.Width = 30;
            b.Height = 36;
            b.Margin = new Padding(2, 3, 2, 3);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Theme.Muted;
            b.BackColor = color;
            b.Cursor = Cursors.Hand;
            b.Tag = color;
            Color captured = color;
            b.Click += delegate
            {
                controller.State.Color = captured;
                RefreshSelection();
            };
            colorButtons.Add(b);
            Controls.Add(b);
        }

        private void RefreshSelection()
        {
            foreach (KeyValuePair<ToolKind, Button> pair in toolButtons)
                pair.Value.BackColor = pair.Key == controller.State.Tool ? Theme.Accent : Theme.ButtonBg;
            foreach (Button b in colorButtons)
            {
                Color c = (Color)b.Tag;
                bool selected = c.ToArgb() == controller.State.Color.ToArgb();
                b.FlatAppearance.BorderSize = selected ? 3 : 1;
                b.FlatAppearance.BorderColor = selected ? Color.White : Theme.Muted;
            }
        }
    }

    internal static class AppInfo
    {
        public const string Version = "1.2.0";
        public const string Repo = "artuSants/magic-screen";
    }

    // Atualizacao automatica: consulta a release mais nova no GitHub, baixa o
    // EscreverNaTela.exe dela, substitui o executavel atual e reabre o app.
    internal static class UpdateChecker
    {
        private static bool checking;

        public static void Check(Form owner, Label status, bool manual)
        {
            if (checking) return;
            checking = true;
            if (manual && status != null) status.Text = "Verificando atualizações...";
            Thread thread = new Thread(new ThreadStart(delegate
            {
                string latestTag = null;
                string downloadUrl = null;
                string error = null;
                try
                {
                    using (WebClient client = new WebClient())
                    {
                        client.Headers.Add("User-Agent", "EscreverNaTela/" + AppInfo.Version);
                        client.Headers.Add("Accept", "application/vnd.github+json");
                        string json = client.DownloadString(
                            "https://api.github.com/repos/" + AppInfo.Repo + "/releases/latest");
                        Match tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                        if (tag.Success) latestTag = tag.Groups[1].Value;
                        foreach (Match m in Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
                        {
                            string url = m.Groups[1].Value;
                            if (url.EndsWith("/EscreverNaTela.exe", StringComparison.OrdinalIgnoreCase)
                                && url.StartsWith("https://github.com/" + AppInfo.Repo + "/releases/",
                                    StringComparison.OrdinalIgnoreCase))
                                downloadUrl = url;
                        }
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                checking = false;
                if (owner == null || owner.IsDisposed) return;
                try
                {
                    owner.BeginInvoke(new MethodInvoker(delegate
                    {
                        HandleResult(owner, status, manual, latestTag, downloadUrl, error);
                    }));
                }
                catch { }
            }));
            thread.IsBackground = true;
            thread.Start();
        }

        private static void HandleResult(Form owner, Label status, bool manual,
            string latestTag, string downloadUrl, string error)
        {
            if (error != null || latestTag == null)
            {
                if (manual && status != null)
                    status.Text = "Não consegui verificar atualizações agora (sem internet ou sem release publicada).";
                return;
            }
            Version current, latest;
            if (!Version.TryParse(AppInfo.Version, out current)
                || !Version.TryParse(latestTag.TrimStart('v', 'V'), out latest))
                return;
            if (latest <= current)
            {
                if (manual && status != null)
                    status.Text = "Você já está na versão mais nova (v" + AppInfo.Version + ").";
                return;
            }
            if (downloadUrl == null)
            {
                if (status != null)
                    status.Text = "Nova versão " + latestTag + " disponível, mas sem o arquivo do app na release.";
                return;
            }
            DialogResult answer = MessageBox.Show(owner,
                "Nova versão " + latestTag + " disponível (você está na v" + AppInfo.Version + ").\r\n\r\n"
                + "Atualizar agora? O app baixa a versão nova, se substitui e reabre sozinho.",
                "Atualização disponível", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer != DialogResult.Yes)
            {
                if (status != null)
                    status.Text = "Nova versão " + latestTag + " disponível. Atualize pelo botão 🔄 quando quiser.";
                return;
            }
            DownloadAndRestart(owner, status, downloadUrl);
        }

        private static void DownloadAndRestart(Form owner, Label status, string downloadUrl)
        {
            if (status != null) status.Text = "Baixando a atualização...";
            string tempExe = Path.Combine(Path.GetTempPath(), "magic-screen-novo.exe");
            Thread thread = new Thread(new ThreadStart(delegate
            {
                string error = null;
                try
                {
                    using (WebClient client = new WebClient())
                    {
                        client.Headers.Add("User-Agent", "EscreverNaTela/" + AppInfo.Version);
                        client.DownloadFile(downloadUrl, tempExe);
                    }
                    if (!File.Exists(tempExe) || new FileInfo(tempExe).Length < 10000)
                        error = "O arquivo baixado veio incompleto.";
                }
                catch (Exception ex) { error = ex.Message; }
                if (owner == null || owner.IsDisposed) return;
                try
                {
                    owner.BeginInvoke(new MethodInvoker(delegate
                    {
                        if (error != null)
                        {
                            if (status != null) status.Text = "A atualização falhou: " + error;
                            MessageBox.Show(owner, "Não consegui baixar a atualização.\r\n\r\n" + error,
                                "Atualização", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        StartUpdater(tempExe);
                    }));
                }
                catch { }
            }));
            thread.IsBackground = true;
            thread.Start();
        }

        private static void StartUpdater(string tempExe)
        {
            string currentExe = Application.ExecutablePath;
            string batPath = Path.Combine(Path.GetTempPath(), "magic-screen-atualizar.bat");
            string[] lines = new string[]
            {
                "@echo off",
                "set /a tentativas=0",
                ":esperar",
                "timeout /t 1 /nobreak >nul",
                "copy /y \"" + tempExe + "\" \"" + currentExe + "\" >nul 2>nul",
                "if not errorlevel 1 goto pronto",
                "set /a tentativas+=1",
                "if %tentativas% GEQ 30 exit",
                "goto esperar",
                ":pronto",
                "start \"\" \"" + currentExe + "\"",
                "del \"" + tempExe + "\" >nul 2>nul",
                "del \"%~f0\" >nul 2>nul"
            };
            File.WriteAllText(batPath, string.Join("\r\n", lines));
            ProcessStartInfo info = new ProcessStartInfo(batPath);
            info.WindowStyle = ProcessWindowStyle.Hidden;
            info.CreateNoWindow = true;
            Process.Start(info);
            Application.Exit();
        }
    }

    internal sealed class MainForm : Form
    {
        private OverlayForm overlay;
        private EditorForm editor;
        private Label statusLabel;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;

        public MainForm()
        {
            Text = "Escrever na Tela v" + AppInfo.Version;
            Width = 560;
            Height = 448;
            MinimumSize = new Size(520, 400);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 10f);
            KeyPreview = true;

            Label title = Theme.MakeLabel("✏ Escrever na Tela", 20f, Theme.Text, true);
            title.Location = new Point(22, 16);
            Controls.Add(title);

            Label subtitle = Theme.MakeLabel(
                "Desenhe por cima da tela, capture, copie e cole — estilo Ferramenta de Captura do Windows.",
                10f, Theme.Muted, false);
            subtitle.AutoSize = false;
            subtitle.Location = new Point(24, 58);
            subtitle.Size = new Size(500, 36);
            Controls.Add(subtitle);

            FlowLayoutPanel panel = new FlowLayoutPanel();
            panel.Location = new Point(18, 104);
            panel.Size = new Size(520, 212);
            panel.WrapContents = true;
            Controls.Add(panel);

            panel.Controls.Add(BigButton("✏ Desenhar na tela", "Ctrl+Shift+D", delegate { OpenOverlay(); }));
            panel.Controls.Add(BigButton("📸 Capturar área", "Ctrl+Shift+S", delegate { CaptureArea(); }));
            panel.Controls.Add(BigButton("🖥 Tela inteira", "print completo", delegate { CaptureFull(); }));
            panel.Controls.Add(BigButton("📋 Colar imagem", "Ctrl+V", delegate { PasteImage(); }));
            panel.Controls.Add(BigButton("📂 Abrir imagem", "editar arquivo", delegate { OpenImage(); }));
            panel.Controls.Add(BigButton("🔄 Atualizações", "versão " + AppInfo.Version, delegate
            {
                UpdateChecker.Check(this, statusLabel, true);
            }));

            statusLabel = Theme.MakeLabel(
                "Atalhos globais: Ctrl+Shift+D desenhar · Ctrl+Shift+S capturar área · Ctrl+Shift+T clicar através dos desenhos.",
                9.5f, Theme.Muted, false);
            statusLabel.AutoSize = false;
            statusLabel.Location = new Point(24, 326);
            statusLabel.Size = new Size(500, 52);
            Controls.Add(statusLabel);

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.V) PasteImage();
            };

            Load += delegate
            {
                bool ok1 = RegisterHotKey(Handle, 1, MOD_CONTROL | MOD_SHIFT, (uint)Keys.D);
                bool ok2 = RegisterHotKey(Handle, 2, MOD_CONTROL | MOD_SHIFT, (uint)Keys.S);
                bool ok3 = RegisterHotKey(Handle, 3, MOD_CONTROL | MOD_SHIFT, (uint)Keys.T);
                if (!ok1 || !ok2 || !ok3)
                    statusLabel.Text = "Algum atalho global já está em uso por outro programa. Os botões acima funcionam normalmente.";
                // Verifica atualizacao em segundo plano; so avisa se houver versao nova.
                UpdateChecker.Check(this, statusLabel, false);
            };
            FormClosed += delegate
            {
                UnregisterHotKey(Handle, 1);
                UnregisterHotKey(Handle, 2);
                UnregisterHotKey(Handle, 3);
            };
        }

        private Button BigButton(string text, string hint, EventHandler onClick)
        {
            Button b = Theme.MakeButton(text + "\r\n" + hint, 246);
            b.Height = 62;
            b.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Click += onClick;
            return b;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == 1) OpenOverlay();
                else if (id == 2) CaptureArea();
                else if (id == 3 && overlay != null) overlay.ToggleClickThrough();
            }
            base.WndProc(ref m);
        }

        private bool Busy { get { return overlay != null || editor != null; } }

        private void OpenOverlay()
        {
            if (Busy) return;
            Hide();
            Thread.Sleep(120);
            overlay = new OverlayForm(
                delegate(Bitmap bmp, List<DrawItem> items)
                {
                    overlay = null;
                    OpenEditor(bmp, items);
                },
                delegate
                {
                    overlay = null;
                    Show();
                    Activate();
                });
            overlay.Show();
        }

        private void CaptureArea()
        {
            if (Busy) return;
            Hide();
            Thread.Sleep(180);
            Rectangle bounds = SystemInformation.VirtualScreen;
            Bitmap shot = ImageHelper.Capture(bounds);
            SelectionForm selection = new SelectionForm(shot, bounds, delegate(Bitmap cropped)
            {
                if (cropped == null)
                {
                    Show();
                    Activate();
                }
                else
                {
                    OpenEditor(cropped, new List<DrawItem>());
                }
            });
            selection.Show();
            selection.Activate();
        }

        private void CaptureFull()
        {
            if (Busy) return;
            Hide();
            Thread.Sleep(180);
            Bitmap shot = ImageHelper.Capture(SystemInformation.VirtualScreen);
            OpenEditor(shot, new List<DrawItem>());
        }

        private void PasteImage()
        {
            if (Busy) return;
            if (!Clipboard.ContainsImage())
            {
                MessageBox.Show(this, "Não há imagem na área de transferência. Copie uma imagem ou tire um print primeiro (Win+Shift+S).",
                    "Colar imagem", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Image img = Clipboard.GetImage();
            if (img == null) return;
            Hide();
            OpenEditor(ImageHelper.CloneBitmap(img), new List<DrawItem>());
        }

        private void OpenImage()
        {
            if (Busy) return;
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Abrir imagem";
                dlg.Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Todos os arquivos|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Bitmap bmp;
                using (Image img = Image.FromFile(dlg.FileName))
                    bmp = ImageHelper.CloneBitmap(img);
                Hide();
                OpenEditor(bmp, new List<DrawItem>());
            }
        }

        private void OpenEditor(Bitmap bmp, List<DrawItem> items)
        {
            editor = new EditorForm(bmp, items);
            editor.FormClosed += delegate
            {
                editor = null;
                Show();
                Activate();
            };
            editor.Show();
            editor.Activate();
        }
    }

    internal sealed class TextPromptForm : Form
    {
        private readonly TextBox textBox;

        public string ResultText { get { return textBox.Text.Trim(); } }

        public TextPromptForm()
        {
            Text = "Escrever texto";
            Width = 420;
            Height = 150;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;

            Label label = Theme.MakeLabel("Texto que vai entrar na tela:", 10f, Theme.Muted, false);
            label.Location = new Point(16, 12);
            Controls.Add(label);

            textBox = new TextBox();
            textBox.Location = new Point(16, 42);
            textBox.Width = 372;
            textBox.Font = new Font("Segoe UI", 13f);
            Controls.Add(textBox);

            Button ok = Theme.MakeButton("Inserir", 110);
            ok.Location = new Point(278, 84);
            ok.BackColor = Theme.Accent;
            ok.DialogResult = DialogResult.OK;
            Controls.Add(ok);

            Button cancel = Theme.MakeButton("Cancelar", 110);
            cancel.Location = new Point(160, 84);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            Shown += delegate { textBox.Focus(); };
        }

        public static string Ask(IWin32Window owner)
        {
            using (TextPromptForm form = new TextPromptForm())
            {
                if (form.ShowDialog(owner) != DialogResult.OK) return null;
                return form.ResultText.Length == 0 ? null : form.ResultText;
            }
        }
    }

    // Overlay transparente em tela cheia: a pessoa desenha por cima do que estiver na tela.
    // Usa janela "layered" com alpha por pixel (fundo quase invisivel, mas recebe os cliques).
    internal sealed class OverlayForm : Form
    {
        private readonly Rectangle bounds;
        private readonly DrawingState state = new DrawingState();
        private readonly DrawingController controller;
        private readonly Bitmap canvas;
        private readonly Action<Bitmap, List<DrawItem>> captureCallback;
        private readonly Action closedCallback;

        private Form toolbarForm;
        private Button toggleButton;
        private Label statusLabel;
        private bool clickThrough;
        private bool closing;
        private bool captured;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref Point pptDst,
            ref Size psize, IntPtr hdcSrc, ref Point pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", CharSet = CharSet.Unicode)]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", CharSet = CharSet.Unicode)]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;

        public OverlayForm(Action<Bitmap, List<DrawItem>> captureCallback, Action closedCallback)
        {
            this.captureCallback = captureCallback;
            this.closedCallback = closedCallback;
            bounds = SystemInformation.VirtualScreen;
            controller = new DrawingController(state);
            canvas = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            BackColor = Color.Black;
            KeyPreview = true;
            Cursor = Cursors.Cross;

            controller.Changed += delegate { RenderAll(); };
            controller.TextRequested = delegate(PointF p) { return TextPromptForm.Ask(this); };

            MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) controller.MouseDown(new PointF(e.X, e.Y));
            };
            MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (controller.IsDrawing) controller.MouseMove(new PointF(e.X, e.Y));
            };
            MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) controller.MouseUp(new PointF(e.X, e.Y));
            };
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.Control && e.KeyCode == Keys.Z) controller.Undo();
                else if (e.Control && e.KeyCode == Keys.C) CopyToClipboard();
                else if (e.Control && e.KeyCode == Keys.S) SaveToFile();
            };
            Shown += delegate
            {
                BuildToolbar();
                RenderAll();
                // A barra e "filha" do overlay: fica sempre por cima da camada
                // de desenho, entao os botoes recebem o clique normalmente.
                toolbarForm.Show(this);
                Activate();
            };
            FormClosing += delegate { closing = true; };
            FormClosed += delegate
            {
                if (toolbarForm != null && !toolbarForm.IsDisposed) toolbarForm.Close();
                canvas.Dispose();
                if (!captured && this.closedCallback != null) this.closedCallback();
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
                return cp;
            }
        }

        private void BuildToolbar()
        {
            Rectangle working = Screen.PrimaryScreen.WorkingArea;
            toolbarForm = new Form();
            toolbarForm.Text = "Ferramentas — Escrever na Tela";
            toolbarForm.FormBorderStyle = FormBorderStyle.FixedToolWindow;
            toolbarForm.TopMost = true;
            toolbarForm.ShowInTaskbar = false;
            toolbarForm.BackColor = Theme.Panel;
            toolbarForm.Width = Math.Min(1060, working.Width - 16);
            toolbarForm.Height = 208;
            toolbarForm.KeyPreview = true;
            toolbarForm.StartPosition = FormStartPosition.Manual;
            toolbarForm.Location = new Point(
                working.Left + Math.Max(0, (working.Width - toolbarForm.Width) / 2),
                working.Top + 10);

            ToolBarPanel tools = new ToolBarPanel(controller);
            tools.Dock = DockStyle.Top;
            tools.Height = 96;
            toolbarForm.Controls.Add(tools);

            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.Dock = DockStyle.Bottom;
            actions.Height = 50;
            actions.BackColor = Theme.Bg;
            actions.Padding = new Padding(5);
            toolbarForm.Controls.Add(actions);

            Button capture = Theme.MakeButton("📸 Print p/ editor", 168);
            capture.BackColor = Theme.Accent;
            capture.Click += delegate { CaptureToEditor(); };
            actions.Controls.Add(capture);

            Button copy = Theme.MakeButton("📋 Copiar print", 142);
            copy.Click += delegate { CopyToClipboard(); };
            actions.Controls.Add(copy);

            Button save = Theme.MakeButton("💾 Salvar print", 142);
            save.Click += delegate { SaveToFile(); };
            actions.Controls.Add(save);

            Button drawingOnly = Theme.MakeButton("🖼 Só o desenho", 148);
            drawingOnly.Click += delegate { SaveDrawingOnly(); };
            actions.Controls.Add(drawingOnly);

            toggleButton = Theme.MakeButton("🖱 Interagir com a tela", 198);
            toggleButton.Click += delegate { ToggleClickThrough(); };
            actions.Controls.Add(toggleButton);

            Button close = Theme.MakeButton("✕ Fechar (Esc)", 132);
            close.Click += delegate { Close(); };
            actions.Controls.Add(close);

            statusLabel = Theme.MakeLabel(
                "Clique nos botões aqui em cima. Desenhe no resto da tela. Print = tela + desenho (Ctrl+C copia, Ctrl+S salva).",
                9.5f, Theme.Muted, false);
            statusLabel.AutoSize = false;
            statusLabel.Dock = DockStyle.Bottom;
            statusLabel.Height = 28;
            statusLabel.Padding = new Padding(8, 0, 8, 0);
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            statusLabel.BackColor = Theme.Bg;
            statusLabel.Margin = new Padding(0);
            toolbarForm.Controls.Add(statusLabel);

            // Atalhos tambem funcionam com o foco na barra de ferramentas.
            toolbarForm.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.Control && e.KeyCode == Keys.Z) controller.Undo();
                else if (e.Control && e.KeyCode == Keys.C) CopyToClipboard();
                else if (e.Control && e.KeyCode == Keys.S) SaveToFile();
            };

            toolbarForm.FormClosed += delegate
            {
                if (!closing) Close();
            };
        }

        private void RenderAll()
        {
            if (IsDisposed || !IsHandleCreated) return;
            using (Graphics g = Graphics.FromImage(canvas))
            {
                // Alpha 1: invisivel na pratica, mas a janela continua recebendo os cliques.
                g.Clear(Color.FromArgb(1, 0, 0, 0));
                controller.RenderAll(g);
            }
            UpdateLayered();
        }

        private void UpdateLayered()
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = canvas.GetHbitmap(Color.FromArgb(0, 0, 0, 0));
            IntPtr oldBitmap = SelectObject(memDc, hBitmap);
            try
            {
                Size size = canvas.Size;
                Point src = Point.Empty;
                Point dst = new Point(bounds.X, bounds.Y);
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = 0;          // AC_SRC_OVER
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1;      // AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2); // ULW_ALPHA
            }
            finally
            {
                SelectObject(memDc, oldBitmap);
                DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public void ToggleClickThrough()
        {
            if (IsDisposed || !IsHandleCreated) return;
            clickThrough = !clickThrough;
            long exStyle = IntPtr.Size == 8
                ? GetWindowLongPtr64(Handle, GWL_EXSTYLE).ToInt64()
                : GetWindowLong32(Handle, GWL_EXSTYLE);
            if (clickThrough) exStyle |= WS_EX_TRANSPARENT;
            else exStyle &= ~WS_EX_TRANSPARENT;
            if (IntPtr.Size == 8) SetWindowLongPtr64(Handle, GWL_EXSTYLE, new IntPtr(exStyle));
            else SetWindowLong32(Handle, GWL_EXSTYLE, (int)exStyle);

            if (toggleButton != null)
                toggleButton.Text = clickThrough ? "✏ Voltar a desenhar" : "🖱 Interagir com a tela";
            if (statusLabel != null)
                statusLabel.Text = clickThrough
                    ? "Cliques passam para os programas. Ctrl+Shift+T volta a desenhar."
                    : "Desenhe com o mouse. Ctrl+Z desfaz.";
            if (!clickThrough) Activate();
        }

        // Esconde overlay + ferramentas, fotografa a tela e desenha os tracos por cima da foto.
        private Bitmap CompositeCapture()
        {
            if (toolbarForm != null) toolbarForm.Hide();
            Hide();
            Thread.Sleep(170);
            Bitmap shot = ImageHelper.Capture(bounds);
            Bitmap result = ImageHelper.Composite(shot, state.Items);
            shot.Dispose();
            return result;
        }

        private void ShowAgain(string status)
        {
            Show();
            RenderAll();
            if (toolbarForm != null)
            {
                toolbarForm.Show();
                toolbarForm.BringToFront();
            }
            if (statusLabel != null && status != null) statusLabel.Text = status;
            Activate();
        }

        private void CaptureToEditor()
        {
            Bitmap result = CompositeCapture();
            List<DrawItem> items = new List<DrawItem>(state.Items);
            captured = true;
            Close();
            if (captureCallback != null) captureCallback(result, items);
        }

        private void CopyToClipboard()
        {
            Bitmap result = CompositeCapture();
            Clipboard.SetImage(result);
            ShowAgain("Print copiado (tela + desenho)! Cole com Ctrl+V onde quiser.");
        }

        private void SaveToFile()
        {
            Bitmap result = CompositeCapture();
            if (toolbarForm != null) toolbarForm.Show();
            bool saved = ImageHelper.SaveAs(toolbarForm, result);
            result.Dispose();
            ShowAgain(saved ? "Print salvo (tela + desenho)." : "Salvar cancelado.");
        }

        // Salva somente os tracos, com fundo transparente, recortado no desenho.
        private void SaveDrawingOnly()
        {
            if (state.Items.Count == 0)
            {
                if (statusLabel != null) statusLabel.Text = "Desenhe alguma coisa primeiro, depois clique em Só o desenho.";
                return;
            }
            RectangleF area = state.Items[0].Bounds();
            foreach (DrawItem item in state.Items)
                area = RectangleF.Union(area, item.Bounds());
            int width = Math.Max(2, (int)Math.Ceiling(area.Width));
            int height = Math.Max(2, (int)Math.Ceiling(area.Height));
            using (Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.TranslateTransform(-area.X, -area.Y);
                    foreach (DrawItem item in state.Items) item.Render(g);
                }
                bool saved = ImageHelper.SaveAs(toolbarForm, bmp, "desenho");
                if (statusLabel != null)
                    statusLabel.Text = saved
                        ? "Desenho salvo sozinho, com fundo transparente (use PNG pra manter a transparencia)."
                        : "Salvar cancelado.";
            }
            Activate();
        }
    }

    // Selecao de area estilo Ferramenta de Captura: tela congelada, arrasta o retangulo.
    internal sealed class SelectionForm : Form
    {
        private readonly Bitmap shot;
        private readonly Action<Bitmap> callback;
        private Point start;
        private Point current;
        private bool selecting;
        private bool done;

        public SelectionForm(Bitmap shot, Rectangle bounds, Action<Bitmap> callback)
        {
            this.shot = shot;
            this.callback = callback;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            Cursor = Cursors.Cross;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                start = e.Location;
                current = e.Location;
                selecting = true;
                Invalidate();
            };
            MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (!selecting) return;
                current = e.Location;
                Invalidate();
            };
            MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || !selecting) return;
                selecting = false;
                Rectangle rect = NormalizedRect(start, e.Location);
                if (rect.Width < 6 || rect.Height < 6)
                {
                    Finish(null);
                    return;
                }
                Bitmap cropped = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(cropped))
                    g.DrawImage(shot, new Rectangle(0, 0, rect.Width, rect.Height), rect, GraphicsUnit.Pixel);
                Finish(cropped);
            };
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Finish(null);
            };
            FormClosed += delegate
            {
                if (!done)
                {
                    done = true;
                    shot.Dispose();
                    if (callback != null) callback(null);
                }
            };
        }

        private static Rectangle NormalizedRect(Point a, Point b)
        {
            return new Rectangle(
                Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        private void Finish(Bitmap result)
        {
            if (done) return;
            done = true;
            Close();
            shot.Dispose();
            if (callback != null) callback(result);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImage(shot, 0, 0, Width, Height);
            using (Brush dim = new SolidBrush(Color.FromArgb(125, 0, 0, 0)))
                g.FillRectangle(dim, ClientRectangle);

            if (!selecting)
            {
                string hint = "Arraste para selecionar a área · Esc cancela";
                using (Font font = new Font("Segoe UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    SizeF size = g.MeasureString(hint, font);
                    RectangleF box = new RectangleF((Width - size.Width) / 2f - 14, 26, size.Width + 28, size.Height + 16);
                    using (Brush bg = new SolidBrush(Color.FromArgb(215, 24, 28, 38)))
                        g.FillRectangle(bg, box);
                    g.DrawString(hint, font, Brushes.White, box.X + 14, box.Y + 8);
                }
                return;
            }

            Rectangle rect = NormalizedRect(start, current);
            if (rect.Width > 0 && rect.Height > 0)
            {
                g.DrawImage(shot, rect, rect, GraphicsUnit.Pixel);
                using (Pen pen = new Pen(Theme.Accent, 2f))
                    g.DrawRectangle(pen, rect);
                string label = rect.Width + " × " + rect.Height;
                using (Font font = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    SizeF size = g.MeasureString(label, font);
                    float x = rect.Left;
                    float y = rect.Top - size.Height - 10;
                    if (y < 4) y = rect.Bottom + 6;
                    using (Brush bg = new SolidBrush(Color.FromArgb(220, 24, 28, 38)))
                        g.FillRectangle(bg, x, y, size.Width + 14, size.Height + 8);
                    g.DrawString(label, font, Brushes.White, x + 7, y + 4);
                }
            }
        }
    }

    internal sealed class EditorCanvas : Panel
    {
        public Action<Graphics> PaintAction;

        public EditorCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Cross;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (PaintAction != null) PaintAction(e.Graphics);
        }
    }

    // Editor da imagem capturada/colada: desenha por cima, copia e salva como.
    internal sealed class EditorForm : Form
    {
        private Bitmap baseImage;
        private readonly DrawingState state = new DrawingState();
        private readonly DrawingController controller;
        private readonly EditorCanvas canvas;
        private readonly Label statusLabel;
        private float scale = 1f;
        private PointF offset = PointF.Empty;

        public EditorForm(Bitmap image, List<DrawItem> items)
        {
            baseImage = image;
            state.Items.AddRange(items);
            controller = new DrawingController(state);

            Text = "Editor — Escrever na Tela";
            Width = 1180;
            Height = 800;
            MinimumSize = new Size(900, 600);
            WindowState = FormWindowState.Maximized;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 10f);
            KeyPreview = true;

            ToolBarPanel tools = new ToolBarPanel(controller);
            tools.Dock = DockStyle.None;
            tools.Location = new Point(0, 0);
            tools.Width = ClientSize.Width;
            tools.Height = 96;
            tools.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(tools);

            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.Location = new Point(0, 96);
            actions.Width = ClientSize.Width;
            actions.Height = 50;
            actions.BackColor = Theme.Bg;
            actions.Padding = new Padding(5);
            actions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(actions);

            Button copy = Theme.MakeButton("📋 Copiar (Ctrl+C)", 180);
            copy.BackColor = Theme.Accent;
            copy.Click += delegate { CopyToClipboard(); };
            actions.Controls.Add(copy);

            Button save = Theme.MakeButton("💾 Salvar como (Ctrl+S)", 215);
            save.Click += delegate { SaveToFile(); };
            actions.Controls.Add(save);

            Button paste = Theme.MakeButton("📋 Colar nova imagem (Ctrl+V)", 255);
            paste.Click += delegate { PasteNewImage(); };
            actions.Controls.Add(paste);

            statusLabel = Theme.MakeLabel("", 9.5f, Theme.Muted, false);
            actions.Controls.Add(statusLabel);

            canvas = new EditorCanvas();
            canvas.Location = new Point(0, 146);
            canvas.Width = ClientSize.Width;
            canvas.Height = Math.Max(50, ClientSize.Height - 146);
            canvas.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(canvas);

            Resize += delegate
            {
                tools.Width = ClientSize.Width;
                actions.Width = ClientSize.Width;
                canvas.Width = ClientSize.Width;
                canvas.Height = Math.Max(50, ClientSize.Height - 146);
                canvas.Invalidate();
            };

            controller.Changed += delegate { canvas.Invalidate(); };
            controller.TextRequested = delegate(PointF p) { return TextPromptForm.Ask(this); };
            canvas.PaintAction = PaintCanvas;
            canvas.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) controller.MouseDown(ToImage(e.Location));
            };
            canvas.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (controller.IsDrawing) controller.MouseMove(ToImage(e.Location));
            };
            canvas.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) controller.MouseUp(ToImage(e.Location));
            };

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.C) CopyToClipboard();
                else if (e.Control && e.KeyCode == Keys.S) SaveToFile();
                else if (e.Control && e.KeyCode == Keys.V) PasteNewImage();
                else if (e.Control && e.KeyCode == Keys.Z) controller.Undo();
                else if (e.KeyCode == Keys.Escape) Close();
            };
            FormClosed += delegate { baseImage.Dispose(); };

            UpdateStatus("Desenhe por cima da imagem. Ctrl+Z desfaz, Esc fecha.");
        }

        private PointF ToImage(Point p)
        {
            return new PointF((p.X - offset.X) / scale, (p.Y - offset.Y) / scale);
        }

        private void PaintCanvas(Graphics g)
        {
            g.Clear(Theme.Bg);
            if (baseImage == null) return;
            float margin = 16f;
            float availW = Math.Max(50f, canvas.Width - margin * 2);
            float availH = Math.Max(50f, canvas.Height - margin * 2);
            scale = Math.Min(availW / baseImage.Width, availH / baseImage.Height);
            if (scale > 3f) scale = 3f;
            float drawW = baseImage.Width * scale;
            float drawH = baseImage.Height * scale;
            offset = new PointF((canvas.Width - drawW) / 2f, (canvas.Height - drawH) / 2f);

            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(baseImage, offset.X, offset.Y, drawW, drawH);
            using (Pen border = new Pen(Theme.Muted, 1f))
                g.DrawRectangle(border, offset.X, offset.Y, drawW, drawH);

            GraphicsState saved = g.Save();
            g.TranslateTransform(offset.X, offset.Y);
            g.ScaleTransform(scale, scale);
            controller.RenderAll(g);
            g.Restore(saved);
        }

        private void UpdateStatus(string message)
        {
            statusLabel.Text = baseImage.Width + " × " + baseImage.Height + " px · " + message;
        }

        private void CopyToClipboard()
        {
            Bitmap export = ImageHelper.Composite(baseImage, state.Items);
            Clipboard.SetImage(export);
            UpdateStatus("Copiado! Cole com Ctrl+V onde quiser.");
        }

        private void SaveToFile()
        {
            Bitmap export = ImageHelper.Composite(baseImage, state.Items);
            bool saved = ImageHelper.SaveAs(this, export);
            export.Dispose();
            UpdateStatus(saved ? "Imagem salva." : "Salvar cancelado.");
        }

        private void PasteNewImage()
        {
            if (!Clipboard.ContainsImage())
            {
                UpdateStatus("Não há imagem na área de transferência para colar.");
                return;
            }
            Image img = Clipboard.GetImage();
            if (img == null) return;
            Bitmap old = baseImage;
            baseImage = ImageHelper.CloneBitmap(img);
            old.Dispose();
            state.Items.Clear();
            controller.Current = null;
            controller.IsDrawing = false;
            canvas.Invalidate();
            UpdateStatus("Nova imagem colada.");
        }
    }
}
