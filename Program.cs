// Magic Screen v1.4 (antes Escrever na Tela)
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
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace MagicScreen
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

    // Icone do app embutido em base64 (PNG 128x128), para janela e barra de tarefas.
    internal static class AppIcon
    {
        private static Icon cached;

        private const string PngBase64 =
            "iVBORw0KGgoAAAANSUhEUgAAAIAAAACACAYAAADDPmHLAACDRklEQVR42qz9dZxlx33njb+r6pxzuRmme7p7mEEjacTMki3Jkm05"
            + "Zohjhxk32Y2lTbJJdtebbBy2Yyd2YseMMki2GEcaZsZm7ssHqn5/HLi3R5Lt3/M8o1erZ7ovnHuq6ouf7+cj+P/vj+CmmxRPP+03"
            + "frS5N9PWdbWy1A3AZSYwK4zRXQLyQgiEAQNgDMYAAgQGhAyfbjQGgzEGEf4GMAgBAgmG6HdgDBgR/d4YwpeL3kMYDAJhojcUpumq"
            + "BSJ8a3T49PhdEBiMACUU2hi00QgMIro+o038yYlfRUQvYYQO/x1dmBEifigIQ/j5RXjNWoAUjesNr4TkGUKisDDCIIVAJvdHYgBL"
            + "iJIlrSljrNNC2Lu0qD47On3iJTgwHn/Mm276mPX0048EjU/40yzoT/3nYxIe0dE/nLb+N9+tbOu9BnMTUvZIKdEY0BqNCW+sAaF1"
            + "uHDR6otoAZM1MgaDxojo30KGvzWENxYBOln5+ElIY8KbG712/Gui10xWKdkDIvm44es3v17jRphkAQFk+FoYQDYW3jQ2aXQBGCyE"
            + "jB4hoqcbEW6+eNMjwTQ2RXgQDFJIBBZS2EgB0ohwE0iFQWGEwhEKRykUDoosSgmk0BMI+bTQ/PvLJ//i+4AL8LGPGfnII0L/f7cB"
            + "brrJik691bXube83Rv+WlPYmISQm8NDaN2ijjUEYYwQmOQQYrdHo6M5etCo6Xqh4A0QLZAwaAQYk4UYQiMQSCCHC5xgw8ZGO7318"
            + "ukW0yIL/x3+ECBcq2Zwm3hQAGhlu88ZmSf6YRbdYyvCzCCEwgQgtW9PjpJShZRAKKQXSxJYmtARCKJSwUFIaJZWxTMqknJzMqpzI"
            + "OK2kVAZbmYNOyv4/o87nPvv000/7kTXw/99uAMHHPiZ45BG9ZP1DNxnb/t9GiO1+4IHvBSLawEZrEZt5klMdLbAxiYmPVyn8e3RQ"
            + "BRijozUU4U01BiNEYiWUadzQ5LmAxiDjtY8PtQl/RrxpxE9pD5NVbrYYJM+Pfy11aHWEvPhV5essfngLlRSN261V00MiNyEi1xC5"
            + "KyUUUqjoBIU/V0JFXzZSWCjlYMuUcUjpnFWgJduhCplOtDKvKuH/zueee8/TH+Nj8mEeNmKRP/ypN0DD5Pdsfe/HhJQPGzTar/t+"
            + "oKXURorANDvUyM9H/lwITKCbFi3cAOHvdbL4AFo3zLAwjVu5yCxHb6MBE1sKgsRKYCCQII1BBSxavJ/eEF70aCmSzZwsUPIY8Tqv"
            + "8fq3UwqBEAaMCmOB+HGiEQdIKTFGIok2hJBIIROXJJDYSKRQSGmhpIUUDpZMk5YZclZOZ51WXch2W7ZKY6fshz/91Jse+UkuQfy4"
            + "xe/tvSOnB5Z8XmDfr72qxgTGGJQONErrMECK/KHR8UmPT6RB6HAjBMkJj0579LjEE+jFN97SjdObXGj0kCA+ivFG0kQnKHQbwhis"
            + "eLNc9OliF4KRjd2WnF6zaAMIJFqEn0k0B4G6sXGJ3FRT0PBG5iXcBAi0llGsY0IrEvkYKQXGSIQQWEJipMAgUQZkFDQLFAqBFBaW"
            + "tJFCoVQaW6RIS4e0VSBlZ4OM3So6CktlNm1/K9Xb/u6P//u28httAvlGi9+1/sE+Vix7SqQz9xu/4kuMFFIqEV2QiXZqbNJjX4kg"
            + "sQJJnJWEfURW4LU3CAwSg4piBS0iFxF9mej0C0ySOSBEeEjDKCMKrgTBG6yFMRp0gMCP1l6Q+KKLfD9CIkz4GY2M/LaOzEoYmUT7"
            + "RfxUnrQp2A/jEwxCRIEkIvm7iFyb0OGXie6dQWOMH34nQOsA0Ghdxzd1aoFL2StSri+oUn1aTs2f9ms1734zW33qT9/zat8jjwj9"
            + "sY8Z+ZM2gOBjQO8dOdXV/W2ZymzXXs0TlmUZIcOoXCRn4nU+ZpQS6SY/Hfli+Tou0pjw9Ic3PDSxMr45F91WES2+wESbwiSxAlGE"
            + "b4S56A0Wv0oY1FnRq+jIvCche9OhNpE9CTekjHdjchXxav70QaaOAlaBSTZYuOVFFE+I+GNgjCbAAAHGBARxTCUM2gTRFvAJtBc+"
            + "1tTxTZVaUKESFKl6C1T9sjUxf9arlGvbKxXx7c/+9miORx7GLLKroBbn+B9T/NsjQedld3xN5Ao3m2rVI9B2nMMLA9po0JH5jRYj"
            + "jP1MdFOJomOS3SuJw5Bo0S7ehTJa/CjVaoT0NOxtZIJ1HF/Ewb8QCC5eaBab9rh2EPna5v1hhEILg4zey0RBWbwvTBKgmSh6F80H"
            + "+o0sfnhvhFi8gePXFTr5nMIQpo+Rz29+ZUN8MMLvMrlms8hyxp/TCB2ePRFZJylUzS15abtloOR6W//k0Ls+z003W0+f/VcDj1xk"
            + "AR76kuTpR/yOGz/6Maer717jeR5gJ/tdiMSMx1G9DvdocoONofGzOLhZFDqZi8KlppsUmf2AxX4//qzJ9+YNEQdpJnYQJIWaOMgy"
            + "sW8yEoQVmnapQssR5eTSSNBxjh6Zfh25oeY4IT70Rr7O4kdxUFzsEqHbkCgkMtzk0cKYRhEkKh6F16yFjryLAKGisoHAyHDj6Siu"
            + "0UKg0QQE+MbDN3V8E/7E4ONpl5quUvUqVHXJPj950nOr6t4/fs++jz3y9C3+lx5qrHtoAR56SPGVR4LCFT97TWZo2edM4Pq4nhUE"
            + "viAIQEeFHQxG66ScZkxkjkVTcGXMRab7tQ4jTn2aT6uJXif2x+KiCt4bRa4iysFj4yyToCyMuBs+Vja2hhDJaRbCJPWHxJo0xTPx"
            + "MjbCcYGQTVamkd2GrxEttJQCiWo69Ys3R3IdMrYA8SaVGCGj3R9dt5SIuB4RrUTjWnXorkwYRQkRW04dR9ggkPW6HxSy7bdu3/y2"
            + "x37ny6vOPfTQl9ShQ182FiDYuNFgsLPLhv5R5VvwJkoCKRtBamQvTRT0aClA69APRwWcpDp2cdQd5/mx+bwoEIhTRtFUK5A/OWlP"
            + "bkQYVZkkGwiIYwgdve4bZXqysfkiKxa6NB2Z/TiNCP10UsnERGmoaET/0eeLXZlINkwUqCIBhZIKrf0wfY1tYBT5g9UolEkwKKQ0"
            + "CKHC+5v4ljCY0MYHwt9JYdD4YARaGxwhIAhDZmlAeFIsiAkxO9uOsIN/hMu3b9z4UAAIxU0fs/i3R4K2G375fZmNW34+KM76xq1Z"
            + "eD4EHsb3EXEEEwVOIimlNgKy14umE4NsYlvQCNLCl2wUhAyNSqC86LibpHxsFm0yIUQSb7zWwYRppBQiKtHSnJIs2hFCmkbpFoFA"
            + "NcrRQkaPSWLNpCogojKvlKBkmJGAQggryuMVAoUUFkIqOlJLMEh8gqj8q8LXFzJ8ESnDfoESSEsilERKiYyCxrAqGuWh4iKrhQ6t"
            + "DBKNDhdeAFKFNkwKGfie357p6xvsGTr5D/+xfc/HbnrSkjz1cAA46ZUr/0hk04bAl6HbDBpvJBqrYoij9YuSuKQItHixGtFz0y03"
            + "Bq31a8y6Cd1w6OuieMI0NV+IgjLTdAOS5YiKLfH9bISgb5SVmchMNjcMdKPmaxKH3zCn0XtJKZAqWnghsKSN1gZtBJZykMJCSguE"
            + "Csu40sJoyaquZXTle7BkBiVTCGkjpA3SBiWRlgBLgW2DbSOt8DuOA44CZSGU1WhJRcFweL/CeovGw9c+vtEEJsDXdTxcvKBG1SvK"
            + "anXBZFTLHwHOw0/dHEiEMNmt774ztW7dmsCray2FxETdMCURSoESkVENfZPRYdcsOTTJBqAR2ETHRYuGL08aKLFvFw1/a5osqpag"
            + "pQmDQiHQQmKkwkiFkBKjwtMSP1/GwbmQjT2rwu9ahHn1a0v0TWlfErUn4Vj0upEriUIwKSRKqrB2L1TYvFE2Bti27BLWL12PMaCU"
            + "ir4kSlqk7DRDmSEevOcartq8iRanHUs6CKkQtkI6FtKyMPHiWzbGsiBlI3MpZD6NytjgRGsiGzfLxGmrCCsEoaUO8IxHYHy0CfC1"
            + "h6td/KAqZysTOiXb1lw29Ft3CiGMAmi5+aH/kb700g3+6IimUpS4NQgCRBBAoNE6iA6GjnJ8E9XvG4EgUQGjOcgxr5OamaTBEQct"
            + "UbcsWTyJkBZIhUImOXP4Swsho3LoRbZBxpshSeWigMiE+bYwi4zG66ZuUjTyeyHC042IgzqVlGFDEx+ab8uyCbThoSvehhGS4+On"
            + "SDspjDEoUrTaXaxr38BD99zIh3/vZlau7KV0HorlgKquo5UBS2KUwEgFjo1K2ci0g5XPIPNZTDqNUGFPQWgRxjtNRai40ym1STIV"
            + "GQWVgtA9CSGxwpqizjutouLPp85OPfklC/Ld1tKeW7RCoH0VR55aNPLZ0GdH0ebFIbhpampIgTHRgpow/08sRNy8iWoIOrm5TmTK"
            + "Gv2BuBuG3Qg2k82DjBIiEe14Ef07Kt3HfX9NI1D7CYsfZwqmKcdXEgQqiQOEDCN639VIabAdJ7QExpB10vzjU5+jJ9NLd34J47NT"
            + "XLFxPX1dvXzn+WdB+nzrCZ/lG3p58ZWjPH7gJcqiiGe5aCEwlkRYCqkU0lIIx0IW0gT9vbB6kLS04Mwoc68ewjIeKccicMOCm2kq"
            + "o2vRaIQZqQmEj0QSaB8lA+rah6CqKt6CcKzMLbCkWzk919zZcs+bP6QdSwdjo5JaFeN5aM/DeAEmiL50o/AjBIR9GL34JuqmzYCI"
            + "SsbNgUJsq1V0Qy2EZWPlCmE0i0Qpicw4qEwO7Rukih4rRRTQqSarEQeJIqmzCiGSeEVGlkE21e8W1+8baVwjGwktVBD7dMtBSiss"
            + "IBnJ2+6/FxNIJiankULhWA7GGLb0rsPVGt8N6O7tYMH1OT0yilISISRlr0ZpAg6dP8FwZZSa76Ls0NRb2RRWPoPKpREZG5lNUcyl"
            + "2fTOO3jkXTfzpk09bFiiuG59O+dOTzE1uYBjybDuoBsBeOOY6CSdBRl3EKJ2sxJKWNqSKjtenntBpocGb5C9SwhcNwp8IxMaLZ9p"
            + "CpwW3UrZKLmY2NfKqCcQnVgduwLTCLyFFS66kgpLKowReJUqSiksy8ZzQVgOlpPCsVM4WOQ6e+l7010IYWNZod8VloNSFkrZUcBl"
            + "IWTUKkVhiTDtSkyklGgpE/PeaGQ1VSOFQIrwmro7uxjo6092ipIKR1lMTs1S9wJa2jKsX9NPveaStTtY3bkGH4NjtzDQvoK0aMOh"
            + "h9uvejOdbf205Fs4MjzB6FyJjUsu47rNd6BSBZx8CyadQ7S1YHW2QnsBv7uNGz90H+/Z1MY1pTPcpI+z4dSTnHz8ed5x1zJyWYXn"
            + "NYJurTVGB6FljSIebXQUmAYY46F1HBP4eEHFKGVTSLXeYJlc9nKTT8P0RFw1icq1JimemLh23VRrN01pn4kbLc1VHRr1ayFUWKoR"
            + "Et8N00iZttFG0NJWIJNRTFyYJpVJsf7q9Zzadxa/WgYJypJ4pTILL+0jk0kT+AFOIQPSUJ1ZiE5mAMqgTZgGSTSiqVWshUYagxV7"
            + "LRHmznGTKvQAKvSXSlIr13nnW+5l/YpV/P6f/m+y+TRu1cMEkpde2kVLWyvGTfHWB24Ar5XvfPUwwyWX3pa1FLIt9CzJ0t05SHtL"
            + "GznVjtea5eTcAcq1Om3ZLpa2baBrcAnHZyapKp/bt63nVKvLwYxHJp3iwVu3sXL8CEMHX6FwaQ8X9h3l698/wme/P8195RpXbm7n"
            + "+89M0ZIOXaRuACuSw6bRKMKYzVcaiSEwHoEO8HxXZGyDrezLLdKp5dqS6HpNoENTHxcxmutwRgi00GE85sfxwUUl3ugHQsZtUxn1"
            + "6hVKSIwX0LF9K0GtTuXwKTxjyLUWWH3NVryXj9HZmWdw80qsTCcmcMGSzM/V6MymkKKFEwf2EvhlMq15EFCfr4ClsFIZgloVGW1c"
            + "dBgshTtAI2PomGhcr0zifZngD8MCj00+Z/HoY8/wTGY3SBvPDejr7uRNd97A1775Mu0tnSzpWEZxcojuzg7e894h+gZtMukCjoAV"
            + "a3LMT2mybYKjeyvcd99KjhzbwMnT8yzMVTk9M8LcmZMMda9iyilxTgr0pkF+75Z1KAtKj36Z69uLbL9qCfsef4p/+NJZnjqoyWYd"
            + "qqUag8tak6wl7nUY00BUBpikdG9EgDGCgABhXDxTo4YtMsZDGLnckpbdJQgwnitM4EMQhAGUCZusYXeuYRmillZzUt+ALwEq8pUh"
            + "QkMjVAhzUtIGYRHMzGLZksJgL+3LB1i+ZTVTC4bu5ctoywq82SLac9FGgJUh05ojk06DW2fL9nWsWN7JUz84hOeV0EqRamvF7uii"
            + "fvwUrja4tRqOY4WBoTEYHYRBpQgi76hplI8kMslaJPl0C57vIhSMTE5SaA248+5refW5V9m8fBPtbUPcdXuGK67YwBVXDTEzE2B8"
            + "j8D1yaUkJw7Pcu5kmQO7XKanKzhOho6WFrra8yzvK7Dlsg7GanVsVjE8McWTuyexnF5EX4bBS5fynq5W+vwZfpC18WfHOPDYcT77"
            + "1bM8fygAlcH1fVYMtVL3DNrz0GmVlKuNbmqAmQh4IzXaBAQIpPYwQhIYH1fXRT2oERjdZQltctR9pOejAx+jfYT2Ex8ZRD5ULzrr"
            + "r63PSyGwkpZmZE47CwTFCpYfBo8yn8EJDMsvWUPfxhW8+vR+jj6/j9Jcibb+Tg6fLJPNZzGOQ25ggFR3K7m0wq8F6Ol5nCycXoAt"
            + "V19Lza8TeBOcO3IaXSxTVQ6DA620tqTZt/c0ypYQBFHrN4jKswYVt8RjhI4Mr10b2Dq4joPDx1DKIZ0u4Amf0mSVnD3E0Kb1rLh0"
            + "iLe/+0qmzhT53lcOMDo+y8JEnQvnS5Qqc7g1j60rBnn+/AHq2sPyHToyHRScNq64ZJCf+fXNdAmH40drFO0sG2/oJ93Zws6UTf+g"
            + "w2PHdnJ3m8NdD76TnU/8PX/9lzvYdQICVcDXkkLKYvPqbj7znRHStsJEiJcQlexFtRSVLFAgQsyBDpvHYX3T+Pi6iuuXCYyfs0zg"
            + "I6pVhB9ECJuwB43RUVExzucV0vhJbm+iznJc6rWISq6msTmc1gJu1cdP2cjOdobWLGfVmm52PruXCydHCKo+haW9ZNctpwJcfvca"
            + "+rMZNl2ynJZ0mqv7sghLUBFwdmyecyUPt1ihuOCz79ULtOb6qQQZqlOzCCfH4NJ2lvTk2b3zDNm0ha+jdpcIkcVx0ST2B0KGGYMM"
            + "Mb28cno3KSeHcCUfeu9tnJsoMlnS/O6fvZUNlwyw86nz/MszLzB8dpoTZ6fwTMDt125i61WDfPFrL2NlNcemLjDU1cvCjEu+y8F2"
            + "DAdOH2Rk7zDf/a0T2H2tdPZ1s2HrCtosi9mBNEtXOWQO7mZrW4GCmuTcK5/g8m0B993YyqunZijXwy7lzduWoAOLfUeLtORstOej"
            + "45pMAryNN4EJ3aAMYzNjDIHxkTqsmHqmRmDqWGgD1Rq4Hvh+GEkGASLQSY5PDKFImjbEiUZy+hVhIUNaWXBdsATuuTHqNZ/L/vgX"
            + "uPn9t/GfH/k4T/7n46QcC3xJbmiQnks3sP6mDSxZ0kGrEFzdnmbniSleODtFp+jkhePTjJ+apqs9R9UE9A71smZlK9dvXcqxc3Ms"
            + "W9bD0RfPMT0yxdkzpxhekGy+ZhsnXt2L5TgYz0cYgVY6wjMYkGG+LIWK6g8aIRUtqTyinqEl38OFOcF1t9zAFVd0MTFX5R8//gLj"
            + "J8dYqE1jLB+R0ehaje89/xSOZbFQ9djYabgwVUQFvfzC++/nsR8eYaY2Q3uug/7lHRydnKA+Os/ZuVl2jkyz5S0bWTvUhdnxInd3"
            + "tHPpYDvTO77Ds196ir1HZ7iqz+W3bivw59+dol7r5qHbB/jH749hKQsVtYllNMtgmlBPcYdUR/V1EeEnA+OFqbGGuq4RaB8Lz0fX"
            + "axi/HjV9CKFIOsT4hy8Y/juEKAmQBmUateiwXSoxTprUYD/1kyMoWxD4Pq2rlpIyDud3HKR0YRxhBNn+PrbddR0rr16HdlKM7zvD"
            + "i88doVh2+ecLk0yPz5AvZPnBQgnhhc6tZfMGJvYfxnbStPe2093Twur1S7hl+2o2Lr8UtwT7dx1h18sHGDs1Qa61QOB5IASBFyC1"
            + "INBB1JMXIXgCQyGToe75BIFgdeclfOCO29l/YY7Lb1vK8qEWHv3mQV7ecYpyeYqFyixtLWlOj5xnemaGXFoyVfKQImzY1MqaYq1G"
            + "p65yxD/EM+eew/IcNm5bwfhcnXWDG5ijzEiphLUhS+qGLsqPfZ+393dx7doVTO76DM8+uoNvvlRj72mL5/OKn9lU5BM/38+jp5bw"
            + "zJ5pDhyv0Z5P4QcBQmiM1gghE6xlXLQLg8C4iS8wIkCg0CbA0wKMT2ACVGrgkoedtWvQs/PoWhXpuijXD/H8cVbgG4QOzUwI+gwR"
            + "NGFjRCKlQqQzDF67lTvfcRvDIzN4pTJORzvdG9dy8gfPcuwHLyHTaVbccTVXvece0kvaGDs6ztP/+RRnX9jLsVcP0qJcZs6MUEgb"
            + "Fo6fwyzM4xcXMNUitYlpUhmHYPQsGa/M2Klhju89zfe/8TIzNY9sd44bbtrAku42jh8cJ9vRhqUE2tNks2l8P772+JottNZsWbeO"
            + "XLaVlrYuEFkGNq3ltntW4deqfPz/PM7mzb2sWpfm3778KNOlCcYmJ1koFbFtCzfwwjK5ACN8SjUPKR3qfsATT+5FywDjaNqX5Tk8"
            + "dpaxSo2BlUvIXr2C5e/aQv93v8tdBYs7b7qemUNf5rlvPMaXn55l1zmQVoqpSpqjo/Cbf/RmOnuyfPYb0yirgBJhjt/AXpqmAZZm"
            + "JIaKyu5RsywavIkLZqXyLMrp2/qwvXYVwewcVMoYr4bwfGTUC9BB+Gbx8EZcfpPRa2FZiGwW2dXOumsv49Y7L+PQsfOUawHrbtxG"
            + "dXwK3ZJBtrdy1Xtv44qbLmX+yDQ7vvQ0u3/0CvkWSWFwKa1drRx/6QA9Ax285ZceYPePdpLt7aRv6xrmLkxBdQG/WCIol8inBbOT"
            + "8/QubWfj9hXsf2Yfu589xL59Z9i4rZ93PHQ9XlFweN85WluyXHXlek6cGEVIC6lslGUjlCJjZZieqWFnWnH9FNfcfhmXXrmaPXtH"
            + "+cFjL3P2/GmKo3M8/tyrFN0idbeMF3gEJsANfAId4Pte2IiJTqAUAlcH5ApphCVwleH0+CxOIUfJq8HyFi75tRsJPvU5bi3AW97+"
            + "NhZOPsrORx/l28/P8fShAM/YeIGFo2wQeXbunYLTu/mr31tNrW0Th/dNYVngBQEBOiz6GD8ChYhG2TueLhIsmj2QUXpeKs+iUks2"
            + "P+ysWkkwP4ep1qDuYlwXo30IQuh3OJmjk8KOESbByslU2MrU9YCp0SJ7zk8y+spBOof6mD8/xsjZca5/7z3c8d7byWjJD/7+G5x4"
            + "aT+VhQWEW2KuFvDgR+7jpjdfwXNP7sWdmGbnD17ELVfoXLmUD/7ifRw5eI65MxfQtTJomJspYgIfO50iVUgzdnYC6Vcp1nyefvIA"
            + "8zPTvPcDN9DSsoQDB0Y4dOg4qUw6TGuVhWNlsKWF5bSwZeNWjNPGh3/zXjavW8YXPvskw1MnqVRHOHjiGAcuHGauPIMOfLTRSAk1"
            + "16NaqyEkITBL+2it8U3AQOsAuXSeea+Ish2EbZPpaMUPwF7Ry8bffQDxr5/lGn+ad/7SR6mPP8+e73yJH700zXf3uNR8h0CHDTFB"
            + "hvuvbsXHoa1rgDu2jbH+2uvZ81KJhdI8da3xgwATZ20xaispx8tFOEYpmkbXpKBUnkOle7c8rFavhGIRUa1ivDra98CLYgANMtCR"
            + "BYgCQhmOMQklwFa03Xod+AF6fpZKsUbr8iUUslkqk/Pkt6zmnvuuYv7YOb71me9RrFZx3RqpvENlegpTrHDu5AR7XznEwqHDeAvz"
            + "eJUKxteUZ+Y5eugCE4dOYnwvRCBpP+lMVmZLXDhygdYlXbjVGrm2Tky9yuzwMDt3HuUd77mObZdu5MjRSXyvFjZvtESpFEHdwrFa"
            + "SaWXcMsdl7NqoI0v/PtzHD2xn2NHj3Py1DC9fTm6OvLMzRbD50pBqVLhkvVr2bJ+NUeOnyCTSgGCNqeDABfbtggIqGoXlAUZRSAt"
            + "dGeey/77u+j8/ndZd24/H/7DX8GqHOfAtz/Lc69M8a2XasxVrGSETsoMV6zIc+eVA3zj2U4u3dzDNfe0Uw/Wc/yZ/Qwv+FTrPp4O"
            + "c/1GU0g3prCEiuJ4nUDs4jEqIQWV6jzSaAOeB34Qdd4ihF0MttSNfrNonmNTEhw77NeHzTl8P6Cjt532tnbOHb9Ax53X8rYPv5kz"
            + "r57gc3/7LaRbwx2fpj63ALUKuuZCpcTc/oOMPvMqolYP8YcaRKAJimVGdh7ALxXDlMfXmECEjanAgAmwlaYyMoxyK0wf2Yc/NwXC"
            + "Ynqiwl99/HsEqszP/+5baV2yHONbCCtNJtPKNds3kksPcP9DN3Hn7cv49N89zsTkKebmRhkayJDOGFzPJYhKrcYYfN9HYJiZm2V4"
            + "bBSlRGghAS0DhFKMVcaY9qbAtvBtCKTGtQO2P/JOljz/JL07nuADv/ez5MU4Jx7/Avv2TfHozgoTRRVlqwZL2nSkbH7hLUNY+Tt5"
            + "2zWX8cF7ZhD9NzB3ZJZKLSAgbE/HI2NCisTUK6mSyF8QgDAEEaLbRMO4WoeFMuV0rn/YWb4MUypi3Bp4QXjiA4/wWQ3QoRBRwCck"
            + "xtMISyIdi8rp8+D6aAO9vd3kVIq77tnOBx+6jqmTw3zur74CpTJB3aN9YIDONYOceeUAwq2HwaXRtGQzpKRNpVaPotqwdRxmJGEe"
            + "q1JZTOCHqVzccPI1+WwKALce4NUCBtau4ud+8V52PHOMV169wOBQntvvvJQzZxfwUnl61qxEzDu8412Xc+UVnfz93z/GsVOHqHke"
            + "01OTWClDpVZlcnKWuYUylm1FWD4fZSmmZucZn5zASacSDERVV9HCYFkOwrbAspC2wkOz7c9+ltXDx2n/9tf46Mc+yOCAw6nHvszO"
            + "V87x9RdLHLgQRvKB1liWjR/Y/NxtHSxfdhmb7rmXW28/S35lDl29gf3fP8rzJyoUqwEVr44mDNa11lEFXzfQ09FQo2zApCIgTujC"
            + "q5Uiym5f+7C9bBm6UkbX6+D5oSWIwCAmsgox7Coe2kwP9mIUGC9AZdNIZZHpWYKV6WTOwIPvu4szrxziH//P11i9dQ3ptGL8+DlE"
            + "4COdNKXhUZQ2SGFRq7lcumINnfkCJ0eGsZSK5g/Ckq2O+hNGhwiXGJYem71KtY7reiil8L0Ae6iXmpPi2Av78fyAc2cm2LJlkNvv"
            + "u4KjI4ruXCtdg21suayTv/q/T3Lg4AkCE1BdKOK6JabmiujAx4rQNwYfI8MSeBBolDRYlgrL4jKaalJRy9i2MLZCpmy8msuG338X"
            + "G+w66X/5NO/7nQdYv7WfsWe+zb5XTvPdHUVePO4TGIsgCFvfvna4+9J2bti2jM8+1sNQ7zhrr/HQqfsZf3qGp549iw7amSvWWVio"
            + "IX2LQHhoExB3c8NT37QJ4s6HaCC4hRBUq0WU07b2YWvZIEG5iHHrCD8AX4dz/dpA0DTdK0BaEt/12PBzDxC4PuXRaZy2Aq6RbHrg"
            + "Dtz2Vq7ftoKp85P829degHwOx/MoFysI18UrFZk5fhaFQQeaINBYlmJ0epILE6MgDH7gRlG1jvxXnIL6CSo2GZdCN2DVgY+yLRbG"
            + "Zzh94CTdne0sTE1jWxlOnw64/vplXHfzINWhVt7+pkH+9SvHODtboT4/TGva5g9+9S0cPnKG6flZlCXRgU64BgxxQBwkABSUSBBM"
            + "YYahwFKolE1QqbHm1x9i64YunL/5e9750ZvYfvMaJl98gkOvnOAHr8zxxH6Xiq8IgriJY7G+P8OH7unnE98DJ5vhoetfpn3FdQj6"
            + "Ob9/gh3PDzNbrTAxs8BDb76F9WsGOXDwNMaOBud0WAzS2iRDMDF+IkFPhfh1atUS0hiD8H2Ejk581A8IP3wT6iKCZWkNKp1i/ye/"
            + "ztShU9hdbZDN4vX3sX7zMn7nXddwxbYh9u4+iazU6LEEZ84OU87nMKk0xg8bTL7rEgQBge/h+XXqbhU3cAm0B1ojjQ7r2/EXPhAg"
            + "jEZEZWoZzdAZX6N9HzLpcL3qVWStwvTkBJ0dGYrFCgvVKv/xoxl6Cg5v3dzCC6dcTFc7rZZLrV6iXCzy+A/3MbMwixRhSTwZLknY"
            + "PHSEuxdNU2cRqliCVhJl2/gLZXredSuX3byJzN/9Hfe9fTPX3L2F+T0vcWLncV48sMAP99YougI/0EnUnrXh5+9p49+fnGfXmQpv"
            + "3v4KKy5dxsmnMkzvnaB77RKGhgaYr1ZJ6RwtqRzZlINtpZIZB6KqoIhjM7hoJN+gExyMQBKYyOwbZMxeYXS0i6Lv8RCjkGgZBoCW"
            + "lFiZNLVsBn9JL0vuuh7Z28G50TkOHTzD5MQ0wfQ0LYHHDW+5nt//w3fStXUNvpD4WqOjxdbGx3hu1ITSiPDQh4GeSSgGop0d2QIT"
            + "YxJDyyBMEBWqTPQ8g+961EtFJieLBIDTkqfY1sZ4JWCtLRlDcmHMZWJ4HIlhpjLLt595hvlaNQF60jSYCUF4HqQAJZBKhhM/ShHD"
            + "pKVj4ZUqFG65jKvecwfOx/8v11/Zx53vvIrasb2ceuUIuw7P8q0dJaYqEj+c48K2bYSw+I0Huzk4Yvjyiz73XzHHe+7K8syOdfzd"
            + "X36Zp792iO41eS69bh1LC8tYtbGDz33xcb72jWeQdli4Mzps18fYRr2IU0E0TWPHNR2DFNpgAi+cRo3ShRAdrRPYtIgiRxQoS2A5"
            + "oZmrWzZX3X4V2992G/fcsoXWXJrhSo3de05geS62Uhw7NUJpfIby1BzV6fmwtKw9ZEc3SilE4CGNj4hgZ+ggYv+IJnlN2J4OjImC"
            + "nSAckDRhoyrQhP5PBATFEtoLItYWjUGhpULZKabLhu6CZHmnzUFXs73fptVRZLJ5UA6rBjeQy+cTaBgxtCzqqMUQcSNFiLWXEqXC"
            + "SpsSEmVZmLpHasMybvydd5L/20+yqddw/0duxx8+zZlX9rP38DTfeqnC+RmJryU6kFhK4LmGt13XRm93lv/zrXmu3Cj403cFnBK3"
            + "8+d/+TxHF2q8uPc8p56fZdubexha2gVaYBUCAqtOSkYj5cTg2sa0RDh6rxdZgTAzDKK5TRNgPC9EAWsd1f9DoEQ4HNc8oh3eiLob"
            + "4AmFymQpGRt6unigJU27CKgbycScjyV9qjPzSAM7v/sCn/gf/87EqwfQxTlM4KKEQQZ+xCEUj2lF4E4joqncaEwaH6l9RGDCL21C"
            + "TGKgkTr8IpoEIp7pjwpWces3l7G5uk/xwqEq//M/JxhQkmuXpci3t2M0bNt4DflMO76vI/STSngC4hlHFQ1pWCpcfKHC0S7pWKGp"
            + "asty+59+mNb//CJ95VM89Ot3Yi+MMrxjHweOTPHtV8ocHRVoI9BaIy2B0YqtQ4q7r8jxXz49ip1S/I+3L9C26W5+9eGdiKrPhqHV"
            + "vHrhGJ//p1eYn/a49MalVKbBlg51V1NxPVQE5iXZ/ET3hGSMv3kT6MhSSmMM+B4EPtoPAaDosCZgItMfw6wlknqpxroHbmLtW25F"
            + "CYcDs3W2tabAlrRnHE6dGGPqyHmGD5wh21nAnZvBWpinfuI81OvoIAAj8EZHCNz64hFuEzJ8hKtrXmeYQ4cDKxHoKWEEi8a4DD4G"
            + "L/IXIY4vcDX5lgKXr+khW/bZ8dQMZ587yPcePcmWze1IFZDLZfny9z/D5NR5bMuO/Q06Ok0q+gpxhhIVbQYlFcoOoeq+8Lnhz3+R"
            + "rheeJnfoJd77e/fRZlcYf2Uvhw9O8I2XSuw8pXEx+EajJDiWoqdF8vvvXsbffneB0yOS375jgVvfdDO//Q/T7HxpNxeq4zy650kG"
            + "Ott55eABHv+PA1x1/yBve+fltDvtDCztpr09R73mY4loZkBaTfOHEZmGMIuGcsKPaJBhtc/HBDr80kFihuPun0mmdgVWNs3E8Cwj"
            + "x8ZQ+RZW9XUwYtk843u4tYADey+Q68xjDLQFC2REQK1cw/EDlnQUCFwXEehoNEokC7uY1q0peBHN49Ux4Dd+fGj6k7Hzpg1hjMB1"
            + "Dfl8DlUztFuGs8OaE0dP4i2c48kf7cKt1rnjylUIzyHj2FhKJkUwKQxWPPYVoZqkFNjKwlFhnd6yLVKpNH65zLb/9iFWlUbwvv1l"
            + "3vsbdzHUbzG1cw+HD1zgsZ3zvHi0jmtCvy8EpGwb6Xv8wbuW8NQRj++9FPDWa+r8/vvW81eP5/n8575Pts1iujLHUmcAXQkIciV2"
            + "7jzF5JEyGzcP0tvaQYuTp73QRsbJgJFIoxYNysUTViTA3AZIxMQHzkTmVDTDd6MASEcxgIijR9ti/swoXRkH13K4Zv1SuiyJZeDQ"
            + "ZIlbb9pIbW6eoFbDr7rkrBxSCCq1MhNTE+GGDLwQdNLE+NHML0TM+3cRJ6BJMHAiGYxoHkERhJmKNNBayLC0u4WOfI6B3l76ejrY"
            + "8+oxju07yPK+DMXpaZ55+iTL+lpoTxUIqhZGR9VzEVfRTTKtbSmBJSW2pbAdhWMLcpkUprTA+l94kEtXtTH3t3/LWz94PZs3tzP7"
            + "6k6O7TvHM7vneHxfjZqvCKKANm1bGN/w0Xt7ma8H/Nm/jbBtrc8//XIfj89cyh//2VfJ5SzqnofCYUXbBg5PnOXc/DhnpqbYv2MC"
            + "d9qhv2uQkdPzLEwG3H319RFUOw7kG2M5YdAcMaNE8YCMMg9pTHSIYn9rBBgVAimbCB2aIeIZoM9I1g52c9pOc36qyHqpOLLzAnt+"
            + "uAPcGpaC0YkqE5NTYYquA1w3DvAa/H7xETcRL1AydGia4vBmNLIw0UZdNHfUBN+W1F2frRuGeM/br+f8mTHaWnJgC9zqPMuXWOx+"
            + "9Qh+ZYFzR8ao1DwKKZu7bryU1nwB3w8isIhBqDDXV9HJTzsWaVuQsiGXs7HdIitv385d911J7X/+GbfevY5b797I/N59HNt7jpf3"
            + "zvLorhozNUUQ9ekdW2I8w/1XZLlyUyt/8KkJMhnNx98RMN9zDR/9w+9hUw/pCjTUgwpfO/Nlxt0JbGmTy6Q5enKM/DJBJtVOd0sP"
            + "qIDn9+2LeIZ0Y5T/dRjLYsKuOM61RDMfTWz2YyCICU2piXDz4SyAQc+VObz7ON0P3sTho2Ms27SEugv+xBRzp85D1UV7Po5SkJX4"
            + "xXpjnCyCKcQAxmQKt9n0i2bipga3TEwcGQ4miwYZlWgioTCSdNpmx+5T7D8yQmtnO51LHY6em+XgwaNU6zOUKzVsVSbvTDM5UWVo"
            + "ZSfHDx+hXC2iFOgg3PiWCgtfEoNtCRxb4jiKVMqCepXWTcv5md95D+Of+Bjb1rXw0PtupHLiCMf3n2Xv4Tm+vbPKyEJIoKm1wFES"
            + "28DWZYIP3dfDR/7mLHMlwX9/e5VLbrmHe/5wJwsTk+RbMmEwGvEbONIibWdBO0xPlZm5IEjnBUsHOxka7mNZf4YDJ04zfGIMyxIY"
            + "oRLWVSnCARedILua7xVIjIbAx/gaEwTocK82zHEUAWvXxy9XEYFBpTK4fW3I3h6Ck+Ncl3dQrs+FcxOkBfQOdKGUoObWCIhiini0"
            + "3MhkDjBm9TAXjxsv4vhpSl3iyeCYxKGZbKiZTUYIKlUXPwjIF/KMzWkmx0eZKw3Tmslw93VXogPN9MwwioDe7naOnBqmkHfCATEp"
            + "o6HScK4un5bk0pJ8WrKkRbGsFdYtb+E3HvlFljz7afqdaR76xbeg5sc4c+gsh47N8709FU5Ohbc8CMKPl7YE/a3wsY+u5v98a5Ld"
            + "hwLedX2F3/rotfzS34+zf9cxWtpyeF4UhJvwvrm+x8q+Vdx203VMVWYpF+vMTWiWrlPc/cAmxs4sMDVWZKC3l2w618RiYxIuTkxU"
            + "JYwtQ1RNlcboaPwrKnsGYT1Ax/x4AoJ6jdbtl7Hqwx9FGIlbLpHtzNOHgZlp1rdkOX9mlAIBXs1lxYalFAp5bCPwiuUQkBjN6hkp"
            + "0UIlg6E0cfA1U8I00YS8Pg65OadNIOuEqNfApyVfwPMMM3MVUimbemmawPWYmZ1m5569BF6JqckxRsdHqeuAQmuKalVjKTvhIRJC"
            + "gQldQG/BYlW3YkOfxW3rA379997J1uJLpC68wJt/+X20ZjQjh09w7MQMTx2osfeCCEcztEYITdaBnHT52M+t4rG9JT7/6AJXrK/z"
            + "N7+xmT/5Nnztq6/Q0Z7DrboJBZ5AU/c8ciLP0VPH+NZTj1FhjrNjY5zcO4/UionzPt1dvZTrHgO9fWTSGYxZzINgLsJyhxNEJrIA"
            + "mjD1i1InTBBx90btX8L6t0KQyebA04hMisJgL+cPnCVj2bRZFtW5CuOnx7j85i28+O0XyFQ0Ax3d6KiEbJqmVkTExUPTiPj/Ax7X"
            + "i54W1jC074dmHA9fa2puna6cTWmyRD6foVafZ2TyAv19XbS1tXJ+XhNYku7WFrZsXJWMuCtUgxdBKCwlGWhXXL/B5sGP/izb1mVJ"
            + "jf+Qy979AToH+iifOcnpk9O8cKDMSyc8giDM9RGQT1ukjMfvvWeIyQWXP/zEaVYMGv7hl/r42vEePv63L9Hdmcet1wlMkFjeQAt6"
            + "82385cMf5t7brqBeK+IbHzc7x4WRKbr781Sp0qJyDPUs4fDhk0zOTlHz3BAMKpoWXjTRa4gGT6IUxLm3Tk5V0BT5ow22k2Jux8sc"
            + "+vj/RPkuIpXGac1TnZqmrbWFAhKZypLKpDl3+BxpBGO1IiPleVJRl6zJckcHWy7mAmlwJv7UNNfNla24buy5Pj3dGbq6LfK5NB2F"
            + "NNWaTzqfpbOzNRyTVopSqU4630770HLkZAFZKTA+NYMfaGQ8UyglUkksCbYy2Majo1WSSfuYfIq2qx+kpb8biuNMnh5m79EFXj7u"
            + "UQ9kSO1mBCnHIk3AB+7uo39phi/u8/n7R9bzrd9KM5Jdze/82bN0FCz8aBiVuG8ffUapFNoK8EWAJW1qbo2pmVmOH54gZRnmxz1y"
            + "OYctQ8uo1wxbl27k+g2Xhd3KmDtJNMVdpjERK4TAMtpg/MVlWDBYmjgJxBiBtCwspfB8yDoWZmqW4ugkubYObEsxMePhIJm/MBNO"
            + "9DoWViaPWxtDWBYWhkB4EBCyZWod0bC9/qz+a63CRWxMr8fFh8CyJMMjs0hpYVlpTM3ihq2raMkp9v3bKVoLXUgJxVKNJRsHuPWq"
            + "5fTkKux4KsuJsTFSKUVgApCNKpq0BI7yGBzqZf29H8af/TaunyG98rfwFw6ysPcznDo+xQsHyxTrIKVCyTBwzBmPmy7J85Y3DfG/"
            + "vz7LZ//kUtqPPc7LweX89n/bQwYPVDoMkwxNTZ0wUh8vTvJHD38S31j4nmH7lgFMyWFkYozStE9npovDI6M4jkNvdwv3bruLTWv7"
            + "+ODf/QGu70ck2xE1nQwwWoX5f8zLiAk7gCIqDQZEbNUmRObIGBACBL6hs6+D1nwGXE1rPsXa9Uuo1evU6h6r2wvYaNxAk17SQ2Hz"
            + "KkyuBSuVRggbpawQQyAuondvWCnEG65zIxYQzaxwi8KDAB2RVlnSijZYwBf++Rl6W9vYsnUZjijQ096NEik6l/Qwd7JEdaFGSyZL"
            + "Sz5PYNyowNTEFCZASh87laF70NB6yaWo7Arc01/CaumFlZfx5OESF6ZDTIItBfmUoCNlWNcPv/2bV/GXnz7K3betoX1hL8fT1/AX"
            + "nz6NN79AOuOEnddolk8TAmACHTGGCkHJrxHgIhWcODfG9PwCtm9TchZ4/1+sIisdKmXNlcs387lnv8p//9wnqVU9LKniYc2w3B4H"
            + "Wk2s7GFrWMe5ddiGlRHfXQgND02riBg0vFody7awAk1tvsrpkxOUjUGLgBPTC9DeSnqgj013Xcub33UrhS2rIZ9H2JFZjecG0Yvy"
            + "VHOxC/gxLIzm4vQ/6VqbpJnl+z5SSHrbujg09iov7TjExq2bufaGLfQs6+WBj97HUH8/z33+IP/8hWc4WT6ANnW0MGEOLqMAQCg0"
            + "4KocM04PX3jkY1RmurCXvBXPeOz83O8QLBznQw+uoLs3i+tqco6mLW1Y1urzyB/fxpe+P8Lw2Ro3Xt0FW9/K/mN1Zk+fIF/I4AdN"
            + "I3cx42lCliSiuFzjBwapBKVKGY1LOT9Laz7H5x/eyct7j2BbKc6PzjI+O8Z4ZZSejnZ0EIlPxBtaN0iqdRDWY2TS5zYhs5TUUVHG"
            + "NHrGYccwHACZny4zdW4Sz62Tbs9TL1cRQpNqc6j7Ljhp2tcNce2Nm7njqnWsuXY9dm8XMpWJmK7CEyzNRav8UweCi5VAGiPJ0V91"
            + "g5zK9V0OnDmMpyu89OpuXtmxH+loNq0fQs6UGHtxF4cnX2Qsc5yp6iRuUEcqmRBSIAVYklK1xtIb76Gr4OLPlvnW3/8LF44/TW5l"
            + "B+l8wB/8yjd44fv7+JUbJGt6BWl8hnJV/ugPbmD3GZdPffYwK/slyl7O/JkKh194FivTEgJBRFy9i/ouCcOZn9Doy2jax9N1lNSI"
            + "wGdqqsL0tEfLgE3HCo2yDW2FAjk7g9TgVusoIRfFdkY0U3aG7XRlZ5Y9nGptbfAAadMkjdIAPcbz/cKyaNm2EduXdNfqlJ0M99y0"
            + "iVcPjTO85xi10VHM8ATz9YBDY1M8/5nvoc+NYKoumIjkOIhbjD/dwjcGlGMzoS/ihBWN30VZhpQCLwi46qq1TE6UmJycYOlAgQP7"
            + "j/Lq8/s5feQUczPTiEydQPnMLhSRqZAeToajkCjHxq2VWX/bjVwz4JI6+C3e+RePIGcO8nd/+o90dPgMFS8wNuLymZd9WkydX3tL"
            + "ASE93vzmrbidffza7/6IjrY8gTac372bl5/exe5zkqkylOqCehx2EVdHY4qdqNMY4fmUsOltXYoSFq1WB0am6M71sWpZnnPVM7y8"
            + "4wybl63g3NQ5SvUiQeATyHB2gYhEMp4fjBFCXr2GTHh/Y8IniAJCHZoM0xQ5Go3d0kJlao6Kpzl1YYZyXRN4sKqjgJ3JYSuFX/I4"
            + "d+AE+144jF2vRdIoERJVNy/mT6du09i5pqHacTHpj7mIA1iHde+JsVlqbp3uzlaKE/NMjg7jujPcfO0yhpa3MDk9xfzcHJYdqV9Y"
            + "AuMIlGPh+TWWXbmNO7e3Y7/yeW7/1d9GjB1h9thpvKDAL/zis3zu8TLruuH92y0mSxYLwuG3/vHP6Fy2gT9/5HHSjo3ra0bmBd/d"
            + "U+G7+wPOzgnmqwLXN1G/vkG8JSIq6EShKCLHMgaW96xGyRTzVY+W9gwDK3L86KnTfPPrB8i2KDzHpeyVI6Is3cx/HaNsFtPiS4HU"
            + "xhDoprKvjtfagA6akLlhbOR5HivXDNC+pItSuYLUHtPFGu3pDC1t7WDb1IMAXfFYOD1CUHMj0okghFeJuPtkfvrTfxHL4+Iqt6DJ"
            + "/ofzcjG1vBCcPD2C69YoVRYYmxjFjgZa8oU8WrvU6xWq9VpINSd9pA12JoVRAd3rBnn7A1toe+XT3PiBj7C01+bVL3+dx3ZW2DMi"
            + "KJssH/9unafO29xxRQv/9TeGaFk6xOTuU+z40SHsuo/j2JTdgLmaYbZmMVMRzJYNVc/gGYE2MqpuxuX4oKkCqhJiLMuSPHfoR/R3"
            + "FvjAQ7dSnBJIR9O/QZDKGmZLc0xV56gFdTwdMoH42kObsEnezOcUj8gJwGooYUTfo3zaRNIrSVCuwxMiZhY4/eIBWq68hI6NyyhN"
            + "TePPzNHWVeDOe7ayz6my40evICplvGod6UegTqPD+CJu8RrxU/l+Iy6i+BQNaZWL9Qaaabx1RNdqO+Gwhet6yfO0MfzrFx8j5VjY"
            + "KQujTHgnHAuRspAioG1pNx/62TtYvvefWHX3fay/+lKOfO7PefW4yzPHA0YWQtKlTDrFN1+ts2y5wy/+5kOkqlv43x/4JU4Ma0Qq"
            + "A5UAL9C4OgrGounqIEoz4qUOK6UywkJokFboDgwgDQJFxk6hPc3M/AzdfXlMXfLCi0dxtUY4kkCAchykUSxU56Lhfi6S2wmp+yPF"
            + "h5AAJJ4iRTe5gliNKxqMENGmCAx0acmajlZqs/O0p232nxhlxdJWTpbqjI/MoSyL8fPjLG/NkFYKr+aSX7+G/IqVkYyMeM26m5/C"
            + "HYiEvVO8YXUwZv5JWtjGEBCycHuBxtfhPJ2dsTB2SKIQKIFxbKxsCielyLU7/PKvvIPbvMfZdvlWNt3zTkYf/xS7907x+AGfM7MS"
            + "DwufkNizt92mXoJ//58H+as//BRPHdYcL2YYLml8HfL1mSB6/0DjafB9QxBE0LYoTtPJgL9MaO+kDMkmtQlozbVzamqU/3j0KZw0"
            + "eNrlwtg8y1Z2cu/9l1Gu1BHCpx6U8fGTIZA4OyImk6YRFFoNrlGR1KBl7G4jsuSQLiaMAXy3GhJWTs+iPBddq3N+oc46W7GkpZWX"
            + "tUNHZ4G2NoczZ8bIOw6BHyBbWxGiFPYalGioKLw+ad+PtQZJr1u8nr8wyWRsA2iko/q4SLqMIdmyCClaHYXKp0hnbTJpw4c/8jbe"
            + "3LaTfDZD4erfpnbonzm26wiPH/A5MGzQxiYQkFUSt1rmfe9cTSXI8Wd//Rjd7VlqJs1CzcMLBIEWGGNhIgCGETKh4DEYTGCSyF+I"
            + "hnmWCT2vTWuqlbnKNH0dqxgvjjPQ3sO6Vb3kO2yq2mf4zDiPV/ewcnA1C9UyBjeMJCIQRcwXJGj0BkSU/suEUjyC3wotaOi1aISI"
            + "5tAjEahcLsfR02d54YmXSeWy9Ng2M6cnOXRqguvXd9PS1Yp0UlTLdfy6z6qNK+hevYyJZ19i4cB+pC1fr9HXpMlnfooq8MX9A/Oa"
            + "DqKICx4RpVGDmLJBa4clkY6NzCqsnMKkPd75wQf4wOUenekFclf/Dv7wo4y+8jxPHTQ8d9zDF2F717YUbq3Gzz04iEll+YN/PI6b"
            + "ames5jBVNlTrkporcH2BpxsxiwlEo+BlYrBG4+Po6D8ZbdZAG2Yq8zh2it2nX2S+MkMm1UpQMxw8PEal7vPum26hxcmhdIolHUuo"
            + "eX5EGhUN85qQS7iBmIoofwXRXEAQYwJ00hcwCfu0juHDBF6d/q4hOnIttC9tZ2jzKvzxIktVwHCxRlb4KBOQzedw6wEpy2bXjgOU"
            + "54ukWlvCgCcicTPNBI+8jjv/cTUAcVEVKKGib2ALNWBklH2YiDZFyAjaHQI9jCUhbWEVsuAYbn7zLbz32jyp2VdxNv4KLOxh5pVv"
            + "8Ny+Gt/Z7VLVNr4O2bxNvcq7butk46Z+fuNvTuCkbYo1l/mKR82DegCuJiSP1GFfQEeATR1JwphEKK9Bbd3itJK3C6E4lpY4SpJN"
            + "O1TrHm+/9n5W967m4IkLdLYIJuZnmClP8tXnnqXq+fhBmWq9hIpob2wVydE0kWLHE1Wxyw2JoU2Y9sXUsA3294h6VJtoVEpx5uwB"
            + "SgszzB49T/30BLUWhwMHz7Br1zDZtjy9q5bSUchgpxyEY+MAgedSGOqhra0FqULIlTECYcnIHTR4bQU/ruQv3lCQJx4kwixWCjU6"
            + "bDoJKQlMqLJhpEDY4ftbGQdhwyXXX84vPHAJhTNfhcH7MbUzVHZ/nn2HqvzH0yUmyoogamE7gcvdl+a59841/NL/OoI24WCnHxi8"
            + "wFD3NZ424fxD1NwJgmjGkQZuUTdB3YQI6wAdqTZanZaIwcwik0rRmsthSYtT4yPYEn77l29j68YBTp29QL1exTiSdWtXMFMeY7Y8"
            + "iVIhG5ivvWig1yClbpwTY4iVtUJO4YgYKvyK81CTSK81IvEwTHFyKSwTsHDmLJdvW0VlZpYXntjL3FSZKy5bTWd3N6l0jkx3LzKd"
            + "QVc95o6cw85nSLcUCLSOxBVC9uuQAfuiNRevYxbMGyz+6whMNTHYNSpsIkTMxtz8Ku0gHUHn8j7e8zM303/sX0kvux0rlWHm+b/l"
            + "0K4J/v2pCienJJowKneE5urVGX7u/Zfyq399nMkZn0xa4ukQ9RPW8Q1+EA5sBkFwEZX+RW7PNBRLUlaKC5VRRiojdKd6aM90UqrV"
            + "GZucRUjJgXOHGJmZJPAc2nsLYFep1HxcT6NsyZK2LMu7unFdv0mnYTEELNZOiFHCMoxCRaKJm8C2mlQYYjFHKST1qk/fUC/X3LqN"
            + "k4dPcPb4aXKpFEFxgbHjIyxvsRkvWwws7cGdn8Ot1iKuXYvZ8TnWXbKatp52giBo1O4j9i4ZX6U2ryM+8Tq4AWNe1y40qwEKaaKi"
            + "iB+eBCWTSR5lK0TW4S0feZANJ/+ddH4Qq2crs8//A0d3jvLpxxd4+YSHb2wCAyklWNcDv/vL2/mTfz3DoWNF2ltsgiCSuzMRNWui"
            + "fHRxp0tfBG6NBaQaxI6OckhZKfoKS1haWErGytDf3s9lQ1vIWRksJ8f+/ed5dcdOTp0e5drLViKR+J7myZ17GJ6ZxbEsAkKa/YtI"
            + "HcNaiRW7hhD4GvH9yEWMnyFlnI78ReODpDMOpw6d5YlHXyKdyjA3XSSdzbFQrNIiBLdsXMKGDd0EWlBozbNl+zpSmWyYygSa4/vP"
            + "kMrlCIRoknSQDaGYRT3+NzD9ppmA+Mfp9IUfTkZ4ciNl5G0UlmPjuVUu+/DbuWLhWdrLcxS23M/0s5/gyMtH+eqOgKcOB1QDm3oQ"
            + "Ln5/qs5/+5XNfOq7o3z36RG62lJ4XiNwbghMaZpKnq8b2IaBYKROEgFmNDpk9q7k2dC/iu1DW2gP+sCA74cDs0rY/MyDm7kwNcfY"
            + "zCzG1Bno68WRBs/1MIGKNAgbWmcmIfGOBDWaJoWU4ww+bBdyCXlAUhUwZlHjwBiTcOcLAZZUKMuiVg1YvmYtvZ1Z0rbN8qFOAlvy"
            + "yqsnSaUU11y9gROHzlOv1yHwqVddfC2w8zmCah3LUkmOavTrBHoXizNp84ZklYsHCCIKWGmFXP+WQiiFsCR2NoNfXWDF+9/CWzbC"
            + "8h3fYM3bfpfSga9x4EfP8L19mm/uqlPxFbUAUrag167y+x/ZwAunAz7+6RP0dGTxgnjAQjVarbHEYCwTn6Ss4nUtmooIrG1pk7c6"
            + "WFZYxQ3rtvOzv3obV1y9irkxl2oNRubnKGTybFk7yJoun+++eISxmSnOj0yzbd1GxiZG2dy+nu1D29g9fCjhdEig96KBAYizKM+t"
            + "I5ulXZpPeoPluwmebYKEgIAonq9XqxSnp+lasoT//OaL/NO/v8ola/tZtnUdqDRf/8bLuK6HlIrs2uXYuZBHUOoAy7apVN2E239R"
            + "ecg0kVEnbCWGn6TVKQi7eaH2jkpUvEIFCIVKZ/CKRdpvvZqbb1hO+9f+ibUP/ApmYgdHfvQEzx+x+PqOGqWaRd1X2JakU1b4jfev"
            + "ZII8f/J3R+lqz+D5QdK8MQQRG4dpSJ40cfW8tm/RJEkbCV5pE0rIp1WWtkKBtvYC6TaLrvZ20k4rTiqHEBlu2NyDCObYc+w863s7"
            + "uXLNapYNLeHAyeOcmD7F4fEjIZdRYsojnQUjw1Z8lInFFVVLNIMGY4lzE0vDmoYKd2Si43JiEBiqGCwToPBYtrKPcq3Krh3Huf2G"
            + "ddxy2xZq83Nsv2UDP/qPJ/GGJzG1AFN30b6LxML3Ne/5yAM88/1XGD4zjGWJi7q9jW7kjwULRbB10yQ7G9OYiViHV6mQnz/waLt+"
            + "K/d+5B56/vVjbHvw3XS1uez9ty/x6gnJ13bVma2nCBDYjqSVMj//jhXkBvr50G+8SEdLugnfGL+RH5r/hIrNRF098QZohkiSJ5HR"
            + "VQTaY96b5NDMAmMvTVH4ZB5jUnz7uZcppeYo9BQwZU1LZp7nDo/hB5oDp09x/WVXMDe7QK1e4XD9MIEfQpB1UvSP+dPjEbGIKT3K"
            + "kpRlDTzs5PKJ2W9sCN2MwWmUWIWAmkdmyyqu+Mqfs7DzGBMHT3N0bIHr772Rgp3iwJkJ3n3/Js5MLLD7yf3MT1To7OnBm5wj1ZsP"
            + "c+Cqj1SSkusxMz5N4LqReucbawy+kdkXQlB1vUhxI5S1U1IhlBWqcSiFtBwsW+L6Lrf/+oNsePmLXL52E1fcdw1HPv9X7D1W5/Mv"
            + "uZyckghslJK0iCofuHcJl9+0nnf/5gsIbaEUBNo0aQjrRGMo0VIWTcgl0SBuaih80WQZTCQZHyqCCymQjsHWWYZn5xkPxtFSUy7V"
            + "uWpNL1dva+MLj52gq6uNP/y1h/BLhpf3nGK+Oo2O+IID06zOZhJyTC4S7PTqLsqyBx+2c7lFhQLZNEUaTgiJaJS4SYlVSKy0w/zO"
            + "I5hSlVq5xpxXp3Oomxd2nCPb1cnll69i/7ka5QszbLlkC4oOqqKCV6+i6xolFZMXxvD9OippRonFWkARMDMORi8+VUIIfD/guitX"
            + "UnN9StWwXiGUAjtUG8GSWKkUXqVG303bWFKbYLtVZ/nWzUw+85+cOTrK51/y2XlaE8qBQY4aD97Yzv3v3M67fuN55ucD0imBr+P0"
            + "rUnCXjQNqZkGgCG81CCZgIqXINQ4iKxrDMmRFlpqujPtdKVamazWuTA7y+23b8BxBGMT83zobZs4O7HAUzsv0FNo4fLNV3P6wgTP"
            + "7N+FHxQjPcGmXmk0FGowkSAGDdEuIfDqdaRIiFYigxargdKkyRsXhGK/rATB+DTHH/4U9bPDaDQOmuNP72bm1Gl+5t7LePnAJBXf"
            + "cOWdm9h6x9WYVDteJkv5wgLBfA1lWWEvPNAIYSVc/s0iUSJhJdGk0w7t7YVwrDoJRqNxMCWYninhun5IYiUV2lJopTCWQjgORkqs"
            + "3k6ue98dLK9N0NHXQ0d3wOeeOM8//LDKyyeDEA0kIEON2y/N8O6fvZYP/+GrDI97ZLNWhOCJfXy4uCIhz4xTV91oWxs/OUjh6Hv4"
            + "5bo1/MCPXEDY8jWRfnDZ95j0KkzWp/CsEo+/sIs9h89y1/VDXLW9leNna6TtDJ0Dgwys7GTnkfOkM1aSRZgYzBiRY0uxOBNZrHYv"
            + "kDqCfAndBKeKaYXeAKMdlpMVTks+rLB5LoHrkrIkU8NzZKTP1tWdfP/EHL90/SAr772EEenjpBdwUg5WKo0OPFKFVja99R0oK42S"
            + "oVAiMu5ByAQ6LoTE8wLKpRpKRYJ9UeUs5GWSHDkxRrnuYaespK0rbBvjWIiMQ9Wts/0X7yez42keuH4tW9dn+OEXvsO9t69lougy"
            + "VQ0l6tIq4MaNGX7jD97Eb//v/ew7OEd7IYxXtBEhg0msJhqD5szFjazY39LI+6PJZmMMXYU+CunWEH0cFaeEkSgsin4dF4OUIcVc"
            + "xVX09vTwtjv7OXjoAk+8fB7LyXPLdVfz+FOHGJ4YplorR2yhDXXXRA5vUVzX1AdpovxtiOc1BHITb6HF6+Sv0V+CwMNojRISr1ol"
            + "qJY5ffgsX/niE9gTsyxd1co5A3evKZAv1Jkdm6H1kvWkWtqxlIVA4FfqCGEhsUPaFSFD3jshQt09K9LpIwRHykgwOuVIOlpTiZJd"
            + "d3cn6XQm1BS0FdJJITMprHyWerXO+rfdzKpsncvVAtsv6+bRL/yQT351mJ/7o5d415U5blpWx61V2bbE47f+y5v47588xo+eGqaz"
            + "M0XNCwVYGgLaAeC/tkHFxfWURtoVpoohceOavm0Mdq5B6yA8aIliefhZ0yqFVDa27bB13TJW96ZIIfjeCz5bL9/A2x+8kbOn5/jC"
            + "t56i5pdx61VklEYn1PGLVbWiWkPYZQz5lcINqyx74GE7l10UX+tFMqwXBV5NCtgmZGEgKHssfefNLLnjMuae24swhqMHx1jR1s5U"
            + "Rys9GAZSDnuPzZPOOriT8/iBi193mT12JpKw1omfFCLUCrIthbLTBL4X9Q9IcO6OI2hrcZgv+2BbDCztp+b7eFJAykGkUqhsBoMg"
            + "v2aIm95xAyt3Ps0vfPhqvvOZr/DVp6fYPyYYLyp2nvO5pEdzzybJf/3T9/JXXznPZz6zk+6eAjXXj5TGo4IPkphm6TXxCM15d4Sk"
            + "bJK3l5HK5YXZ00yXJ0lZTmimpRMOo0hJ1slQNx5CZsimW+jOZ7hiQyetnd18/fEZbrluEz2FPj7/zceZrw3T1W6RSsHM/AJCRc07"
            + "89q6Q5IYJVjMKAi0raUPW9lMUxAYwat1Q5H7tVV5kcCYY7kSk07jLZSpnhvFDwLae/JUpzw6FmDUNdxzzRBWocD4odNMX5imLZtF"
            + "SollpZHSxjP1RTVcKRSZfIHbH7iZig/z07ORLmBI3uD5hrkFD9u2wFLMV2uYtINxnFBqNZ1CZdLobJqbf/0hhnY/y6+8YyPHX36J"
            + "z3xpP88dN9R9QSZtIY0k15nj7bct5eXzFn/5j3sptKTwPL/J6pmEZj4euTLNcvaJn22WmxeJ7qCMmMUEYEeEE6VqDdtOYSk7lKCz"
            + "U1yzYjOj5RKOkyNrZ3Fcydvu3MBXfjjClVdtYUlbJ//6hacJzARZJSjVZ/F9j3KlmohX/zi13HAPhpGsX3dRtj34sMpmF5MIGZHk"
            + "kEmJxizuwopYfdsYhCWpnp2gfPICViaNAKrVGvMLJco1h9pkjW0b2rjxkm5+8OwF5kseywf7qcyXqVR98pkujPRxg3qi5WMQtPf2"
            + "8ZFffoDhmTJnj50P4dEJ5btB2ZJACKRtIa0UJp2GfBaZy+AU8lQkbP+FB1k1dYYPb81i1Sb45D89zQ8PG4plg+NIRODzpssy/Omf"
            + "vJlHvjzL//2X/bQUQqsT3w4ZxBQ0MTFkLJsnE+6kWEUtzq8TR7pYaRNLWgRAe6GdX77/fRy/cJ6K7yItScbJMV4pIkmxqXcd0rX4"
            + "uQ9dQ5kW2vv7Wb4yxyf+4VGq/hQL5Umq9SJTc3OUy1WUap6Sbjq2cXUyJoyWYQSjhMKt+yjLGnzYyqQaZJAXYesWtdWS38pFFa2w"
            + "pmyhbAc0IRd/qYadsmnr7qA8XuTEqXFWL+tgaKCX2WmfhbkaM9OzpJ0cv/sbb2VJTxe7dh/DUWGgpYSgNF/i+ZeOcHLPYYxbw+gA"
            + "JR1Sdhbf1EFZSNtBKovAthDpFHZbntTyfkr5HJffdz1bl6S5R02zZZnDP//VN/nOXpex2QDHUUjtce/2PB/5yHX80v88yNMvjdPd"
            + "mcH13IiFNDrBWi+isWmwb5jFJZ6mBYjmrxJfLBChJK6yCYQkpRzWDazg2NgF6p6PUBZr2pehcchn82zsX8v61T3ccNc60h1duPMB"
            + "T3zrLONT5ylWp3DdKp5fQ8mwe6sj1q/klIsmhrOYN1yaUBFVhIUzrx6gLLX0YZVJYxCLzb1o3kCNKDI+naZpgFHEuoHRaI9B0H37"
            + "DXjTc1RG57EsyejUNC/tHuGh2zfQ3dHOkX3z1L0q2ggGl/Rw4PAJhoeHQekkshZoqvOlkClcNLCLgQjVyCwlyeccXCPpHWhDteQJ"
            + "cnnM1rXc+LYbedu1G9hcPss9Gwr8+z98lS88O8vJ8SAUXPLq3H1Jjg/93A38+l8fZceeSTpbbNy6F6mkRuUvHRIux6IMiTK5aRyE"
            + "ZIAm0XROeMWSdDpsRIWgFKUUvu/x/KEDaBTpdJ6ObDcVLUBlaM93cdU1a/iV37maXCHDd756km9861VSNU1eaNKWjwo0Na+Kp92Q"
            + "rt40pHcb7GBNkBkRXzsRsaXBrXmhC5AR2bJogguLiwJALRrkS40+c9wubgz0xcCG9GAv/vgU1OqkWtrwtYtJ2+w8PMdd162nt6uF"
            + "YkWQbYdnnjjIxMgEvi6HracI0y6bhJArNS+Un1OhZq8Ums0r0tx+RSdjUwHFwMaz05glvay98wq+dMMWzo+d4BKnwtEfPs4nv3mC"
            + "/WcNjiVR2ufWzRl+/pdv5tf/6jC7D8zQ0eLguV6jKWYMKh6Za9ZJNs2TzU3Ilag7mYy7x8Ff3IVUYYQfBIah/g6W9LRTqUp6ezup"
            + "1ATre7bQ1z5AX/8gHb0DvOs96+nuz/PZfzjG0b0XID3DswdeorvD4uN//UHaMil2vXqUuvAItJ9Y77jg8xqRdNngZBHCIIUMp4ds"
            + "e+BhK51OLliTVDYTSpEYJSR03MZMJs2jyFKESt+RBVICSoeOY3yN6/lIBLZtkeruZKIacPrwGO+4fxMLsz7Fap3+pR1MnJ0jv3IQ"
            + "t1TEeB5WNhM2c0yA5wVcu34zGFiol1G2oqsg+Pl3ruWd77qcV3aPMF53UPk8pr2FzLoBVrQIHlhyhm995bv8yxcOcvBcuKmV0Fyz"
            + "UvKbv3kzv/P3x9mxa4rONhuv7jWJToKKgBomCfyiBRWmMZkURXUiImiMx7FjSRahJNqEHT9LWOFjAoHvK+p1QdpJcc2my+nu7GR8"
            + "dpYVqzr48C/cws23LWNZT5a/+V/72LXrFFLV2H30MLYF0vcY6Gth187DnDg/So06gY44lOUigrUG3D+J28IAWgqBUoJ6zQ1jADud"
            + "WYSwiXQ0G2lNQhIZUY3TGGUSceQZxUcmKhmqTBrXNbzpgbtZtWEVu17YRX16lqBYpVouUp1zuefuDVSmA44dGCfwAooL83i1Ghgf"
            + "lc5F1+Phm4ANg0PMVSqU3BLKklSMxciox8mTc7x4qopq76CCwukp8Pdvv4bHnz/K048/w2/e5bN3xwgvHwvI2oIrBiW/+7u38Wf/"
            + "cY4fPTNMd0c67KOLICKsJJLBi4O7YFFPpBl9LERzqmxFmyS8J1JaGKPYtKyHej2cmG7N5Fk/tIaJ+QUK6TwmSFMay3DN9jVce/VK"
            + "brxlM1PjFZb2ZvjOV86z59hx5ooz2JbPhYlRtHGZLs1yYO8JDp4+RQUX34QSNmAuStdDqyRlPEsRMZ7JkOPQlpJ6zVscBIq41CtC"
            + "/em4PqSNQDfPbjeddBmK8yICGlSlMkKgaklXXx+ub7gwNkJLfyvVsVlUSlHSMDVc5B3vvIrybI2ACgP5HLYpsFCrYNwKgeeFZeaU"
            + "w9GRC1S8Gn4QBpypdJqSJzlyoUTP8kFynS3MenX++lfv5J7Va7it8yB//b++wte+N8Ej9ygGOxXK+Pzar72ZL+8o8cWvHqK7PYvr"
            + "ek3sKOHnt5IWbRAhdponVEyj8SMaLWgjZUSkJdA6hLuFyuIKzzfUTUA2k6a3rYWBpUtIyTTXbt7I7bdu5YorB1k21MMLr4xjixrV"
            + "GcNjTx2kR7YxNT3L7pMHkJZH3S0TaJf5epE6Pm7gRjTxplGbSICxUboqG6m8FCHdjRIytAB1H4tIcTqmEAs1ARo4OxPdFIUJtQFN"
            + "I+I1ESN1jG4JK02RJq8yCGV47kdPI7SgMNhFeqCTmRMj1Mo2MzNTPDO2ANkcH/jA1ejPBoyfLiLsIucnp/GVptCXwavXcStVChoC"
            + "6XPnNRvYeWycamDAscm1tXNmcoGOvM0n/9t93LttM0HtIAv7vkWXSvGtPQF/YOr8zS928cE/fgsHDmfY+9TTLF+SY3rBTYSyY8i0"
            + "NCQ3VCxCqJpF/r7ByxurjoctXm0kPS0WNR/KNcN0qUYul2HtQA8Sj4mpMS7duI0N25ZwzRWrqOkMe14exq8E3P3QWiwh+KM/eoZ5"
            + "d4ITFZeaqeA4hmq9gtYBfuChjRt1JHWklxxR+ixOSjAy9vk06H5QsXBY6BKVWvqwlUkn4gLmooKmjgkTRQxgFo3xrsYMcWI5RCTM"
            + "rKJbZ1kKK2URlCvMHjuPTKfw3YBatY4WFrPaUF/Rx1tvXc3I+QXmijUGejMsLLj4QR2tXQKjMcu6MaUySioq9dAqVANYt2Ulk9rj"
            + "b37/Dt68bSuuuwD7/pn/8omzfH93wJVDaTavWo7TtYTBzVcztm8PR46MMbZgqLpBSFmvQ3USZRrTh4tFcuNTFZZzo08WQc0j6Vmg"
            + "I1tgaWsP85UqKTtNS2uO7rY0ViaLV6uxpjfLW2/fypWXr0LYGX74zCm+8PU9nDgzQ0Fa3HTLGp76wTlGJs5TLcHAQA/nJs5Q90to"
            + "7aEDn0B7ESVugyGdJEaRjTQ+IboKgz4VbVapYupbKFfcEBACIpKGM4tk4TEClfh9QdCE4msQSOumilgIhAhMqNgdgjSCcOTcthDa"
            + "J3fzlZhzE3gnL8Bgnnt/8Xq6lub5yjPHeN+7L+M73zzM6EgGux1+9MQeslkHnZLIlUupj89waHSelnyWzoyDW/HZ//Jxrrh1A3du"
            + "6sILFM6FL/Hxzxzmsb0BKzskN27o4J2//VH+8q+/zA+e/AcWXMmJOZuyV4toccNoX0aBrY7o8l+3lpZg7RpIqXB822AphVSSU5Oj"
            + "ZJw0NoKlXTlWDvZy9RWDeJUZtmxdz/PPD/OVHx5lct4lk3K49faVPPfEad767kv40VMn+OqjL3DHnct59uVRUukUblAm8GvoIIz2"
            + "IXSLcSAak3k1JrgJh3lkmO4RC3uGvXVkNB4WZwtKWYMP26lUFOSFGroJmCTGajeP8wcxiT+LmC0aqhRyERFRyLQRWQgp8UYn8WcX"
            + "wqzJdalIm9pIiZe/8AInT81x770bkApKcwaVdik5GTrXD+G+sJvOzjw1aZFNp+jI2yzN9bGxZyU33raEK7ZuR018h8e++iO+8LRH"
            + "FsHVg2ne+rNv5fc++RLPv3SE8XKKE+Mek0WPSs0l8JNxiIbaRpOcwsXNHiFC3sDmjYAwKBkKOAU6YGlvG5Zt09KWxi0u8OD927nm"
            + "mo2MTZb55g/H2HVkgXMjM8zM1uhqzTA7Ps2Nl63AzrTyqS8+z8jMKEs72imVPZ7f/SpaVEL+RhNgjE+Av4jCXzSP2tPgGAoXmaQL"
            + "IYVACiscGhEaS0kqFQ9lWwMPW+nURVjAyORH7WFhZCTutBiuHQsoxPLrJqKXFaJxw3QShUb9/bqL0UFIxlj3GD07xelDp3jzlqWc"
            + "OD/M3jNV3v3Wraxe00f/QC+Ts+PMnhkmnU4zVvHp6WljRVeetpTN2JxPb3+OX/jwXbTkz/Di17/KX352krV9LfTLOh/64K186tUq"
            + "//7Fp2ltaaFY9Zkt1Vja1o32NcVyBSlDChgRB4JCv8FwgkykaeIbKmLqeCnIplMEBtKZLArDhqEsd123ApXK8Ldf3MMXvrabcxcm"
            + "sS2L2XmPNauX4BVd7rtzDVdv38Yf/8VjZAqgg4DZ2QXWdPZD2eJs8QTd6Xa6sl1MViaQIpzfCBdZN/EsLN6UUjY2bjgIpVAhNSxK"
            + "GWxbUip7KGX1PyxTqQjtEzJLyuY5y5ieNcGyNcGzEl7fmNZERoKSEVVpOPDTdGEkYA9joL2QwjFgS8OpkQmqdRdaFLueOcalm5bQ"
            + "t7Sdro4Wzh49x4qhdrr7u3Adh04blrVnMEZw2/ZLuP62PLOnn+Ofv+qzlPOsylf44Fs38WxtGY984nE6W7NMTy6EiJkgwPO8MAaJ"
            + "1FAUoVJJ9L/XjpsnCIkYUSuS1rWlLEwg8AJN2nbIOz43bO/nZ9++iceeOs5TO4cZPj9NgMPyZZ0sG1xCpQRZ23DF5ixbVqzi45/Z"
            + "idAByhVcmJ2i7gVI43J09iDaC/i5q9/CvZdczxNHXsXXlSjSX7xRGyypJOleGLcRrkYEo7CFRKqQ9rZY9EJMoEo5EZKEBP0nmjp+"
            + "CSFHU5WLRRXDxtypiAgPjGiwf8YpiYwGH2MY10BPFrfmk7IVU/NlXC+gMjbN1Ng4tbkyy5cU6OnrYGjpEvBdHNIsTC2wsifFloEc"
            + "QuS47c2XkLNe5j/+4qts75rh/rvXsOG66/juzBB/8i878Eo1pBI8+KbtnDx5gcAPqNSqVLyQFEKFdKlRDeBi89/A7EmpwlMvDUop"
            + "HCeDMIa6b1g5kOXK9S0cOTbNnZf38K67VvPJr+3juy+PMF9yw9ExLRjs62b18qWcOHCK265s5YG7tvLXn97LgbMjZKTA96pMVmbI"
            + "Z3yksSlXiyx401RrHkfGznBi5njUEdWRFxaJSIZoJt0USXE6uubQdSkZinJYEYimWI7qAMpxouddVEyQ4sfhr5uwcU3Q5+ZpF8K5"
            + "QxMRFZmYsdL4SCkZny7hBzaeF24Q7RtkVpFevZQ2Ae5wGeMFvOneTQz1Smoz07Q4ghX9DpevzHL1zVtYuTXPqWe/y/ZLl9F/1R08"
            + "Nr6e//rZ83z+ySPk2zK0uWWWtIYl5OHhaTzXY7BtGTcuv4XR+Qv4fiXRJVw0DtXkAkJASiPlU1Li+Zr+fBYhDHPFGrrucumaPLfd"
            + "sJYvfuMYu4/PUQmgrbWA8Q22kJRnXY7sPcmDt3bwrrdvYe+uIgdPT9HbLjg4PMZMbYaU8uhpd0ArZsuTeIHLWGmUC/MjEa07Tdzt"
            + "JqH4F9FCg07MvwKEjLQOorqNkgJLgWVBseRiJYvelAU0ihx6EVv3xb4xhJ7JkGVCBI2kyYTCj0iTMF2FmUYIMwtrBT4pZeObGn41"
            + "wFKKvtYUVkuGjq2ruPDUMQbbWzi46zS2rnDLmzbwjvdfzp6n95HPGlasKCBbU/j1CYauvIVv/8Dl8S9PcG5qnvOnztGTEcwcG+H9"
            + "t/bS2QZ/9He7aCk4CDQ1t0ylXsRGUomp65PWt0lqHaGftcJIP56FiJi4bUswUauQlYK+vMXyLsVDtw1w8OQIC3iUay59bTm8IEC7"
            + "HquWdbJ2oIXtWwtcdfUmPvXJffzK73+Qrzx7gp2HzpCybOq6jq81bYUuipWAhVoZJcENAoQMEr/cLBW/qAOZ/KzR2GtQIkRzAEqG"
            + "GyDkxInqALbdNEXZNMwgmhm63mgkQzaBHkVToURFnICNuYMIwhmeIqHwIoGGyze0U0hZjM3W8Mseky+dwEhDKqcZG68R1CRmfJTW"
            + "fJq1166nvSOF3d2L1dpPeXqKPc/M84NvHGNmdBIqFeqzC7R2ZJmbKTFTAj/Vyekz4+EAqjGUqwucnj2Jp93wZsYmtKmKEja1ZNSQ"
            + "SiIqpFRYMoRW5WybvJNiWXfA//jz+3jqxWGefuUMbW155qZdbt7eQb1Yo73QQkpobrqqjcuu2soTT87xzScOMnq6yv6TZyjXi2jt"
            + "hdxJ2qU11Yapw3xpFpc6zTV53bT4DXBPSGsbbwIpZMIuEkb/oTVQ0mBJgaUMjqWYW6hHDCGNPmLjuzE/aVY7+uOTRHtNdQLwMVhx"
            + "eyTh7QiZiBWehoG+PEYLxibKlGsBrmdQStDe3UrKgrEz86zpL9BbWMCSaWqzo2jRg7XkEgwKE1SgXKSg57h5Q5ad++YZXSiTanMY"
            + "HZ6hRRqmZxbwj4Z+L4axSaWwjSFIIn9o8M+LRIYmpopNQB4iHiwWZCxFb94w1BmwfWMre184zOPPTTI6JTl8apihJZ3s2TfLuqU5"
            + "2joLDPSnGRpo40/+7IeodDu+cJn2DlLTM/h+gFIBfhCQEgJHwbmZcVIWVDy9GHJ+EQahkYLH3UAWNeliyjkVaRsaQjpASwaRa4gi"
            + "chaZksaMYzK+HKOEzEVU7ZEciY4w6bGSh0hKR5E6VTSoEY+DX3NZPy1ZydhUmdHpCuWKR8oW+LpOuVbCsiCdERhcam6RYlChTon6"
            + "+EkEARKFUA651gL9bZq+Vs26dV2k0g5uYMjnU2ScUE10+OwYth1KvFlGRMQhUdrUnMkIEVbVmihbEnHIKJ7BgC0Faemxstvw9jsd"
            + "1qzt5h++cIzZYp2WrMXPf/Ra8q1OKCalNetXprjykm6+/O0jjBXLFL0qF8anWLuhhd6udAQT90g7Fh+9/wE8FCPlcRb8ClKoJr+v"
            + "mwZLiXSX4oPVGKEXcbwVEUyGiHMTCV2JULBKgRIGZauBh62Us9jWN/fAfxxZR3PxIb6hF7N3RbyOhZYuhLKo16vcdHkfkzNF9h+f"
            + "ZklHNzW3hgF8rVnT3se6gcs5MnqGSi1gZs6ja2mWickFFsbnWLmqFVtUMME4ojiCMTa+q9i7Z5aXjrn0b1vD9jsu5/HHduIbjR8E"
            + "IA2+9kMdwqRadhH1bBO/UFzwiVnOY+SuVApLCboKFtesVbznPVdy63vfT3H0GK++OkmxZuOkLLSW+IGgv9Pw/vdfilJp/vwTL3Hj"
            + "zVvZf3yMM6OzrFrZxVe+dYCFoo9tSwwBhVyGrNPCkQvHqLtuJOwUCTwlI+cNjERCmy8bMLm4USWkQskw75eRZVDKkFKClAVpRzG9"
            + "4GEhxGuN/KJF1Bf5/qAJY9oo+LxeupD0yS0ol+dx3YBrtw9w5dZ+PvWlfdhSEgQRj2DkZ5fmM2SlRbXkc8m1a9i2eYgdT7xEX6ti"
            + "y6blnDzlw8EdrNzYwuj+BexCFz3rBrjhwW2I58aY8gxzcyXaO3MU52qsWKaYLRtOnffIZhTlmp/0LnQ8eaTjs2Wiz2MS3CMiVN+W"
            + "MhR5TMuwYujXYXZsFttOcejgFNpz6OtqxxUWR4/McfetA7zvXZfyxBOn+Pt/fYX+oV6+/Oh+RicrCAXDY1O0tmYicQ5BykqzZcla"
            + "jp+/QM2thEorTWN6izU0RILSakZ+mKaEXArZNIwSUdETqaDJEHJvNBEkzEn92HnbRhygf0ww+PpkTkKGkvOWLelsT9HdavP17x2m"
            + "Wg/TzFKtQjwgroTi2MwMx8dOMtjXTqVc4/yZUeqlGst7s2hTZ++h86BrFCzJY8/PcPLMLHMXppFasPWqTfR1ZTm6ew+lsqEjt4Ty"
            + "fIWJqRLXXb2WX/75N/HYY3twHDuazjWUqwHagGPLBpNmFEARzRiG9O8SR0FaCiwBFdfnzde0cmTXPj71HyOobDetnZ3MzRR56L4l"
            + "vPWeZXzjq0d4+uVJXAHFUp2ZBQ9PB9T9OvW6iw58pFKUKx6/8MG3c+vdV/LsMy8yXpxJhB2NCKLbL2Ni58W1FxkdUBm6XhUtfiTx"
            + "FAWDYdoXAqgljhLYNozP1KMNYKd+wnqa19Jz/5TszlKCVBYtBYclHYqe1hwqlWVkfA5LWeF8PDKRPHVsGyUlPZ0Z6sUqxbkKgz05"
            + "PKMZLRap+nW6cwJbpjhRyjA2NcfodIWz5+cZG6nQ19/PW95zG32ZKkcOnafi1khlLcbHFzh06Dzlsk+lXse2Q+2DN13bTVerzZnx"
            + "Cik7lF+VSiGljSVlCJ6wJGlLobTPJeu68cs1HrxrgOUDPXz6P09TNT1MzXhYFHnPvX1cecUSPv3pHfzwlXHmq1CuuZTLbtRvCUkg"
            + "pJIMdPVSq9cZaF/FqoEVHDx7kh8++zJK+tGMX0TkgEDFbKJiMTAlDv6Soo8I+/3h/jWhn1dhYJlSkpQV1gEyjmByto6yrKUPK8f5"
            + "KRdUXGQRfvJzwthRh/59sIWTZ+cZn6pF0qmNhUeosPEsBCk7xdR0icAI2vIZSm7A2EIZaWcYGauTkpKZ2Rqv7B+hVKwwMlXm3KzH"
            + "sQuT7D8wjDfjs2VdBzdsV5TnJ7DdEkoraoFCSMP2LUPMzZWpVD3efnMPFpLdx8pIIUMBSamwhMIS4eJL7ZOxoafFxjEVlra5vP2e"
            + "5XzlB1PkB9ZRmp3nukvz/Pc/3EK1Xufjn3gVOw11rbgwXg6JICxF3fOpueHmq7g1Vrcv4farr2Wwf4AvfOvbDAZt5HIpRubHUfLi"
            + "Tmsjso+xeUI00msZpYIh6CNE/0gMUoVIYEuFLCdWtBnyGcnkbBCVgn+iBbiYZ+Zin//6myFuFDm2zYa1faweyrP30CSuH6JuZczl"
            + "16T/Y4whm20B7WPZkmK5xtbL13Hj7dt46cVjeFpS98LA7MxohW2bekgXUrx6eJj5ao2RqRl27DvJ0RML5C3DnVd3cfvdW2jTFSzp"
            + "cmZ4HqlSFItVMrbgmZ1THDlbZXlvim2rs0zPaFK2xJICO9SQ431vGqI37zA/W2br6jTvefdm+rtSfP+pEWrVCr/5a9dx6foML710"
            + "nv/42kkuTAZcmKozPV8LZx6loObWyedTrFrVz4XxaQY62xDCJ5PPsPvYPmr1IptWrubC9ChT5VmQOpnro2lARwjdQCKJRpdCxrV/"
            + "EUb3kjDhCmMXQyqK/i0FjgWZtGR0Ou4FOPZFZZAftx8uniE0b0jjJqJeucFg4dFiaSbnvIhFSyfMmLLptYQJqNXKyQcKmWUFxVKd"
            + "48eHgSDkutWSyVKNkZky5ydKuIFgy+BaNixdw8nxYcbmZzk7b2PJLLlcmps/8DNcdeVa5i4Mc2pslv6lXaQch6VLexFAWnkMdKcZ"
            + "nQ5IWWHnLOMoZOCRlWH5ui9X5l0/s575ouaxJ85ww/VD3HvfJubGXT732Z08s2OS4Zkqq/sHuXHj1bx68iC25eD5Bikt6m6A5Ujc"
            + "ms9NW7bQk2vhhX37mS0XqQcee84eY7I0lTCHiEgFddHQadKeCWMVRVjVC++XiYCvEiXCgo+lwI6gYJYKYwDblmRSipGpalQJvMgF"
            + "iB/LwiNexx28XrYQmSYpqNU92lrT3LS9F0MaVwsmp0vYVkSb2qxuLQg7bAgCE6CUYmpqnlOnRmkvtKC1xgt8tNbMVWvMVTyqbkBK"
            + "2Wxfcwmbl69j/+ljLFTnmS8WmfZzPPPiGfa9sIssU1x19RrWDrYwMTXHydNjdLd3krYEvutR02laUoq8JeksOIjA5bItHZi6z9YN"
            + "ndx7Zz9LN6xn/Og5rr9tI+suWck3PreTHzx2mDnXo9CqGJsJqGqfs9NjzBbLVNwAqRRG2GzbWCBtBNdeehmzxXme3HOAujZ4vocf"
            + "uE33QCeg8yTVixY3nu6JEy/V3IaRobxtKHgdpX7ShJtERfOWtsRxIJdWjEzVEbZ1hckUCq/Dvq2bsO8XizbpplTw4uxALqZtQdCa"
            + "cjAy4MqNBQ4crzNV8tBNZE+hGzBRvh3O98sogxDKCv2bgZZ0K/WgjhEeOVtRrLv4RpO1wAs8AmORUVkW6tM4TgqBIW3bCEvRms/R"
            + "02HRmXa5+tJVrFvbi+VP8eyuac6dm6C4UKOjs4XSnIvtGbZt6ObUmXOsXFVAVRa44f6bWb6+g9O79tO39TJUUObr//ICj784w7Sr"
            + "KFbDbL0ehPDvsfkZVq3oJ9dS4PSJk1y7aSnXXraEmaLD1350guHJMYxw8LXB8yoEcY1CSkQ0Ate8JiZS/pKyIbipoo0hCS2AikrU"
            + "IYmXDk+9NFjS4FiCjG2TcgS5DHS0Wby4p4glFtEHv7bGv3jBLy5F6otcQTw6LZN2pJKC+apLazZFWyHHikHFuV3T5LM2vh9x+Ilm"
            + "SRMvlAAUCmEM0g8iVJFgpjKLkQJHSqoypF4lEFR0PbxK7eEH8yE9fL2GZVnUjMbSkoWyYaEoGLHg3NQJck8d54FbV/GzD13OyIUz"
            + "FD2P86cmqc651BY8WtUoV66D7tZZNr/3LXQs66NWqdA5uIKXvruPnS+eYmzWUDc2xmg6O/OcG6sQoHEcQYsDq1ct4fZrV/HqkyWW"
            + "b97CP3/pBabLJbAEpbrGUjUCbQh8g7JkQtWxKNKK5GTCAQOTtNljyR1pRNL7RzSGP6QQEUNo+HsVBYC2JbCtMA4Q0iBSzlUmncs1"
            + "sYGa11n85p6Aarq8i7uFZpElCFO8MEDJZhyyluZtdyznS4+fZXreQ6KIWXObIaahPI1KatnSCCwnQ6B9giBsJVu2Igj8RO1ExNdq"
            + "guRaLWWFun9KoAPNphUO19+wgh2vlJmaLpEWmvUDBTatb2XjphbWblxKJuVgtMfC+CjK1GlbvoLsiiuoDh/h1CuH2fXsUXbuXaCo"
            + "s6h0nuPnptC25pbbl/Hk46dJ51K05B22ri7gVgJqQYoT42XODFfQymdmoUq55qEEBEE4o5hL2cws1CLaXL2owCMTpXQNVkzaGbOk"
            + "hFYgbvqISAjSkkF0+sPFtpUgZUkytiKXhVza0Nlm8aNX5rGMWazO/cb5/2uVO17rIhaTSMT0bk7KZu26fvbsOcvhU3Pcsr2Pz3/3"
            + "FNmsQhgrLNM2ZQE6mr4RkcqYEWD8WtRXCNAmnK4JAh8hdUiBljQvmqaXjQ79H+AGPsu7W7nnshzPfPc49ZLmiksH0YHPcy+c5fSp"
            + "DMf3nmPVYI4t161k6La7gTWADe4B3NkJMpbHhkuXYuVTlGuKyZmAZUtb6RnqYXpB8v4HL6FS1czOlykVS5wd1+w7P8z0vMuq3h7O"
            + "TY5RrtcRMjw6gQ5Zx3M5i8nZAEuqpK9vYiqcuBKgGmO5Sb7fDMaNVkMJEw2mRLX+KBNQCpSlsWW4IdJW9FjbvtJk8tlExDFZvNeo"
            + "dcifsDFid6BDDCFgVAM1pDXYaZue9hRvvW6Q8zNVvvf8ecoln0zajird8e5viiMioWltdKIvLYRAokJkTKCTAZUYpy+FCU9AdGKE"
            + "CLCVpMVRdNmalvYU82WXzqwhJQSFrGTDmixdBZ/1m5aw8o7bUPk+pg+fYOLsOIHWdC5po64dFqbnEbrK2VOTlIou47M+x0cNlpNm"
            + "Zq7I5GyV+RLU/ZA29sL0ArYS1F23IdYQ0ceICI3tax/HtiLcrGjAvWP2kCTo0yHrSBTVy4TfRUdgj7DyF5p7g60gbYW1jJQDORvy"
            + "GUE+K+jrtPn283NYUjQRGSRkcK+n6JlQdTZtAPU6MYNIuHGSFCa06HR15DBC8K3nTnDjFYPcd9tGimVJPpXl5b3HODMySTqlmtjA"
            + "mmnUZKSmHWkAyLD+1d5q49Z96p7BUiHkSUV7s17zyWZsUpaFoyRaByz4mg6p6clrlvZIWnDZtNZh3SVtDF59PTKVZebcFAeffpJz"
            + "R2cYntLIVIau7ixDl1zOVz7/Ep7xKNY91izvYs/JCtUgnHOo1hW+Fvha4wUBC5UK3W2dFCsllDQN2gWSvyCkwFEqFOpoqu/LmMyx"
            + "GYEcgW+SDl/T0Ed8CJJNEAFA4zlAW5rQHdiQtgXZdFgStgy6DCInorZd2CoViKTpc3Hu/5MEHWTTvHyY45soIxgfn0MpiR8Y5mZK"
            + "bF5XwFVdPPr4QWYXyrQXMtT9ACkMfjyjmHQYTSKCELeavVrAm+5bzp4D05w4U6UlLam5IRzNsuHaywY4enQcHYQz/ptWdbFxRSt7"
            + "dh5mzZp2ulM1Lr9qBZtvu570wCou7D3Ky1/5BiXP5sKkhTtTYLxWoa4VOw7NsWzqCGenoe4ZZmoG0jUWah51V7NQC3A9H6EFdc+L"
            + "qF+gr6OdulujXA/REc2kUbHLMk1gW9EEtm1E/SYB2YrIIiYbI+pWhlNpYfBnKYElY0sQ6R4rgWWHPY+0I8hnFI4SZWHbV5zJthSW"
            + "CSOaUHGN4ccfr+ChfmLMIJuoUmN/5Pqwrj9F4NV5633XUFoo89RLp5haCJhaqOLYgpQDQSDwvQbXrRVBzGp1QyptYUXQaB34OEpi"
            + "WVb0PiHs6d671/PcM8fJZtIElSKDHYoNSyW9/WnufNcttHe04nsuvujkqS9+hwO7LjC4cTu79gxzdniBglNgvl6n7AZ4GmZLVYwU"
            + "SBt8PKbn6uSyDlWfUHdRhNZJY0I6fm1wAxchVGjBIh4kmnR8zGIt1Aafr2hiaxPN412RnqA0Ceo37PWbEPJthVB1SxpsW5CxRFT5"
            + "g0JW0ZoRdLYos7w3I/7t0fGzylIDDzjpzPIIXSjkG1b5Xu+kv1E5WLymtRx/CNfVDC1JM1vxEFpwdniWVavbue7yHqYnp0hbmunp"
            + "Er/563cyP1tidGyetrxNZ96iWNNY0nDZxg4qVQ8hIWsZ3nb3erZtHuDcuQmW9LZRLrq05SxGz1wgcF2uvaSTG69fxW0393Pljcu4"
            + "+f0fRVmSlx99miOvnuDlJ/eyc9ccM/UsB45OMjbrki+kSOUE52dq1ANNLfBBKbSSlOp1qvUAIS3aWmyKVS/SBQh5FPyEZNtE8PEm"
            + "sbuoQSOaavhJOZcYgW0a6GzRIHeKgR0xHsCKRr4sq4FUUhHu37Iltgo7mClHkrYhY0MhLekoKNOSd8QrBxf2WkbrnVqbm6QKSc1C"
            + "yR2NaDLnMbBTCF6HMkr8VKoeJpq4lQLm5mtIpTi34NHq1vnyD06zeiDFO+5YztTYDIZWXv7hc0yPVNmwosDMbAWlQPo+qbRh7VCa"
            + "8xcWcF2f+UqJm27aQr1c5Yc/2ImoLtDX4rN6UHHrzZezal0H7QVJ36pNVOdnOHn0HLsf/RbL1i5j9/46R054jE6UWLbCYuxCndmF"
            + "kKyxqydNf0+WHUdnEJbE1wGuH1ALQjIGHUAgNBemIl4BEzRxLYczEiEhaHNaZxr0OqIBR0mI0YVAiphWNhrGTdq6IiLP0onPD/N7"
            + "g1Qx7IsE/69E6AYsFVqAtC3IphTZtCKXlUZIieuxUygueSDb2v51y7G0MTH68WK9OR2xuIk3yPnFj+ftj/rSEaFAOIwZ5a75rIVj"
            + "CdIZxdqBNkoLRe65shfp+/R0pBmeKnFh1uPKy/o5cmKO8QvjyI5lZGyYm7rApo1LaVMllO8iWzoZ6E0zONhOR4tkdnKetr6V7Dk4"
            + "zql9Jzh2fIpzYx6pnMW6Nd2kWzr58jePEmjDiuUpJqdcimVBIOLzKpNo3tMBflSCNkgCDX7M+i0aZjwmktCRFjBm8dSuiFBGyb3V"
            + "pglwSjKOLky8IZpRQLElCBc3ZEzR0YRSPPUjsZTCUYaUDdlU46sjr+hotRjqsfV8BfnIP558UMDq7mx+yZFUJtdhTJCc82b/H4pJ"
            + "R8iz12i3v75bEGax1FsS5JgE34DW0FZwaMmnOTf6/yvtWmLsOoroqeq+977/mxnbGYfIgcQhCSGYX8RPQk6CCAgSBEgBFBHWbPkJ"
            + "sRqPxAIBAokNYosAibBBEIkQhIwJRHzsIELsfLBjxxniTDx2POP5eN67t4tFdfft+/zsBDGSF57ZzJuurq6qc+qcdZAIdg1bGG0K"
            + "hoMCb3nTDN5/+7Xo9i7i1re/EWvnV7G68greue9GzPYYS+cuoWMdyvEmzl0Err9hN144PcKRv5/A8isXsLy8gZv33Y6nnz+LtXOv"
            + "Yu1ihfe85zocO3kOR48uI8ss3vq2vbjppt146KeHMBy24eBQikMlglJ80VaVupLp9AaLAM6ziJyf0ZPX55emjXGCmNQycUG5M11F"
            + "i4r2Uh86G581WPkA5APOWv0/AzDGRcSPmVDE1C8oMkG3Rei2GN02Y0dPMDfM5JY3DejI06vnv/GjP95qgeNnXbnrIECfJl39tEQT"
            + "zh0h9xO8t+20Wy6Jll49U0ifgBTYFBFYBtbWRnh1bYyiUCDD5ha9dok8G+Pwc2ewdv4cRDax9/jLePJfK1i/ZHDPHS+D4PDMqQrd"
            + "tsXqpW0UNsf9n2I88puj2HvLHI6e2sTKhQpL68dwcX0Ta1sWmbX4499OY3N7DFNkqBxw4tQSXnr5LGzHYKMcB/lnPWCp1L0rbOJI"
            + "bXnnGkJqqY5Q4mQuNU8ybhV74ixHe1u/y5eweCEAm9pGxnhrFyHAsmf4+mCyzDCGAaq08odDZtTkopUTigxo50CvRei1Cd02V/1e"
            + "bl5drQ4C62eNKoJfu2ny1gPMJERgkSYWHSdNQsnqWIhy73IpUZU0qoyDpqnlu2iXHizsmBGHI5uXSozHhEuXKlzXsfjaV9+Pa+Z7"
            + "ePTRf6PMu9gsCS+ubOP8do7VzQxnNwhV2cbqFvCbx17ETTf28K0ffBZ/fuw4/vHcBYwq/StvV4yycriwPsJo7ALPF1tbJVbXtgAG"
            + "quDy5fSZco5QSb0TK361TRqU+dSSPTGwS1jW3DCNqAtEIqdvtheX4LB06nl7THobow6T8aBPaPMYyPyih/GDn8xAu6gMaOVAJ2f0"
            + "WjrsmulZzO/IhZDxL39/5uvHzyw9Z3Tje+ZUZsznjM13OO8IQZJ8rITzTw0XTx8QgsaeYNTKuVxntuE+JimzSHR7OLM26hZXVQka"
            + "j3Hi1CqeWxph5cII9969G+tbFU68sKVF2ajCuBRsbFe4uD3Gv5c28civ/okjz65iJAajUvDSygif/PAbMdNt49mTa8hz442ytCYh"
            + "psTbT8nslQt1gIv6e/oEkhfSlsZnDO+2hHcfNUOaOCF3Rucu8exjL9hQO91E3z+Wei+BvbSb9RAve+ayseJp3lrsFTlrr58J2rke"
            + "fL9rMOgShv3cvfn6Lj+/tHX82z9/9Csi4gyw3wKHx8y716xpfUoUTWFpvl4qI5+WgOSFvZNsQMk0kEK9IDIBNV9eSEb3DAR9RR0i"
            + "bTvG6f+s4/SZDWwLIc8tnnl+AysXSi9EoQc1KitcvFThXW/eiW6rwN+fXQWRUbEHAEWR4cTpi1ha1lUr58G1SgSVVBGOqjxTWEgS"
            + "6RhE27SIx/vxFgX4tSmu721rOA5rkKZ6rjWcmQhWfECpow1sQPsoLHaSzvH9UMf4Ob9Su9hnA4fMEtqZRSvX1N8qCP0Wo98zGHSA"
            + "fs9i15ytds11zF+fOv+V3x85/gTwB48GY4GAh81g2DvMWWufc+PKe5dH2RcSd1XKmETj5rrQc4SGvo42mjWHQCYMn0P2MP7DGzaw"
            + "rC2O3kgX17OjLoJPn1XlMD/bxva4wvLFTSVRBsFGqd/nFPoO5soiDsQ6Zxdf0SfFeSIHX+smmSjH6eFbv11MPqtoQLsozFgXUeIZ"
            + "u/5mB7k98jcbtcVtoHCDnI51vTcV+90+3fNzMOSQW9aUXzBaBaObC4ZdxuzAYKbHmBlm1W17B+bkS9tPfvxLP79DZKEiWhRVQ8Mx"
            + "Bo6MxX3gi3D28VDCEEASb/CVBkPcOHhM7tiF6jhmBFfz28Jb6BE/eJPn0j8HlcArbpFXLgvvrItPkwSncAJePLeusrWGogdiMHZi"
            + "dtM/gxe3QskqbOV9ZwMON+lfGQfiIY27sBvhomJoELqst+mjDInfMQjvutPqPlRSJFHpMyB41otTm7CkYsRnA0ZmnGL8bJAZQZ4R"
            + "8pzRyR36HYN+hzHoGAz7mex5QyFFp4Uzy2tfJML4F784ZgA4P8s9JsD9ZjT67em82APm4m5BWaqsgOefJQJRTTc3rn0RJ2eD6Xy7"
            + "1lWsj6ExOOTIMCJvVhHoEaW3sK9ElyMrp87Yzt/U8LPE4KRhLahTWdeYTEpirRLwBmFv7RJsbGm6PxGxUVxC6lG3C6LMSb+uIJZE"
            + "qrbxq+U1ZZsSx0Td3TOkKKYN7zwB1geNNUocyQwhD+COZbQyvf3tgtBtAYOOwaDDmOkTZoY5ds2Z8m237syWXqkO3Pfln/1EHnrI"
            + "3P6ZxQqXO67uN8ChcjB796/Z5PeKG48hklFCEpEomqw3P6qIX0YWTe+aZ/5MzRKp5ihUldMXlk2zCkZzSMX11u403NKffmxGpPbo"
            + "bUi9eR1dJHMKJy5GdHOI07TRSYOaYz8vEQij1KtP/BYSJ4IOrL+n6vhqNjDEXkRF4s33HhiA0TZQA0SXPVoWSvdqadrvdxiDrsFM"
            + "12Bu1mLHrB2/8/aZbG0zf/jGj/3wvoMHF+xddy1Wk3cwCYIFmp9/vL09coeIsnc7GY0JyKJpQqjgiRtu3dqnBh9cqucAVOvuxYwg"
            + "MmV2yEkwaBA4whR8wSWyKGZCq//KU+ppQVA7eYXDlmSIU3nYluLmPCUeARQzo382WJJSsPYFDGtz5GFZG6aGkQOpBR7DKYEjiE4T"
            + "gUK6Z/Hzfo/0eZZPngGFJSV5ZoJ+mzDsWvS7hJ1z/vBvm82o6B858vye/fc8uL4FHBCiOqx5Gpy3vPy7Dbs9uk9kdJgpyxykjAXU"
            + "FYjCjjx7J5RZvq+vF00TgWVqTg3F33zxnHcBw5E3OgRP2MMnvhzRlFle02h8GschADAKvqjYYvDTYbJqPhlbeKndU32FTORUuCG2"
            + "Q6nHQmjhtOy3Rp+D4L5mCB6yVeHrkC3Y3/A8E+QZkBvx836GzRh5RmhnhHau2z3tFqHfIgw7hGFf2725YYYdM6Z8x1tmM9seHD56"
            + "snffR77wtQ0cANLDv4of+wIDi25+fl93NNr5M2H7CScjx/oX0AElpWrCvhBLbqnzP2dJVu/j7Z/kFoSsIbX0ulz54Kb2IYJG1rka"
            + "jhnnFP5Ag8pmLErD8iWVye9aC0Xptq3UpOgko1EUlHBxSGA9W0cS2fYw6AnFIPv6wDL05vsAYVbDc8P+xsd/Rrd8C2DQNpjrEfo9"
            + "g17XVrt3GHr7LbNsOzO/2ujc88C17/jIhsgCEy06vC7oLgkCABjM3bkA4QNMrINxnQyxEEdnEW2hpHEYynGhCa6gm/D3xgStLBSP"
            + "DEjlD4Ihr7GyQomxBU0xu7o8AHyW4rp/D86jEcShVCKWEfXASZWxA1ffC3U3JPP1n3YeJkDAXjFN27sq9vqhaLSkkz21DyJkhjy+"
            + "r1mgsIwir1DkjG5m0SoEnRZj2DUYduAGfeNu3jOwO3cUaPdmDszd+f1FQCALC0yLi+7qcN0V4bwFAhbdzMyd+wX8XTL5HSQlRMZV"
            + "0xxnylviUR9JCiz1XUtZwDwRAJ4vJzzBNQw1gbns5kfevCTW7FdBKRvGlEG4KvbpifFDkuOCwibEgY3UhZyIPn86Q9cBUENfy3mX"
            + "DvHVvw5uwhApbPQwVLzRWtUgYNIqv8i0AAzpv5U5dHJ4aJel1yY30yNcd03L7Lm2j267c1jQ++r1n/jOIVkA44DIZNr/XwLAf+23"
            + "wKESgB3OfegLcPJlZvtWbQsrQMrgJkCAkFCUHdGEGTZbUQtNilfdSm9tw99GarsaLTw92S0R8mpW+DJlO4kuDxZqdiecEB2YLq8a"
            + "vQpblIgDHIglKqlykvYpaZYjo4eUreP9rCNhlZj1+wwYdrAgWMvIrGL8gdJdWKDILGwuaGUi7Vyk1yIZdC3PDQq6Zi5Hv2NhjT3a"
            + "6/e/t++BXT8GFsuDC/vtXYuHytez7vs6v+onAbgt7/fnP8pMnxeS/Ux8Dch490tpiC0TBRv1GgSiZsKMCJpEmhRPyNBUngVK8d1W"
            + "/mL661cTHQBNeWImO4Ra/JL8ygODkwJWby9HHx5JTLN8puCoxBsLyrC5S3B+8KNgja5qcyz2MuOQGQNjKhVuMnrLc8sK7HgCZ6tF"
            + "aOVANwe6hUG3bf3iLb+SGz4E2J88+M0nHwGOjfTvNf29/z8DoDkrqL/13vl227yPiD8IpneR4AZht5OIepTO067AKU32giOWTtT8"
            + "qRNpnFzt1CrJU+MmJnaJXE3o0f3v4RLFz+DxV7ugeF6+19xnCv7JtZR+De9qGo+4QSMbSOIZJZHnp6aYWg9okWf806CcfWONBoKt"
            + "kFkNiiIjFLlbzxgrhnAyN/TE1lge+9NfVv5ycuOp5fCx/a2vXgdzN379F263UUk6RN0aAAAAAElFTkSuQmCC";

        public static Icon Get()
        {
            if (cached != null) return cached;
            try
            {
                byte[] bytes = Convert.FromBase64String(PngBase64);
                using (MemoryStream stream = new MemoryStream(bytes))
                using (Bitmap bitmap = new Bitmap(stream))
                    cached = Icon.FromHandle(bitmap.GetHicon());
            }
            catch { cached = null; }
            return cached;
        }

        public static void Apply(Form form)
        {
            try
            {
                Icon icon = Get();
                if (icon != null) form.Icon = icon;
            }
            catch { }
        }
    }

    internal static class AppInfo
    {
        public const string Version = "1.4.0";
        public const string Repo = "artuSants/magic-screen";
    }

    // Atualizacao automatica: consulta a release mais nova no GitHub, baixa o
    // EscreverNaTela.exe dela, substitui o executavel atual e reabre o app.
    internal static class UpdateChecker
    {
        private static bool checking;

        public static void Check(Form owner, Label status, bool manual)
        {
            if (checking)
            {
                if (manual && status != null) status.Text = "Já estou verificando atualizações...";
                return;
            }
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
                        client.Headers.Add("User-Agent", "MagicScreen/" + AppInfo.Version);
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
                        client.Headers.Add("User-Agent", "MagicScreen/" + AppInfo.Version);
                        client.DownloadFile(downloadUrl, tempExe);
                    }
                    if (!File.Exists(tempExe) || new FileInfo(tempExe).Length < 10000)
                        error = "O arquivo baixado veio incompleto.";
                    else
                    {
                        using (FileStream fs = File.OpenRead(tempExe))
                        {
                            if (fs.ReadByte() != 'M' || fs.ReadByte() != 'Z')
                                error = "O arquivo baixado não é um executável válido.";
                        }
                    }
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
                        try { StartUpdater(tempExe); }
                        catch (Exception ex)
                        {
                            if (status != null) status.Text = "A atualização falhou: " + ex.Message;
                            MessageBox.Show(owner, "Não consegui iniciar a atualização.\r\n\r\n" + ex.Message,
                                "Atualização", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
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
            string logPath = Path.Combine(Path.GetTempPath(), "magic-screen-update.log");
            string[] lines = new string[]
            {
                "@echo off",
                "title Magic Screen - atualizando",
                "echo Atualizando o Magic Screen, um instante...",
                "echo [%date% %time%] atualizador iniciado > \"" + logPath + "\"",
                "set /a tentativas=0",
                ":esperar",
                "ping -n 2 127.0.0.1 >nul",
                "copy /y \"" + tempExe + "\" \"" + currentExe + "\" >nul 2>>\"" + logPath + "\"",
                "if not errorlevel 1 goto pronto",
                "set /a tentativas+=1",
                "echo tentativa %tentativas% falhou >> \"" + logPath + "\"",
                "if %tentativas% GEQ 60 goto falhou",
                "goto esperar",
                ":falhou",
                "echo [%date% %time%] nao consegui substituir o exe >> \"" + logPath + "\"",
                "echo Nao consegui atualizar automaticamente. Baixe a versao nova no GitHub:",
                "echo https://github.com/artuSants/magic-screen/releases/latest",
                "pause",
                "exit",
                ":pronto",
                "echo [%date% %time%] exe substituido, reabrindo >> \"" + logPath + "\"",
                "start \"\" \"" + currentExe + "\"",
                "del \"" + tempExe + "\" >nul 2>nul",
                "del \"%~f0\" >nul 2>nul"
            };
            File.WriteAllText(batPath, string.Join("\r\n", lines), Encoding.Default);
            ProcessStartInfo info = new ProcessStartInfo(batPath);
            info.WindowStyle = ProcessWindowStyle.Minimized;
            Process.Start(info);
            Environment.Exit(0);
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
            Text = "Magic Screen v" + AppInfo.Version;
            AppIcon.Apply(this);
            Width = 560;
            Height = 448;
            MinimumSize = new Size(520, 400);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 10f);
            KeyPreview = true;

            Label title = Theme.MakeLabel("✨ Magic Screen", 20f, Theme.Text, true);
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
            toolbarForm.Text = "Ferramentas — Magic Screen";
            AppIcon.Apply(toolbarForm);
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

            Text = "Editor — Magic Screen";
            AppIcon.Apply(this);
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
