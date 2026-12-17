using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Windows.Forms;

// Einheitliches Erscheinungsbild (Farben, Schaltflächen, Karten, Tabelle).
static class Design
{
    public static readonly Color Rot = Color.FromArgb(196, 22, 42);
    public static readonly Color RotDunkel = Color.FromArgb(150, 12, 28);
    public static readonly Color RotHell = Color.FromArgb(253, 236, 238);
    public static readonly Color Blau = Color.FromArgb(0, 92, 175);
    public static readonly Color BlauHell = Color.FromArgb(230, 241, 252);
    public static readonly Color Grau = Color.FromArgb(108, 117, 125);
    public static readonly Color GrauHell = Color.FromArgb(241, 243, 245);
    public static readonly Color Rahmen = Color.FromArgb(222, 226, 230);
    public static readonly Color Hintergrund = Color.FromArgb(245, 246, 248);
    public static readonly Color Text = Color.FromArgb(33, 37, 41);
    public static readonly Color Gruen = Color.FromArgb(25, 135, 84);
    public static readonly Color GruenHell = Color.FromArgb(225, 245, 234);
    public static readonly Color Orange = Color.FromArgb(214, 112, 0);
    public static readonly Color OrangeHell = Color.FromArgb(255, 241, 222);

    public static Font Schrift(float groesse, FontStyle stil = FontStyle.Regular)
    {
        return new Font("Segoe UI", groesse, stil);
    }

    public static void DoppelPuffer(Control c)
    {
        try
        {
            typeof(Control).InvokeMember("DoubleBuffered", BindingFlags.SetProperty | BindingFlags.Instance | BindingFlags.NonPublic, null, c, new object[] { true });
        }
        catch { }
    }

    // ---------- Schaltflächen ----------

    public enum Art { Primaer, Sekundaer, Leise }

    public static Button Knopf(string text, Art art = Art.Sekundaer)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            Padding = new Padding(10, 3, 10, 3), Margin = new Padding(4, 3, 4, 3), UseVisualStyleBackColor = false,
            Font = Schrift(9.5f, art == Art.Primaer ? FontStyle.Bold : FontStyle.Regular)
        };
        switch (art)
        {
            case Art.Primaer:
                b.BackColor = Rot; b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = RotDunkel;
                b.FlatAppearance.MouseDownBackColor = RotDunkel;
                b.Padding = new Padding(18, 7, 18, 7);
                break;
            case Art.Sekundaer:
                b.BackColor = Color.White; b.ForeColor = Text;
                b.FlatAppearance.BorderColor = Rahmen; b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.MouseOverBackColor = GrauHell;
                b.FlatAppearance.MouseDownBackColor = Rahmen;
                break;
            default:
                b.BackColor = Color.Transparent; b.ForeColor = Blau;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = BlauHell;
                b.FlatAppearance.MouseDownBackColor = BlauHell;
                break;
        }
        b.EnabledChanged += (s, e) =>
        {
            if (art == Art.Primaer) { b.BackColor = b.Enabled ? Rot : Color.FromArgb(225, 160, 168); }
        };
        return b;
    }

    // ---------- Textfeld mit Rahmen ----------

    public static Panel Feld(TextBox box)
    {
        var p = new RahmenPanel { Dock = DockStyle.Fill, Height = 30, Padding = new Padding(8, 6, 8, 4), BackColor = Color.White, Margin = new Padding(0, 3, 6, 3) };
        box.BorderStyle = BorderStyle.None; box.Dock = DockStyle.Fill; box.BackColor = Color.White; box.Font = Schrift(9.5f);
        p.Controls.Add(box);
        p.MinimumSize = new Size(0, 30);
        return p;
    }

    // ---------- Überschriften ----------

    public static Label Titel(string text)
    {
        return new Label { Text = text, AutoSize = true, Font = Schrift(11f, FontStyle.Bold), ForeColor = Text, Margin = new Padding(0, 0, 0, 2) };
    }

    public static Label Untertitel(string text)
    {
        return new Label { Text = text, AutoSize = true, Font = Schrift(9f), ForeColor = Grau, Margin = new Padding(0, 0, 0, 8) };
    }

    public static Label Schritt(int nr)
    {
        var l = new SchrittLabel { Nummer = nr, Size = new Size(26, 26), Margin = new Padding(0, 1, 8, 0) };
        return l;
    }

    // ---------- Tabelle ----------

    public static void TabelleGestalten(DataGridView g)
    {
        DoppelPuffer(g);
        g.BorderStyle = BorderStyle.None;
        g.BackgroundColor = Color.White;
        g.GridColor = Color.FromArgb(236, 238, 241);
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersHeight = 34;
        g.ColumnHeadersDefaultCellStyle.BackColor = GrauHell;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Grau;
        g.ColumnHeadersDefaultCellStyle.Font = Schrift(9f, FontStyle.Bold);
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = GrauHell;
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
        g.DefaultCellStyle.Font = Schrift(9.5f);
        g.DefaultCellStyle.ForeColor = Text;
        g.DefaultCellStyle.BackColor = Color.White;
        g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(255, 226, 230);
        g.DefaultCellStyle.SelectionForeColor = Text;
        g.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
        g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(250, 251, 252);
        g.RowTemplate.Height = 30;
        g.AllowUserToResizeRows = false;
        g.ScrollBars = ScrollBars.Vertical;
    }

    // Abgerundetes Rechteck
    public static GraphicsPath Rund(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        if (d > r.Height) d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // Kleines farbiges Etikett ("Pille") in eine Zelle zeichnen
    public static void Pille(Graphics g, Rectangle zelle, string text, Color vorne, Color hinten, Font f)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var gr = TextRenderer.MeasureText(text, f);
        int h = Math.Min(22, zelle.Height - 6);
        var r = new Rectangle(zelle.X + 6, zelle.Y + (zelle.Height - h) / 2, Math.Min(gr.Width + 12, zelle.Width - 10), h);
        using (var path = Rund(r, h / 2))
        using (var b = new SolidBrush(hinten)) g.FillPath(b, path);
        TextRenderer.DrawText(g, text, f, r, vorne, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }
}

// Weiße Karte mit feinem Rahmen
class Karte : Panel
{
    public Karte()
    {
        BackColor = Color.White;
        Padding = new Padding(18, 14, 18, 14);
        Margin = new Padding(0, 0, 0, 12);
        Design.DoppelPuffer(this);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Design.Rahmen)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}

class RahmenPanel : Panel
{
    public bool Fokus;
    public RahmenPanel() { Design.DoppelPuffer(this); }
    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        e.Control.GotFocus += (s, a) => { Fokus = true; Invalidate(); };
        e.Control.LostFocus += (s, a) => { Fokus = false; Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Fokus ? Design.Rot : Design.Rahmen)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}

// Runde Schrittnummer
class SchrittLabel : Label
{
    public int Nummer;
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent != null ? Parent.BackColor : Color.White);
        using (var b = new SolidBrush(Design.Rot)) e.Graphics.FillEllipse(b, 0, 0, Width - 1, Height - 1);
        using (var f = Design.Schrift(10f, FontStyle.Bold))
            TextRenderer.DrawText(e.Graphics, Nummer.ToString(), f, new Rectangle(0, 0, Width, Height), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

// Rote Kopfleiste mit Logo, Titel und Version
class Kopfleiste : Panel
{
    public string Titel = "", Untertitel = "", Rechts = "";
    readonly Image logo;

    public Kopfleiste(Icon icon)
    {
        Height = 72; Dock = DockStyle.Top;
        Design.DoppelPuffer(this);
        try
        {
            var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png");
            if (st != null) logo = Image.FromStream(st);
        }
        catch { logo = null; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var br = new LinearGradientBrush(ClientRectangle, Design.Rot, Design.RotDunkel, LinearGradientMode.Horizontal))
            g.FillRectangle(br, ClientRectangle);
        int x = 22;
        // Logo (wie das Programmsymbol): Paket, das sich in zwei Richtungen aufteilt
        var lr = new Rectangle(x - 2, (Height - 48) / 2, 48, 48);
        if (logo != null)
        {
            // Logo mit weißem Rand, damit es sich von der roten Leiste abhebt
            using (var rand = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
            using (var pfad = Design.Rund(new Rectangle(lr.X - 3, lr.Y - 3, lr.Width + 6, lr.Height + 6), 13))
                g.FillPath(rand, pfad);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(logo, lr);
        }
        else
        using (var hell = new SolidBrush(Color.FromArgb(45, 255, 255, 255)))
        using (var path = Design.Rund(lr, 10))
            g.FillPath(hell, path);
        float s = lr.Width / 256f;
        Func<float, float, PointF> P = (px, py) => new PointF(lr.X + px * s, lr.Y + py * s);
        using (var weiss = new SolidBrush(Color.White))
        using (var rot = new SolidBrush(Design.RotDunkel))
        using (var stift = new Pen(Color.White, 15 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.FillRectangle(weiss, lr.X + 82 * s, lr.Y + 36 * s, 92 * s, 72 * s);
            g.FillRectangle(rot, lr.X + 120 * s, lr.Y + 36 * s, 16 * s, 72 * s);
            g.DrawLines(stift, new[] { P(64, 196), P(128, 130), P(192, 196) });
            g.FillPolygon(weiss, new[] { P(44, 182), P(84, 182), P(56, 222) });
            g.FillPolygon(weiss, new[] { P(172, 182), P(212, 182), P(200, 222) });
        }
        x += 62;
        using (var f1 = Design.Schrift(15f, FontStyle.Bold))
        using (var f2 = Design.Schrift(9.5f))
        {
            TextRenderer.DrawText(g, Titel, f1, new Point(x, 13), Color.White, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Untertitel, f2, new Point(x + 1, 42), Color.FromArgb(255, 220, 224), TextFormatFlags.NoPadding);
            var gr = TextRenderer.MeasureText(Rechts, f2);
            TextRenderer.DrawText(g, Rechts, f2, new Point(Width - gr.Width - 22, (Height - gr.Height) / 2), Color.FromArgb(255, 220, 224), TextFormatFlags.NoPadding);
        }
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}

// Kennzahl-Kachel (z. B. "190 verschiedene – TruckCom ToyotaBT")
class Kachel : Panel
{
    public Color Farbe = Design.Rot;
    public string Zahl = "–", Bezeichnung = "", Zusatz = "";

    public Kachel()
    {
        Height = 74; BackColor = Color.White; Margin = new Padding(0, 0, 12, 0);
        Design.DoppelPuffer(this);
    }

    public void Setzen(string zahl, string zusatz) { Zahl = zahl; Zusatz = zusatz; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var p = new Pen(Design.Rahmen)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        using (var b = new SolidBrush(Farbe)) g.FillRectangle(b, 0, 0, 5, Height);
        using (var fz = Design.Schrift(18f, FontStyle.Bold))
        using (var fb = Design.Schrift(9f, FontStyle.Bold))
        using (var fs = Design.Schrift(8.5f))
        {
            TextRenderer.DrawText(g, Bezeichnung.ToUpperInvariant(), fb, new Point(18, 10), Design.Grau, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Zahl, fz, new Point(16, 28), Farbe, TextFormatFlags.NoPadding);
            var gz = TextRenderer.MeasureText(Zahl, fz);
            TextRenderer.DrawText(g, Zusatz, fs, new Rectangle(24 + gz.Width, 36, Width - gz.Width - 30, 20), Design.Grau,
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}

// Ablagefläche zum Hineinziehen der ZIP
class Ablage : Panel
{
    public string Haupttext = "ZIP-Datei hierher ziehen", Nebentext = "oder unten auswählen";
    public bool Aktiv;

    public Ablage()
    {
        Height = 84; Dock = DockStyle.Top; BackColor = Color.FromArgb(252, 252, 253); Cursor = Cursors.Hand;
        Design.DoppelPuffer(this);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Aktiv ? Design.RotHell : BackColor);
        using (var p = new Pen(Aktiv ? Design.Rot : Color.FromArgb(200, 205, 210), 1.5f) { DashStyle = DashStyle.Dash })
        using (var path = Design.Rund(new Rectangle(1, 1, Width - 3, Height - 3), 8))
            g.DrawPath(p, path);

        // Symbol: Pfeil nach unten in Ablage
        int cx = 38, cy = Height / 2;
        using (var p = new Pen(Aktiv ? Design.Rot : Design.Grau, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.DrawLine(p, cx, cy - 14, cx, cy + 4);
            g.DrawLines(p, new[] { new Point(cx - 7, cy - 3), new Point(cx, cy + 4), new Point(cx + 7, cy - 3) });
            g.DrawLines(p, new[] { new Point(cx - 14, cy + 4), new Point(cx - 14, cy + 13), new Point(cx + 14, cy + 13), new Point(cx + 14, cy + 4) });
        }
        using (var f1 = Design.Schrift(10.5f, FontStyle.Bold))
        using (var f2 = Design.Schrift(9f))
        {
            int x = 70;
            var r1 = new Rectangle(x, cy - 20, Width - x - 12, 22);
            var r2 = new Rectangle(x, cy + 2, Width - x - 12, 20);
            TextRenderer.DrawText(g, Haupttext, f1, r1, Design.Text, TextFormatFlags.NoPadding | TextFormatFlags.PathEllipsis);
            TextRenderer.DrawText(g, Nebentext, f2, r2, Design.Grau, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}

// Schlanker Fortschrittsbalken in Firmenfarbe
class Balken : Control
{
    int max = 100, wert;
    public int Maximum { get { return max; } set { max = Math.Max(1, value); Invalidate(); } }
    public int Value { get { return wert; } set { wert = Math.Max(0, Math.Min(value, max)); Invalidate(); } }
    public Balken() { Height = 8; Design.DoppelPuffer(this); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent != null ? Parent.BackColor : Color.White);
        var r = new Rectangle(0, (Height - 8) / 2, Width - 1, 7);
        using (var path = Design.Rund(r, 3)) using (var b = new SolidBrush(Design.GrauHell)) g.FillPath(b, path);
        int w = (int)((long)(Width - 1) * wert / max);
        if (w > 6)
            using (var path = Design.Rund(new Rectangle(0, r.Y, w, 7), 3)) using (var b = new SolidBrush(Design.Rot)) g.FillPath(b, path);
    }
}
