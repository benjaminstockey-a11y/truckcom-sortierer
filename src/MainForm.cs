using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

class MainForm : Form
{
    Einstellungen einst = Einstellungen.Laden();
    List<Paket> pakete = new List<Paket>();
    bool beschaeftigt;

    Panel updateLeiste; Label updateText; Button updateKnopf; UpdateInfo updateInfo;
    TextBox txtQuelle, txtBT, txtWS;
    CheckBox chkUnterordner, chkErsetzen;
    Label lblZusammenfassung, lblStatus;
    DataGridView grid;
    Button btnAbbrechen;
    FlowLayoutPanel zuordnenLeiste;
    Label lblDetail;
    Button btnSortieren, btnOeffnenBT, btnOeffnenWS, btnQuelleZip, btnQuelleOrdner;
    Balken fortschritt;


    bool startVersteckt, beenden, autoLaeuft;
    NotifyIcon tray;
    ToolStripMenuItem trayUeberwachen;
    DownloadWaechter waechter = new DownloadWaechter();
    readonly Queue<string> autoWarteschlange = new Queue<string>();
    CheckBox chkUeberwachen;
    System.Windows.Forms.Timer updateTimer;

    public MainForm(string startQuelle, bool hintergrund = false)
    {
        startVersteckt = hintergrund;
        Text = App.DisplayName;
        try { Icon = Icon.ExtractAssociatedIcon(App.CurrentExe); } catch { }
        Font = new Font("Segoe UI", 9.5f);
        MinimumSize = new Size(980, 680);
        Size = new Size(1180, 820);
        StartPosition = FormStartPosition.CenterScreen;

        Aufbauen();
        TrayEinrichten();
        EinzelinstanzEmpfangen();
        waechter.NeueZip += pfad => { try { BeginInvoke((Action)(() => AutoNeueZip(pfad))); } catch { } };
        UeberwachungAnwenden(false);
        updateTimer = new System.Windows.Forms.Timer { Interval = 60 * 60 * 1000 };
        updateTimer.Tick += (s, e) => UpdateImHintergrund();
        updateTimer.Start();
        toyotaTimer = new System.Windows.Forms.Timer { Interval = 30 * 60 * 1000 };
        toyotaTimer.Tick += (s, e) => ToyotaTaeglich();
        toyotaTimer.Start();
        var ersteRunde = new System.Windows.Forms.Timer { Interval = 20000 };
        ersteRunde.Tick += (s, e) => { ersteRunde.Stop(); ToyotaTaeglich(); };
        ersteRunde.Start();
        dlTimer = new System.Windows.Forms.Timer { Interval = 6000 };
        dlTimer.Tick += (s, e) => DownloadNaechster();
        if (startVersteckt) UpdateImHintergrund();

        Shown += (s, e) =>
        {
            ActiveControl = btnQuelleZip;
            if (!string.IsNullOrEmpty(startQuelle)) QuelleLaden(startQuelle);
            UpdateImHintergrund();
        };
        FormClosing += (s, e) =>
        {
            // Mit aktiver Überwachung: Fenster-X schließt nur das Fenster, das Programm läuft im Infobereich weiter
            if (!beenden && einst.Ueberwachen && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                EinstellungenUebernehmen();
                Hide();
                if (updateInfo != null && !updateInstalliert && !beschaeftigt && !autoLaeuft && erwartet.Count == 0)
                {
                    UpdateStarten();   // startet die neue Version unsichtbar im Hintergrund neu
                    return;
                }
                if (!einst.HinweisHintergrundGezeigt)
                {
                    einst.HinweisHintergrundGezeigt = true; einst.Speichern();
                    Melden("Läuft im Hintergrund weiter", "Neue TruckCom-Downloads werden automatisch sortiert. Beenden über das Symbol hier unten rechts.", ToolTipIcon.Info);
                }
                return;
            }
            if (beschaeftigt) { e.Cancel = MessageBox.Show("Es wird gerade kopiert. Trotzdem beenden?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes; }
            EinstellungenUebernehmen();
            if (!e.Cancel) { Sortierer.Schliessen(); waechter.Stop(); if (tray != null) tray.Visible = false; }
            if (!e.Cancel && updateInfo != null && !updateInstalliert)
            {
                // Still installieren, ohne Neustart
                try { Updater.Installieren(updateInfo, false); updateInstalliert = true; } catch { }
            }
        };
    }

    bool updateInstalliert;

    Kopfleiste kopf;
    Ablage ablage;
    Kachel kGesamt, kBT, kWS, kUnbekannt;

    void Aufbauen()
    {
        BackColor = Design.Hintergrund;
        ForeColor = Design.Text;
        Design.DoppelPuffer(this);

        // ---------- Kopfleiste ----------
        kopf = new Kopfleiste(Icon);
        kopf.Titel = App.DisplayName;
        kopf.Untertitel = "Toyota-Softwarepakete automatisch für TruckCom sortieren";
        kopf.Rechts = "Version " + AppVersion.Text;

        // ---------- Update-Hinweis ----------
        updateLeiste = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Design.OrangeHell, Visible = false, Padding = new Padding(20, 5, 20, 5) };
        updateText = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Design.Text, Font = Design.Schrift(9.5f) };
        updateKnopf = Design.Knopf("Jetzt aktualisieren", Design.Art.Sekundaer);
        updateKnopf.AutoSize = false; updateKnopf.Width = 170; updateKnopf.Dock = DockStyle.Right;
        updateKnopf.Click += (s, e) => UpdateStarten();
        updateLeiste.Controls.Add(updateText); updateLeiste.Controls.Add(updateKnopf);

        // ---------- Fußleiste ----------
        var fuss = new Panel { Dock = DockStyle.Bottom, Height = 70, BackColor = Color.White, Padding = new Padding(20, 12, 20, 12) };
        fuss.Paint += (s, e) => { using (var pen = new Pen(Design.Rahmen)) e.Graphics.DrawLine(pen, 0, 0, fuss.Width, 0); };
        var fussTabelle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, BackColor = Color.White };
        fussTabelle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fussTabelle.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
        fussTabelle.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fussTabelle.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var statusBox = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Anchor = AnchorStyles.Left, WrapContents = false, Margin = new Padding(0), BackColor = Color.White };
        lblStatus = new Label { AutoSize = true, Text = "Bereit.", Font = Design.Schrift(9.5f, FontStyle.Bold), ForeColor = Design.Text, Margin = new Padding(0, 0, 0, 2) };
        lblDetail = new Label { AutoSize = true, Text = "", Font = Design.Schrift(8.75f), ForeColor = Design.Grau, Margin = new Padding(0) };
        statusBox.Controls.Add(lblStatus); statusBox.Controls.Add(lblDetail);
        fortschritt = new Balken { Anchor = AnchorStyles.Left | AnchorStyles.Right, Visible = false, Margin = new Padding(10, 0, 16, 0) };
        btnAbbrechen = Design.Knopf("Abbrechen", Design.Art.Sekundaer);
        btnAbbrechen.Visible = false; btnAbbrechen.Anchor = AnchorStyles.Right;
        btnAbbrechen.Click += (s, e) => { Sortierer.Abbrechen = true; btnAbbrechen.Enabled = false; lblDetail.Text = "breche ab…"; };
        btnSortieren = Design.Knopf("Sortieren und kopieren", Design.Art.Primaer);
        btnSortieren.Enabled = false; btnSortieren.Anchor = AnchorStyles.Right;
        btnSortieren.Click += (s, e) => Kopieren();
        fussTabelle.Controls.Add(statusBox, 0, 0); fussTabelle.Controls.Add(fortschritt, 1, 0);
        fussTabelle.Controls.Add(btnAbbrechen, 2, 0); fussTabelle.Controls.Add(btnSortieren, 3, 0);
        fuss.Controls.Add(fussTabelle);

        // ---------- Inhalt ----------
        var inhalt = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(20, 16, 20, 8), BackColor = Design.Hintergrund };
        inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        inhalt.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Zeile 1: Quelle | Ziel
        var oben = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true, Margin = new Padding(0) };
        oben.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        oben.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));

        // Karte 1: Quelle
        var k1 = new Karte { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 12), Height = 218 };
        var k1inhalt = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.White };
        k1inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        k1inhalt.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        k1inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        k1inhalt.Controls.Add(KopfZeile(1, "Download wählen", "OneDrive-ZIP oder entpackter Ordner"), 0, 0);
        ablage = new Ablage { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 6) };
        ablage.Click += (s, e) => ZipWaehlen();
        k1inhalt.Controls.Add(ablage, 0, 1);
        txtQuelle = new TextBox { Visible = false };
        txtQuelle.TextChanged += (s, e) =>
        {
            if (string.IsNullOrEmpty(txtQuelle.Text)) { ablage.Haupttext = "ZIP-Datei hierher ziehen"; ablage.Nebentext = "oder unten auswählen"; }
            else
            {
                ablage.Haupttext = Path.GetFileName(txtQuelle.Text.TrimEnd('\\'));
                string info = "";
                try { if (File.Exists(txtQuelle.Text)) info = GroesseText(new FileInfo(txtQuelle.Text).Length) + "  ·  "; } catch { }
                ablage.Nebentext = info + Path.GetDirectoryName(txtQuelle.Text.TrimEnd('\\'));
            }
            ablage.Invalidate();
        };
        var knoepfe1 = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Color.White, WrapContents = false };
        btnQuelleZip = Design.Knopf("ZIP-Datei wählen…");
        btnQuelleOrdner = Design.Knopf("Ordner wählen…");
        btnQuelleZip.Margin = new Padding(0, 3, 6, 0);
        btnQuelleZip.Click += (s, e) => ZipWaehlen();
        btnQuelleOrdner.Click += (s, e) =>
        {
            using (var d = new FolderBrowserDialog { Description = "Entpackten Ordner mit den Paketen wählen" })
                if (d.ShowDialog(this) == DialogResult.OK) QuelleLaden(d.SelectedPath);
        };
        knoepfe1.Controls.Add(btnQuelleZip); knoepfe1.Controls.Add(btnQuelleOrdner); knoepfe1.Controls.Add(txtQuelle);
        k1inhalt.Controls.Add(knoepfe1, 0, 2);
        k1.Controls.Add(k1inhalt);

        // Karte 2: Ziele
        var k2 = new Karte { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12), Height = 218 };
        var k2inhalt = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.White };
        k2inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        k2inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        k2inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        k2inhalt.Controls.Add(KopfZeile(2, "Zielordner", "Hierhin werden die Pakete kopiert – wird gespeichert"), 0, 0);
        var tz = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, BackColor = Color.White, Margin = new Padding(0) };
        tz.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        tz.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tz.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        tz.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        txtBT = new TextBox { Text = einst.ZielBT };
        txtWS = new TextBox { Text = einst.ZielWS };
        btnOeffnenBT = Design.Knopf("Öffnen", Design.Art.Leise);
        btnOeffnenWS = Design.Knopf("Öffnen", Design.Art.Leise);
        btnOeffnenBT.Click += (s, e) => OrdnerOeffnen(txtBT.Text);
        btnOeffnenWS.Click += (s, e) => OrdnerOeffnen(txtWS.Text);
        ZielZeile(tz, 0, "ToyotaBT", Design.Rot, txtBT, btnOeffnenBT);
        ZielZeile(tz, 1, "Warehouse Service", Design.Blau, txtWS, btnOeffnenWS);
        k2inhalt.Controls.Add(tz, 0, 1);
        var optionen = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 6, 0, 0), BackColor = Color.White };
        chkUnterordner = new CheckBox { Text = "Fahrzeug-Unterordner beibehalten", AutoSize = true, Checked = einst.Unterordner, ForeColor = Design.Text, Margin = new Padding(2, 3, 18, 3) };
        chkErsetzen = new CheckBox { Text = "Abweichende Dateien im Ziel ersetzen", AutoSize = true, Checked = einst.Ersetzen, ForeColor = Design.Text, Margin = new Padding(2, 3, 3, 3) };
        var tipp = new ToolTip();
        tipp.SetToolTip(chkUnterordner, "Aus: alle ZIPs direkt in den Zielordner (empfohlen).\nAn: je Fahrzeugtyp ein eigener Unterordner.");
        tipp.SetToolTip(chkErsetzen, "Liegt im Ziel schon eine Datei mit gleichem Namen, aber anderem Inhalt, wird sie überschrieben.");
        chkUeberwachen = new CheckBox { Text = "Downloads-Ordner automatisch überwachen", AutoSize = true, Checked = einst.Ueberwachen, ForeColor = Design.Text, Font = Design.Schrift(9.5f, FontStyle.Bold), Margin = new Padding(2, 3, 3, 3) };
        tipp.SetToolTip(chkUeberwachen, "Neue TruckCom-Downloads im Downloads-Ordner werden automatisch sortiert und kopiert.\nDas Programm läuft dafür im Infobereich weiter und startet mit Windows.");
        chkUeberwachen.CheckedChanged += (s, e) => { einst.Ueberwachen = chkUeberwachen.Checked; einst.Speichern(); UeberwachungAnwenden(true); };
        optionen.Controls.Add(chkUnterordner); optionen.Controls.Add(chkErsetzen); optionen.Controls.Add(chkUeberwachen);
        k2inhalt.Controls.Add(optionen, 0, 2);
        k2.Controls.Add(k2inhalt);

        oben.Controls.Add(k1, 0, 0); oben.Controls.Add(k2, 1, 0);
        inhalt.Controls.Add(oben, 0, 0);

        // Zeile 2: Kennzahlen
        var kacheln = new TableLayoutPanel { Dock = DockStyle.Top, Height = 74, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 12) };
        for (int i = 0; i < 4; i++) kacheln.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        kGesamt = new Kachel { Dock = DockStyle.Fill, Bezeichnung = "Gefunden", Farbe = Design.Text };
        kBT = new Kachel { Dock = DockStyle.Fill, Bezeichnung = "TruckCom ToyotaBT", Farbe = Design.Rot };
        kWS = new Kachel { Dock = DockStyle.Fill, Bezeichnung = "TruckCom Warehouse Service", Farbe = Design.Blau };
        kUnbekannt = new Kachel { Dock = DockStyle.Fill, Bezeichnung = "Nicht zugeordnet", Farbe = Design.Grau, Margin = new Padding(0) };
        kacheln.Controls.Add(kGesamt, 0, 0); kacheln.Controls.Add(kBT, 1, 0); kacheln.Controls.Add(kWS, 2, 0); kacheln.Controls.Add(kUnbekannt, 3, 0);
        inhalt.Controls.Add(ToyotaLeisteBauen(tipp), 0, 1);
        inhalt.Controls.Add(kacheln, 0, 2);

        // Zeile 3: Liste
        var k3 = new Karte { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(1) };
        var k3inhalt = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.White };
        k3inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        k3inhalt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        k3inhalt.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var listenKopf = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(17, 12, 17, 4), BackColor = Color.White, WrapContents = false };
        var lt = Design.Titel("Pakete"); lt.Margin = new Padding(0, 0, 12, 0);
        lblZusammenfassung = new Label { AutoSize = true, Text = "Noch keine Datei geladen.", ForeColor = Design.Grau, Font = Design.Schrift(9.5f), Margin = new Padding(0, 3, 0, 0) };
        listenKopf.Controls.Add(lt); listenKopf.Controls.Add(lblZusammenfassung);
        k3inhalt.Controls.Add(listenKopf, 0, 0);

        zuordnenLeiste = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Visible = false, Padding = new Padding(14, 2, 14, 8), BackColor = Color.White, WrapContents = true };
        var lblZ = new Label { AutoSize = true, Text = "Markierte zuordnen:", ForeColor = Design.Grau, Margin = new Padding(3, 9, 4, 3) };
        var bAlle = Design.Knopf("Alle nicht zugeordneten markieren", Design.Art.Leise);
        var bBT = Design.Knopf("→ ToyotaBT"); bBT.ForeColor = Design.Rot;
        var bWS = Design.Knopf("→ Warehouse Service"); bWS.ForeColor = Design.Blau;
        var bWeg = Design.Knopf("Zuordnung aufheben");
        tipp.SetToolTip(bBT, "Wird je Ordner gemerkt und beim nächsten Download automatisch angewendet.");
        tipp.SetToolTip(bWS, "Wird je Ordner gemerkt und beim nächsten Download automatisch angewendet.");
        bAlle.Click += (s, e) => AlleUnbekanntenMarkieren();
        bBT.Click += (s, e) => MarkierteZuordnen(PaketTyp.ToyotaBT);
        bWS.Click += (s, e) => MarkierteZuordnen(PaketTyp.WarehouseService);
        bWeg.Click += (s, e) => MarkierteZuordnen(PaketTyp.Unbekannt);
        zuordnenLeiste.Controls.AddRange(new Control[] { lblZ, bBT, bWS, bWeg, bAlle });
        k3inhalt.Controls.Add(zuordnenLeiste, 0, 1);

        grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, Margin = new Padding(1, 0, 1, 1)
        };
        Design.TabelleGestalten(grid);
        grid.Columns.Add("paket", "PAKET"); grid.Columns[0].FillWeight = 20;
        grid.Columns.Add("ziel", "GEHÖRT ZU"); grid.Columns[1].FillWeight = 22;
        grid.Columns.Add("herkunft", "ORDNER IN DER QUELLE"); grid.Columns[2].FillWeight = 40;
        grid.Columns.Add("status", "STATUS"); grid.Columns[3].FillWeight = 26;
        grid.Columns[2].DefaultCellStyle.ForeColor = Design.Grau;
        grid.Columns[0].DefaultCellStyle.Font = Design.Schrift(9.5f, FontStyle.Bold);
        grid.CellPainting += ZelleZeichnen;
        grid.CellToolTipTextNeeded += (s, e) =>
        {
            if (e.RowIndex < 0) return;
            var p = grid.Rows[e.RowIndex].Tag as Paket;
            if (p == null) return;
            if (e.ColumnIndex == 2) e.ToolTipText = p.Herkunft;
            if (e.ColumnIndex == 3 && !string.IsNullOrEmpty(p.Status)) e.ToolTipText = p.Status;
            if (e.ColumnIndex == 1) e.ToolTipText = p.Grund == "Inhalt" ? "Am Inhalt des Pakets erkannt" : p.Grund == "Ordnername" ? "Am Ordnernamen erkannt" : (p.Grund == "manuell" || p.Grund == "gemerkt") ? "Von Hand zugeordnet" : "Nicht erkannt – bitte zuordnen";
        };
        var menue = new ContextMenuStrip();
        menue.Items.Add("Zu TruckCom ToyotaBT", null, (s, e) => MarkierteZuordnen(PaketTyp.ToyotaBT));
        menue.Items.Add("Zu TruckCom Warehouse Service", null, (s, e) => MarkierteZuordnen(PaketTyp.WarehouseService));
        menue.Items.Add("Zuordnung aufheben", null, (s, e) => MarkierteZuordnen(PaketTyp.Unbekannt));
        grid.ContextMenuStrip = menue;
        grid.CellMouseDown += (s, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && !grid.Rows[e.RowIndex].Selected)
            { grid.ClearSelection(); grid.Rows[e.RowIndex].Selected = true; }
        };
        k3inhalt.Controls.Add(grid, 0, 2);
        k3.Controls.Add(k3inhalt);
        inhalt.Controls.Add(k3, 0, 3);

        Controls.Add(inhalt);
        Controls.Add(fuss);
        Controls.Add(updateLeiste);
        Controls.Add(kopf);

        KachelnAktualisieren();
        ZiehenEinrichten(this);
    }

    Control KopfZeile(int nr, string titel, string untertitel)
    {
        var t = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2, RowCount = 2, BackColor = Color.White, Margin = new Padding(0, 0, 0, 6) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var s = Design.Schritt(nr);
        t.Controls.Add(s, 0, 0); t.SetRowSpan(s, 2);
        var tt = Design.Titel(titel); tt.Margin = new Padding(0, 0, 0, 0);
        var ut = Design.Untertitel(untertitel); ut.Margin = new Padding(0, 0, 0, 2);
        t.Controls.Add(tt, 1, 0); t.Controls.Add(ut, 1, 1);
        return t;
    }

    void ZielZeile(TableLayoutPanel t, int zeile, string text, Color farbe, TextBox box, Button oeffnen)
    {
        var lbl = new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 10, 3), Font = Design.Schrift(9.5f, FontStyle.Bold), ForeColor = farbe };
        var feld = Design.Feld(box);
        box.Leave += (s, e) => EinstellungenUebernehmen();
        var waehlen = Design.Knopf("Ändern…");
        waehlen.Click += (s, e) =>
        {
            using (var d = new FolderBrowserDialog { Description = "Zielordner für TruckCom " + text, ShowNewFolderButton = true })
            {
                if (Directory.Exists(box.Text)) d.SelectedPath = box.Text;
                if (d.ShowDialog(this) == DialogResult.OK) { box.Text = d.SelectedPath; EinstellungenUebernehmen(); }
            }
        };
        t.Controls.Add(lbl, 0, zeile); t.Controls.Add(feld, 1, zeile); t.Controls.Add(waehlen, 2, zeile); t.Controls.Add(oeffnen, 3, zeile);
    }

    void ZipWaehlen()
    {
        if (beschaeftigt) return;
        using (var d = new OpenFileDialog { Filter = "ZIP-Dateien (*.zip)|*.zip|Alle Dateien|*.*", Title = "TruckCom-Download wählen" })
        {
            try { if (File.Exists(einst.LetzteQuelle)) d.InitialDirectory = Path.GetDirectoryName(einst.LetzteQuelle); } catch { }
            if (d.ShowDialog(this) == DialogResult.OK) QuelleLaden(d.FileName);
        }
    }

    // Ziehen & Ablegen überall im Fenster
    void ZiehenEinrichten(Control c)
    {
        c.AllowDrop = true;
        c.DragEnter += (s, e) =>
        {
            if (!beschaeftigt && e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.Copy; ablage.Aktiv = true; ablage.Invalidate(); }
        };
        c.DragLeave += (s, e) => { ablage.Aktiv = false; ablage.Invalidate(); };
        c.DragDrop += (s, e) =>
        {
            ablage.Aktiv = false; ablage.Invalidate();
            var f = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (f != null && f.Length > 0) QuelleLaden(f[0]);
        };
        foreach (Control k in c.Controls) ZiehenEinrichten(k);
    }

    static string GroesseText(long b)
    {
        if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("0.0") + " GB";
        if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("0") + " MB";
        return (b / 1024.0).ToString("0") + " KB";
    }

    void KachelnAktualisieren()
    {
        if (pakete.Count == 0)
        {
            kGesamt.Setzen("–", "Pakete"); kBT.Setzen("–", ""); kWS.Setzen("–", ""); kUnbekannt.Setzen("–", "");
            kUnbekannt.Farbe = Design.Grau; kUnbekannt.Invalidate();
            return;
        }
        int bt = pakete.Count(p => p.Typ == PaketTyp.ToyotaBT);
        int ws = pakete.Count(p => p.Typ == PaketTyp.WarehouseService);
        int un = pakete.Count(p => p.Typ == PaketTyp.Unbekannt);
        int eind = pakete.Select(p => p.Name.ToLowerInvariant()).Distinct().Count();
        int btE = pakete.Where(p => p.Typ == PaketTyp.ToyotaBT).Select(p => p.Name.ToLowerInvariant()).Distinct().Count();
        int wsE = pakete.Where(p => p.Typ == PaketTyp.WarehouseService).Select(p => p.Name.ToLowerInvariant()).Distinct().Count();
        kGesamt.Setzen(pakete.Count.ToString(), "Pakete, " + eind + " verschiedene");
        kBT.Setzen(btE.ToString(), "verschiedene" + (bt > btE ? " (" + bt + " insgesamt)" : ""));
        kWS.Setzen(wsE.ToString(), "verschiedene" + (ws > wsE ? " (" + ws + " insgesamt)" : ""));
        kUnbekannt.Setzen(un.ToString(), un > 0 ? "bitte zuordnen" : "alles zugeordnet");
        kUnbekannt.Farbe = un > 0 ? Design.Orange : Design.Gruen; kUnbekannt.Invalidate();
    }

    // Farbige Etiketten für "Gehört zu" und "Status"
    void ZelleZeichnen(object sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || (e.ColumnIndex != 1 && e.ColumnIndex != 3)) return;
        var p = grid.Rows[e.RowIndex].Tag as Paket;
        if (p == null) return;
        bool markiert = (e.State & DataGridViewElementStates.Selected) != 0;
        using (var hg = new SolidBrush(markiert ? e.CellStyle.SelectionBackColor : e.CellStyle.BackColor))
            e.Graphics.FillRectangle(hg, e.CellBounds);
        using (var linie = new Pen(grid.GridColor))
            e.Graphics.DrawLine(linie, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
        using (var f = Design.Schrift(8.75f, FontStyle.Bold))
        {
            if (e.ColumnIndex == 1)
            {
                string t; Color vorne, hinten;
                if (p.Typ == PaketTyp.ToyotaBT) { t = "ToyotaBT"; vorne = Design.Rot; hinten = Design.RotHell; }
                else if (p.Typ == PaketTyp.WarehouseService) { t = "Warehouse Service"; vorne = Design.Blau; hinten = Design.BlauHell; }
                else { t = "nicht zugeordnet"; vorne = Design.Orange; hinten = Design.OrangeHell; }
                if (p.Typ != PaketTyp.Unbekannt && (p.Grund == "manuell" || p.Grund == "gemerkt")) t += "  ✋";
                Design.Pille(e.Graphics, e.CellBounds, t, vorne, hinten, f);
            }
            else
            {
                string st = p.Status ?? "";
                if (st.Length > 0)
                {
                    Color vorne = Design.Grau, hinten = Design.GrauHell;
                    if (st == "kopiert" || st == "ersetzt") { vorne = Design.Gruen; hinten = Design.GruenHell; }
                    else if (st.StartsWith("Achtung") || st.StartsWith("KONFLIKT") || st.StartsWith("Fehler") || st.Contains("nicht ersetzt") || st.StartsWith("kein Zielordner") || st.StartsWith("nicht kopiert"))
                    { vorne = Design.Orange; hinten = Design.OrangeHell; }
                    Design.Pille(e.Graphics, e.CellBounds, KurzStatus(st), vorne, hinten, f);
                }
            }
        }
        e.Handled = true;
    }

    static string KurzStatus(string s)
    {
        if (s.StartsWith("doppelt")) return "doppelt (1× kopiert)";
        if (s.StartsWith("KONFLIKT")) return "Konflikt: anderer Inhalt";
        if (s.StartsWith("im Ziel mit anderem")) return "im Ziel abweichend";
        if (s.StartsWith("Achtung")) return "Achtung: Ordner passt nicht";
        if (s.StartsWith("nicht kopiert")) return "nicht kopiert";
        return s;
    }

    void EinstellungenUebernehmen()
    {
        einst.ZielBT = txtBT.Text.Trim();
        einst.ZielWS = txtWS.Text.Trim();
        einst.Unterordner = chkUnterordner.Checked;
        einst.Ersetzen = chkErsetzen.Checked;
        einst.Speichern();
    }

    // ---------------- Einlesen ----------------

    void QuelleLaden(string pfad) { QuelleLaden(pfad, null); }

    void QuelleLaden(string pfad, Action danach)
    {
        if (beschaeftigt) return;
        txtQuelle.Text = pfad;
        einst.LetzteQuelle = pfad; einst.Speichern();
        grid.Rows.Clear(); pakete.Clear();
        btnSortieren.Enabled = false;
        lblZusammenfassung.Text = "Lese ein…";
        KachelnAktualisieren();
        zuordnenLeiste.Visible = false;
        SetzeBeschaeftigt(true, 0);

        var t = new Thread(() =>
        {
            List<Paket> ergebnis = null; Exception fehler = null;
            DateTime letzte = DateTime.MinValue, letzteDetail = DateTime.MinValue;
            try
            {
                ergebnis = Sortierer.Einlesen(pfad, (nr, gesamt, name) =>
                {
                    if ((DateTime.Now - letzte).TotalMilliseconds < 150 && nr != gesamt) return;
                    letzte = DateTime.Now;
                    BeginInvoke((Action)(() =>
                    {
                        lblStatus.Text = "Lese Paket " + nr + " von " + gesamt + "…  " + name;
                        lblDetail.Text = "";
                        if (gesamt > 0) { fortschritt.Visible = true; fortschritt.Maximum = gesamt; fortschritt.Value = Math.Min(nr, gesamt); }
                    }));
                }, text =>
                {
                    if ((DateTime.Now - letzteDetail).TotalMilliseconds < 200) return;
                    letzteDetail = DateTime.Now;
                    BeginInvoke((Action)(() => { if (!Sortierer.Abbrechen) lblDetail.Text = text; }));
                });
            }
            catch (Exception ex) { fehler = ex; }
            BeginInvoke((Action)(() =>
            {
                SetzeBeschaeftigt(false, 0);
                lblDetail.Text = "";
                if (fehler is OperationCanceledException)
                {
                    if (autoLaeuft) AutoFertig(pfad);
                    Sortierer.Schliessen();
                    lblZusammenfassung.Text = "Einlesen abgebrochen.";
                    lblStatus.Text = "";
                    return;
                }
                if (fehler != null)
                {
                    lblZusammenfassung.Text = "Datei konnte nicht gelesen werden.";
                    lblStatus.Text = "";
                    if (autoLaeuft) { Melden("Download konnte nicht gelesen werden", Path.GetFileName(pfad) + ": " + fehler.Message, ToolTipIcon.Warning); AutoFertig(pfad); }
                    else MessageBox.Show(this, "Die Datei konnte nicht gelesen werden:\n" + fehler.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                pakete = ergebnis;
                Sortierer.RegelnAnwenden(pakete, einst.Regeln);
                ToyotaListe.GesehenMerken(pakete.Select(p => p.Name));   // gilt als heruntergeladen, auch wenn TruckCom die ZIP später wegräumt
                ListeAnzeigen();
                if (danach != null) danach();
            }));
        });
        t.IsBackground = true;
        t.Start();
    }

    void ListeAnzeigen()
    {
        grid.SuspendLayout();
        grid.Rows.Clear();
        foreach (var p in pakete)
        {
            int i = grid.Rows.Add(p.Name, p.TypText + (p.Grund == "manuell" || p.Grund == "gemerkt" ? "  (von Hand)" : ""), p.Herkunft, p.Status);
            grid.Rows[i].Tag = p;
            Faerben(grid.Rows[i], p);
        }
        grid.ResumeLayout();

        zuordnenLeiste.Visible = pakete.Count > 0;
        KachelnAktualisieren();
        int bt = pakete.Count(p => p.Typ == PaketTyp.ToyotaBT);
        int ws = pakete.Count(p => p.Typ == PaketTyp.WarehouseService);
        int un = pakete.Count(p => p.Typ == PaketTyp.Unbekannt);
        int btEind = pakete.Where(p => p.Typ == PaketTyp.ToyotaBT).Select(p => p.Name.ToLowerInvariant()).Distinct().Count();
        int wsEind = pakete.Where(p => p.Typ == PaketTyp.WarehouseService).Select(p => p.Name.ToLowerInvariant()).Distinct().Count();

        if (pakete.Count == 0)
        {
            lblZusammenfassung.Text = "In dieser Quelle wurden keine ZIP-Pakete gefunden.";
            lblStatus.Text = "";
            return;
        }
        lblZusammenfassung.Text = un > 0
            ? un + " Pakete konnten nicht automatisch zugeordnet werden – markieren und oben zuordnen."
            : "Alle Pakete sind zugeordnet. Doppelte werden nur einmal kopiert.";
        if (!beschaeftigt) lblStatus.Text = "Bereit zum Kopieren: " + (btEind + wsEind) + " Pakete.";
        btnSortieren.Enabled = bt + ws > 0;
    }

    void AlleUnbekanntenMarkieren()
    {
        grid.ClearSelection();
        foreach (DataGridViewRow r in grid.Rows)
        {
            var p = r.Tag as Paket;
            if (p != null && p.Typ == PaketTyp.Unbekannt) r.Selected = true;
        }
        var erste = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Selected);
        if (erste != null) grid.FirstDisplayedScrollingRowIndex = erste.Index;
    }

    // Ordnet die markierten Pakete zu und merkt sich das je Ordner.
    void MarkierteZuordnen(PaketTyp typ)
    {
        if (beschaeftigt) return;
        var markiert = grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag as Paket).Where(p => p != null).ToList();
        if (markiert.Count == 0)
        {
            MessageBox.Show(this, "Bitte zuerst Pakete in der Liste markieren (mit Strg oder Umschalt mehrere).", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var amInhaltErkannt = markiert.Where(p => p.Grund == "Inhalt").ToList();
        if (amInhaltErkannt.Count > 0 && typ != PaketTyp.Unbekannt)
        {
            if (MessageBox.Show(this, amInhaltErkannt.Count + " der markierten Pakete wurden am Inhalt eindeutig erkannt.\n\nTrotzdem umsortieren?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                markiert = markiert.Where(p => p.Grund != "Inhalt").ToList();
        }
        foreach (var ordner in markiert.Select(p => p.Herkunft ?? "").Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (typ == PaketTyp.Unbekannt) einst.Regeln.Remove(ordner);
            else einst.Regeln[ordner] = typ;
        }
        einst.Speichern();
        foreach (var p in markiert)
        {
            if (typ == PaketTyp.Unbekannt) { if (p.Grund != "Inhalt") { p.Typ = PaketTyp.Unbekannt; p.Grund = "nicht erkannt"; } }
            else { p.Typ = typ; p.Grund = "manuell"; }
            if ((p.Status ?? "").StartsWith("nicht kopiert")) p.Status = "";
        }
        // Andere Pakete aus denselben Ordnern gleich mitziehen
        Sortierer.RegelnAnwenden(pakete, einst.Regeln);
        int erste = grid.FirstDisplayedScrollingRowIndex;
        ListeAnzeigen();
        if (erste >= 0 && erste < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = erste;
        lblStatus.Text = markiert.Count + " Pakete zugeordnet. Jetzt „Sortieren und kopieren“ klicken.";
    }

    void Faerben(DataGridViewRow r, Paket p)
    {
        // Etiketten werden in ZelleZeichnen gemalt
    }

    // ---------------- Kopieren ----------------

    void Kopieren() { Kopieren(null); }

    void Kopieren(Action<KopierErgebnis> danach)
    {
        if (beschaeftigt || pakete.Count == 0) { if (danach != null) danach(null); return; }
        EinstellungenUebernehmen();
        string zielFehler = null;
        if (string.IsNullOrWhiteSpace(einst.ZielBT) || string.IsNullOrWhiteSpace(einst.ZielWS))
            zielFehler = "Bitte beide Zielordner angeben.";
        else if (string.Equals(Path.GetFullPath(einst.ZielBT).TrimEnd('\\'), Path.GetFullPath(einst.ZielWS).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            zielFehler = "ToyotaBT und Warehouse Service haben denselben Zielordner. Bitte zwei verschiedene Ordner wählen.";
        if (zielFehler != null)
        {
            if (danach != null) { Melden("Nicht kopiert", zielFehler, ToolTipIcon.Warning); danach(null); }
            else MessageBox.Show(this, zielFehler, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        foreach (var p in pakete) if (!(p.Status ?? "").StartsWith("Achtung")) p.Status = "";
        SetzeBeschaeftigt(true, pakete.Count);
        string zielBT = einst.ZielBT, zielWS = einst.ZielWS;
        bool unter = einst.Unterordner, ersetzen = einst.Ersetzen;
        var liste = pakete;

        var t = new Thread(() =>
        {
            KopierErgebnis erg = null; Exception fehler = null;
            try
            {
                erg = Sortierer.Kopieren(liste, zielBT, zielWS, unter, ersetzen, (i, p) =>
                {
                    if (i % 5 == 0 || i == liste.Count)
                        BeginInvoke((Action)(() => { fortschritt.Value = Math.Min(i, fortschritt.Maximum); lblStatus.Text = "Kopiere " + i + " / " + liste.Count; }));
                });
            }
            catch (Exception ex) { fehler = ex; }
            BeginInvoke((Action)(() =>
            {
                SetzeBeschaeftigt(false, 0);
                ListeAnzeigen();
                if (fehler != null)
                {
                    if (danach != null) { Melden("Fehler beim Kopieren", fehler.Message, ToolTipIcon.Error); danach(null); }
                    else MessageBox.Show(this, "Fehler beim Kopieren:\n" + fehler.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                string msg = "Fertig.\n\n" +
                    "Neu kopiert: " + erg.Kopiert + "\n" +
                    (erg.Ersetzt > 0 ? "Ersetzt: " + erg.Ersetzt + "\n" : "") +
                    "Schon im Zielordner: " + erg.Vorhanden + "\n" +
                    (erg.Doppelt > 0 ? "Doppelt in der Quelle (nur 1x kopiert): " + erg.Doppelt + "\n" : "") +
                    (erg.Konflikt > 0 ? "\nACHTUNG – gleicher Name, anderer Inhalt (nicht kopiert): " + erg.Konflikt + "\n" : "") +
                    (erg.Uebersprungen > 0 ? "Nicht zuordenbar / übersprungen: " + erg.Uebersprungen + "\n" : "") +
                    (erg.Fehler > 0 ? "Fehler: " + erg.Fehler + "\n" : "");
                lblStatus.Text = "Fertig: " + erg.Kopiert + " kopiert, " + erg.Vorhanden + " schon vorhanden" + (erg.Konflikt + erg.Fehler > 0 ? ", " + (erg.Konflikt + erg.Fehler) + " Probleme (siehe Liste)" : "");
                if (danach != null) danach(erg);
                else MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, erg.Konflikt + erg.Fehler > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }));
        });
        t.IsBackground = true;
        t.Start();
    }

    void SetzeBeschaeftigt(bool an, int max)
    {
        beschaeftigt = an;
        UseWaitCursor = an;
        btnQuelleZip.Enabled = btnQuelleOrdner.Enabled = !an;
        btnSortieren.Enabled = !an && pakete.Any(p => p.Typ != PaketTyp.Unbekannt);
        fortschritt.Visible = an && max > 0;
        btnAbbrechen.Visible = an; btnAbbrechen.Enabled = true;
        if (!an) lblDetail.Text = "";
        if (!an && autoWarteschlange.Count > 0) BeginInvoke((Action)AutoWeiter);
        if (!an && !Visible && updateInfo != null && !updateInstalliert && autoWarteschlange.Count == 0 && erwartet.Count == 0 && !autoLaeuft)
            BeginInvoke((Action)UpdateStarten);
        if (max > 0) { fortschritt.Maximum = max; fortschritt.Value = 0; }
    }

    void OrdnerOeffnen(string pfad)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(pfad)) return;
            Directory.CreateDirectory(pfad);
            Process.Start("explorer.exe", "\"" + pfad + "\"");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
    }

    // ---------------- Update ----------------

    void UpdateImHintergrund()
    {
        letzteUpdatePruefung = DateTime.Now;
        bool admin = einst.Adminkanal;
        var t = new Thread(() =>
        {
            var info = Updater.Pruefen(admin);
            if (info == null) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    updateInfo = info;
                    // Automatisch: Wenn gerade nichts geladen/kopiert wird, sofort still aktualisieren und neu starten.
                    if (!beschaeftigt && (pakete.Count == 0 || !Visible) && !autoLaeuft)
                    {
                        updateLeiste.Visible = true;
                        UpdateStarten();
                        return;
                    }
                    // Sonst nicht mitten in der Arbeit stören: Hinweis zeigen, beim Schließen wird automatisch installiert.
                    updateText.Text = "Neue Version " + info.Version + " verfügbar" + (string.IsNullOrEmpty(info.Text) ? "" : ": " + info.Text) + "  –  wird automatisch installiert, sobald du das Fenster schließt.";
                    updateLeiste.Visible = true;
                }));
            }
            catch { }
        });
        t.IsBackground = true;
        t.Start();
    }

    void UpdateStarten()
    {
        if (updateInfo == null || beschaeftigt) return;
        updateKnopf.Enabled = false; updateText.Text = "Installiere Update auf Version " + updateInfo.Version + "…";
        var info = updateInfo;
        bool sichtbar = Visible;
        var t = new Thread(() =>
        {
            Exception fehler = null;
            try { Updater.Installieren(info, true, sichtbar ? "" : "--hintergrund"); updateInstalliert = true; } catch (Exception ex) { fehler = ex; }
            BeginInvoke((Action)(() =>
            {
                if (fehler == null) { EinstellungenUebernehmen(); if (tray != null) tray.Visible = false; Environment.Exit(0); }
                updateKnopf.Enabled = true;
                updateText.Text = "Update fehlgeschlagen: " + fehler.Message;
            }));
        });
        t.IsBackground = true;
        t.Start();
    }

    // ---------------- Hintergrund: Infobereich, Überwachung, Automatik ----------------

    protected override void SetVisibleCore(bool value)
    {
        // Beim Start mit --hintergrund kein Fenster zeigen
        if (startVersteckt && !IsHandleCreated) { CreateHandle(); value = false; }
        base.SetVisibleCore(value);
    }

    void TrayEinrichten()
    {
        tray = new NotifyIcon { Icon = Icon, Text = App.DisplayName, Visible = true };
        var m = new ContextMenuStrip();
        m.Items.Add("Öffnen", null, (s, e) => Anzeigen());
        trayUeberwachen = new ToolStripMenuItem("Downloads-Ordner überwachen") { Checked = einst.Ueberwachen, CheckOnClick = true };
        trayUeberwachen.CheckedChanged += (s, e) => { if (chkUeberwachen.Checked != trayUeberwachen.Checked) chkUeberwachen.Checked = trayUeberwachen.Checked; };
        m.Items.Add(trayUeberwachen);
        m.Items.Add("Downloads-Ordner öffnen", null, (s, e) => OrdnerOeffnen(DownloadWaechter.DownloadsOrdner()));
        trayStopp = new ToolStripMenuItem("Toyota-Downloads stoppen") { Visible = false };
        trayStopp.Click += (s, e) => DownloadsStoppen();
        m.Items.Add(trayStopp);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Beenden", null, (s, e) => { beenden = true; Close(); });
        tray.ContextMenuStrip = m;
        tray.DoubleClick += (s, e) => Anzeigen();
        tray.BalloonTipClicked += (s, e) =>
        {
            Anzeigen();
            if (anmeldungNoetig) { anmeldungNoetig = false; ToyotaPruefen(true, true); }
            else if (vieleFehlende != null) VieleFehlendeAnbieten();
        };
    }

    DateTime letzteUpdatePruefung = DateTime.MinValue;

    void Anzeigen()
    {
        if ((DateTime.Now - letzteUpdatePruefung).TotalMinutes > 10) UpdateImHintergrund();
        startVersteckt = false;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }

    void EinzelinstanzEmpfangen()
    {
        System.Threading.EventWaitHandle ev;
        try { ev = Einzelinstanz.Erstellen(); } catch { return; }
        var t = new Thread(() =>
        {
            while (true)
            {
                try { ev.WaitOne(); BeginInvoke((Action)Anzeigen); } catch { return; }
            }
        });
        t.IsBackground = true; t.Start();
    }

    void Melden(string titel, string text, ToolTipIcon art)
    {
        try { if (tray != null) tray.ShowBalloonTip(10000, titel, text, art); } catch { }
    }

    void UeberwachungAnwenden(bool vomBenutzer)
    {
        if (trayUeberwachen != null && trayUeberwachen.Checked != einst.Ueberwachen) trayUeberwachen.Checked = einst.Ueberwachen;
        if (einst.Ueberwachen)
        {
            string ordner = DownloadWaechter.DownloadsOrdner();
            waechter.Start(ordner);
            if (IstInstalliert()) Installer.Autostart(true);
            lblStatus.Text = waechter.Aktiv ? "Bereit. Neue Downloads werden automatisch sortiert." : "Downloads-Ordner nicht gefunden: " + ordner;
            if (vomBenutzer) Melden("Überwachung aktiv", "Neue TruckCom-Downloads in „" + ordner + "“ werden automatisch sortiert.", ToolTipIcon.Info);
        }
        else
        {
            waechter.Stop();
            if (IstInstalliert()) Installer.Autostart(false);
            if (!beschaeftigt) lblStatus.Text = "Bereit.";
        }
    }

    void AutoNeueZip(string pfad)
    {
        if (!einst.Ueberwachen) return;
        if (Verarbeitet.Schon(pfad) || autoWarteschlange.Contains(pfad, StringComparer.OrdinalIgnoreCase)) return;
        autoWarteschlange.Enqueue(pfad);
        AutoWeiter();
    }

    void AutoWeiter()
    {
        if (beschaeftigt || autoLaeuft || autoWarteschlange.Count == 0) return;
        string pfad = autoWarteschlange.Dequeue();
        autoLaeuft = true;
        lblStatus.Text = "Neuer Download erkannt: " + Path.GetFileName(pfad);
        var t = new Thread(() =>
        {
            bool paketeDrin = DownloadWaechter.EnthaeltPakete(pfad) || erwartet.ContainsKey(ToyotaListe.OhneZaehler(Path.GetFileName(pfad)));
            BeginInvoke((Action)(() =>
            {
                if (!paketeDrin) { Verarbeitet.Merken(pfad); autoLaeuft = false; lblStatus.Text = "Bereit. Neue Downloads werden automatisch sortiert."; AutoWeiter(); return; }
                if (beschaeftigt) { autoWarteschlange.Enqueue(pfad); autoLaeuft = false; return; } // läuft gerade etwas anderes -> danach
                SpEintrag erw = null;
                string kurz = ToyotaListe.OhneZaehler(Path.GetFileName(pfad)).ToLowerInvariant();
                bool ausToyota = erwartet.TryGetValue(kurz, out erw);
                if (!ausToyota) Melden("Neuer TruckCom-Download", Path.GetFileName(pfad) + " wird sortiert…", ToolTipIcon.Info);
                QuelleLaden(pfad, () =>
                {
                    if (ausToyota)
                    {
                        if (pakete.Count == 0) { try { pakete.Add(Sortierer.DateiAlsPaket(pfad, erw.Ordner)); } catch { } }
                        // Einzelpaket von der Toyota-Seite: Toyota-Ordnerpfad als Herkunft (für Erkennung und gemerkte Zuordnungen)
                        foreach (var p in pakete.Where(p => string.IsNullOrEmpty(p.Herkunft)))
                        {
                            p.Herkunft = erw.Ordner;
                            if (p.Typ == PaketTyp.Unbekannt)
                            {
                                p.Typ = Sortierer.AusOrdnername(erw.Ordner);
                                if (p.Typ != PaketTyp.Unbekannt) p.Grund = "Ordnername";
                            }
                        }
                        Sortierer.RegelnAnwenden(pakete, einst.Regeln);
                        ListeAnzeigen();
                        ToyotaListe.AlsGeladenMerken(erw);
                    }
                    int un = pakete.Count(p => p.Typ == PaketTyp.Unbekannt);
                    if (!pakete.Any(p => p.Typ != PaketTyp.Unbekannt))
                    {
                        if (ausToyota) { batchUnbekannt += un; ErwartetErledigt(kurz); AutoFertig(pfad); return; }
                        Melden("Keine TruckCom-Pakete zugeordnet", Path.GetFileName(pfad) + ": " + un + " Pakete müssen von Hand zugeordnet werden.", ToolTipIcon.Warning);
                        AutoFertig(pfad);
                        return;
                    }
                    Kopieren(erg =>
                    {
                        if (ausToyota)
                        {
                            if (erg != null) { batchKopiert += erg.Kopiert + erg.Ersetzt; batchProbleme += erg.Konflikt + erg.Fehler; }
                            batchUnbekannt += un;
                            ErwartetErledigt(kurz);
                        }
                        else if (erg != null)
                        {
                            int bt = pakete.Count(p => p.Typ == PaketTyp.ToyotaBT && (p.Status == "kopiert" || p.Status == "ersetzt"));
                            int ws = pakete.Count(p => p.Typ == PaketTyp.WarehouseService && (p.Status == "kopiert" || p.Status == "ersetzt"));
                            string text = erg.Kopiert + erg.Ersetzt == 0
                                ? "Keine neuen Pakete – alle " + erg.Vorhanden + " waren schon vorhanden."
                                : (erg.Kopiert + erg.Ersetzt) + " neue Pakete kopiert (ToyotaBT " + bt + ", Warehouse " + ws + ").";
                            if (un > 0) text += "\n" + un + " Pakete nicht zugeordnet – zum Zuordnen hier klicken.";
                            if (erg.Konflikt + erg.Fehler > 0) text += "\n" + (erg.Konflikt + erg.Fehler) + " Probleme – zum Ansehen hier klicken.";
                            Melden("TruckCom-Pakete sortiert", text, un + erg.Konflikt + erg.Fehler > 0 ? ToolTipIcon.Warning : ToolTipIcon.Info);
                        }
                        AutoFertig(pfad);
                    });
                });
            }));
        });
        t.IsBackground = true; t.Start();
    }

    static bool IstInstalliert()
    {
        try { return string.Equals(Path.GetFullPath(App.CurrentExe), Path.GetFullPath(App.InstalledExe), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    void AutoFertig(string pfad)
    {
        try { Verarbeitet.Merken(pfad); } catch { }
        autoLaeuft = false;
        if (autoWarteschlange.Count > 0) BeginInvoke((Action)AutoWeiter);
    }

    // ---------------- Toyota-SharePoint: tägliche Prüfung und automatische Downloads ----------------

    Label lblToyota;
    Button btnToyotaPruefen;
    bool toyotaLaeuft, anmeldungNoetig;
    System.Windows.Forms.Timer toyotaTimer, dlTimer;
    readonly Queue<SpEintrag> dlWarteschlange = new Queue<SpEintrag>();
    readonly Dictionary<string, SpEintrag> erwartet = new Dictionary<string, SpEintrag>(StringComparer.OrdinalIgnoreCase);
    int batchGesamt, batchKopiert, batchUnbekannt, batchProbleme;
    const int MaxEinzelDownloads = 10;
    List<SpEintrag> vieleFehlende;
    Button btnDownloadsStoppen;
    ToolStripMenuItem trayStopp;

    void DownloadsStoppen()
    {
        int offen = dlWarteschlange.Count;
        dlWarteschlange.Clear();
        erwartet.Clear();
        dlTimer.Stop();
        btnDownloadsStoppen.Visible = false;
        if (trayStopp != null) trayStopp.Visible = false;
        einst.LetztePruefungText = "Downloads gestoppt"; einst.Speichern();
        ToyotaStatusZeigen();
        Melden("Toyota-Downloads gestoppt", offen + " weitere Downloads wurden nicht mehr gestartet.", ToolTipIcon.Info);
    }

    // Bei vielen fehlenden Paketen: je Fahrzeugbereich die Toyota-Ordneransicht öffnen (dort „Herunterladen“ = ein ZIP)
    void VieleFehlendeAnbieten()
    {
        var liste = vieleFehlende;
        if (liste == null || liste.Count == 0) return;
        Anzeigen();
        var gruppen = liste.GroupBy(ToyotaListe.Bereich).OrderByDescending(g => g.Count()).ToList();
        string text = string.Join("\n", gruppen.Take(12).Select(g => "  • " + g.Key + ":  " + g.Count() + " Pakete"));
        if (gruppen.Count > 12) text += "\n  … und " + (gruppen.Count - 12) + " weitere Bereiche";
        string beispiele = string.Join("\n", liste.Take(5).Select(f => "  " + f.Name));
        var antwort = MessageBox.Show(this,
            liste.Count + " Pakete von der Toyota-Seite wurden noch nie heruntergeladen:\n\n" + text +
            "\n\nz. B.:\n" + beispiele +
            "\n\n[Ja]  Die " + Math.Min(gruppen.Count, 12) + " Toyota-Ordner im Browser öffnen. Dort alles markieren (Kreis links neben „Name“) und oben auf „Herunterladen“ klicken – die Überwachung sortiert automatisch ein. (Bitte im WLAN.)" +
            "\n\n[Nein]  Alle " + liste.Count + " als „schon vorhanden“ merken und nicht mehr melden – z. B. wenn TruckCom sie schon hat. Danach meldet die Prüfung nur noch wirklich neue Pakete." +
            "\n\n[Abbrechen]  Nichts tun.",
            Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        vieleFehlende = null;
        if (antwort == DialogResult.No)
        {
            ToyotaListe.GesehenMerken(liste.Select(f => f.Name));
            einst.LetztePruefungText = liste.Count + " Pakete als vorhanden gemerkt"; einst.Speichern(); ToyotaStatusZeigen();
            return;
        }
        if (antwort != DialogResult.Yes) return;
        if (!waechter.Aktiv) waechter.Start(DownloadWaechter.DownloadsOrdner());
        foreach (var g in gruppen.Take(12))
        {
            try { Process.Start(ToyotaListe.OrdnerUrl(g.First())); } catch { }
            Thread.Sleep(400);
        }
    }
    DateTime batchLetzteAktivitaet;

    Control ToyotaLeisteBauen(ToolTip tipp)
    {
        var k = new Karte { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(18, 10, 18, 10) };
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, BackColor = Color.White };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var titel = new Label { Text = "Toyota-Seite", AutoSize = true, Font = Design.Schrift(10.5f, FontStyle.Bold), ForeColor = Design.Text, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 14, 6) };
        lblToyota = new Label { AutoSize = true, ForeColor = Design.Grau, Anchor = AnchorStyles.Left, Margin = new Padding(0, 7, 8, 6), Font = Design.Schrift(9.5f) };
        var chkAuto = new CheckBox { Text = "Täglich automatisch", AutoSize = true, Checked = einst.ToyotaAuto, Anchor = AnchorStyles.Right, Margin = new Padding(6, 6, 10, 3) };
        chkAuto.CheckedChanged += (s, e) => { einst.ToyotaAuto = chkAuto.Checked; einst.Speichern(); ToyotaStatusZeigen(); };
        tipp.SetToolTip(chkAuto, "Einmal am Tag die Toyota-Liste aktualisieren und neue Pakete (Toyota WH und BT WH, ohne AGV) automatisch herunterladen und einsortieren.");
        btnToyotaPruefen = Design.Knopf("Jetzt prüfen");
        btnToyotaPruefen.Anchor = AnchorStyles.Right;
        btnToyotaPruefen.Click += (s, e) => ToyotaPruefen(true, false);
        var btnEinrichten = Design.Knopf("Liste einrichten…", Design.Art.Leise);
        btnEinrichten.Anchor = AnchorStyles.Right;
        btnEinrichten.Click += (s, e) => ToyotaEinrichten();
        tipp.SetToolTip(btnEinrichten, "Die aus SharePoint exportierte Excel-Datei (mit Verbindung) auswählen.");
        btnDownloadsStoppen = Design.Knopf("Downloads stoppen");
        btnDownloadsStoppen.ForeColor = Design.Rot; btnDownloadsStoppen.Anchor = AnchorStyles.Right; btnDownloadsStoppen.Visible = false;
        btnDownloadsStoppen.Click += (s, e) => DownloadsStoppen();
        t.ColumnCount = 6;
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.Controls.Add(titel, 0, 0); t.Controls.Add(lblToyota, 1, 0); t.Controls.Add(chkAuto, 2, 0); t.Controls.Add(btnDownloadsStoppen, 3, 0); t.Controls.Add(btnToyotaPruefen, 4, 0); t.Controls.Add(btnEinrichten, 5, 0);
        k.Controls.Add(t);
        ToyotaStatusZeigen();
        return k;
    }

    void ToyotaStatusZeigen()
    {
        if (lblToyota == null) return;
        if (!ToyotaListe.Eingerichtet) { lblToyota.Text = "Noch nicht eingerichtet – „Liste einrichten…“ klicken."; lblToyota.ForeColor = Design.Orange; return; }
        lblToyota.ForeColor = Design.Grau;
        lblToyota.Text = einst.LetztePruefung == DateTime.MinValue
            ? "Eingerichtet, noch nicht geprüft."
            : "Zuletzt geprüft: " + (einst.LetztePruefung.Date == DateTime.Today ? "heute " : einst.LetztePruefung.ToString("dd.MM.yyyy ")) + einst.LetztePruefung.ToString("HH:mm")
              + (string.IsNullOrEmpty(einst.LetztePruefungText) ? "" : "  ·  " + einst.LetztePruefungText);
    }

    void ToyotaEinrichten()
    {
        using (var d = new OpenFileDialog { Filter = "Excel-Dateien (*.xlsx)|*.xlsx", Title = "Aus SharePoint exportierte Excel-Datei wählen" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                ToyotaListe.Einrichten(d.FileName);
                einst.LetztePruefung = DateTime.MinValue; einst.LetztePruefungText = ""; einst.Speichern();
                ToyotaStatusZeigen();
                if (MessageBox.Show(this, "Die Toyota-Liste ist eingerichtet.\n\nJetzt einmal prüfen, welche Pakete fehlen?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    ToyotaPruefen(true, false);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    void ToyotaTaeglich()
    {
        if (!einst.ToyotaAuto || !ToyotaListe.Eingerichtet || toyotaLaeuft) return;
        if (einst.LetztePruefung.Date >= DateTime.Today) return;
        if (beschaeftigt || autoLaeuft || erwartet.Count > 0) return;
        ToyotaPruefen(false, false);
    }

    void ToyotaPruefen(bool vomBenutzer, bool sichtbar)
    {
        if (toyotaLaeuft) return;
        if (!ToyotaListe.Eingerichtet) { if (vomBenutzer) ToyotaEinrichten(); return; }
        toyotaLaeuft = true;
        btnToyotaPruefen.Enabled = false;
        lblToyota.ForeColor = Design.Grau;
        lblToyota.Text = sichtbar ? "Excel ist geöffnet – bitte ggf. bei Toyota anmelden…" : "Prüfe Toyota-Liste über Excel…";
        string zielBT = einst.ZielBT, zielWS = einst.ZielWS;
        var t = new Thread(() =>
        {
            List<SpEintrag> fehlende = null; int gesamt = 0; Exception fehler = null;
            try
            {
                var liste = ToyotaListe.Aktualisieren(sichtbar, sichtbar ? 600 : 180);
                gesamt = liste.Count(ToyotaListe.ImBereich);
                fehlende = ToyotaListe.Fehlende(liste, zielBT, zielWS);
            }
            catch (Exception ex) { fehler = ex; }
            BeginInvoke((Action)(() =>
            {
                toyotaLaeuft = false;
                btnToyotaPruefen.Enabled = true;
                if (fehler != null)
                {
                    einst.LetztePruefungText = "Fehler: " + fehler.Message; einst.Speichern();
                    lblToyota.Text = "Prüfung fehlgeschlagen: " + fehler.Message; lblToyota.ForeColor = Design.Orange;
                    anmeldungNoetig = !sichtbar;
                    if (vomBenutzer && Visible)
                    {
                        if (!sichtbar && MessageBox.Show(this, "Die Toyota-Liste konnte nicht aktualisiert werden:\n" + fehler.Message + "\n\nExcel sichtbar öffnen, damit du dich bei Toyota anmelden kannst?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                        { anmeldungNoetig = false; ToyotaPruefen(true, true); }
                    }
                    else Melden("Toyota-Prüfung fehlgeschlagen", sichtbar ? fehler.Message : "Evtl. ist eine Anmeldung nötig – zum Wiederholen mit Anmeldung hier klicken.", ToolTipIcon.Warning);
                    return;
                }
                einst.LetztePruefung = DateTime.Now;
                einst.LetztePruefungText = fehlende.Count == 0 ? "alles aktuell (" + gesamt + " Pakete)" : fehlende.Count + " neue Pakete gefunden";
                einst.Speichern();
                ToyotaStatusZeigen();
                if (fehlende.Count == 0)
                {
                    if (vomBenutzer) Melden("Toyota-Seite geprüft", "Keine neuen Pakete – alles aktuell.", ToolTipIcon.Info);
                    return;
                }
                if (fehlende.Count > MaxEinzelDownloads)
                {
                    // Viele Pakete: nicht je Paket einen Browser-Tab, sondern die betroffenen Ordner zum Komplett-Download öffnen
                    vieleFehlende = fehlende;
                    einst.LetztePruefungText = fehlende.Count + " neue Pakete – bitte Ordner herunterladen"; einst.Speichern(); ToyotaStatusZeigen();
                    if (Visible) VieleFehlendeAnbieten();
                    else Melden("Viele neue Toyota-Pakete", fehlende.Count + " Pakete fehlen. Zum Herunterladen der Ordner hier klicken.", ToolTipIcon.Info);
                    return;
                }
                DownloadsStarten(fehlende);
            }));
        });
        t.IsBackground = true; t.Start();
    }

    void DownloadsStarten(List<SpEintrag> liste)
    {
        if (!waechter.Aktiv) waechter.Start(DownloadWaechter.DownloadsOrdner()); // Überwachung wird für die Downloads gebraucht
        foreach (var e in liste)
        {
            if (erwartet.ContainsKey(e.Name)) continue;
            dlWarteschlange.Enqueue(e);
            erwartet[e.Name] = e;
        }
        batchGesamt = erwartet.Count; batchKopiert = 0; batchUnbekannt = 0; batchProbleme = 0;
        batchLetzteAktivitaet = DateTime.Now;
        Melden("Neue Toyota-Pakete", liste.Count + " neue Pakete werden heruntergeladen und einsortiert…", ToolTipIcon.Info);
        lblToyota.Text = liste.Count + " neue Pakete werden heruntergeladen…";
        btnDownloadsStoppen.Visible = true;
        if (trayStopp != null) trayStopp.Visible = true;
        DownloadNaechster();
        dlTimer.Start();
    }

    // Öffnet alle paar Sekunden den nächsten Download-Link im Standardbrowser (dort ist die Toyota-Anmeldung).
    void DownloadNaechster()
    {
        if (dlWarteschlange.Count > 0)
        {
            var e = dlWarteschlange.Dequeue();
            try { Process.Start(e.Url + "?download=1"); } catch { }
            batchLetzteAktivitaet = DateTime.Now;
            lblToyota.Text = "Lade herunter: " + e.Name + "  (" + (batchGesamt - dlWarteschlange.Count) + " von " + batchGesamt + ")";
            return;
        }
        // Alle Links geöffnet: auf ausbleibende Downloads prüfen
        if (erwartet.Count > 0 && (DateTime.Now - batchLetzteAktivitaet).TotalMinutes > 15)
        {
            Melden("Toyota-Downloads unvollständig", erwartet.Count + " Downloads sind nicht angekommen. Bist du im Browser bei Toyota angemeldet? Sie werden bei der nächsten Prüfung erneut versucht.", ToolTipIcon.Warning);
            erwartet.Clear();
            BatchAbschliessen();
        }
        if (erwartet.Count == 0) dlTimer.Stop();
    }

    void ErwartetErledigt(string name)
    {
        var schluessel = erwartet.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
        if (schluessel != null) erwartet.Remove(schluessel);
        batchLetzteAktivitaet = DateTime.Now;
        if (erwartet.Count == 0 && dlWarteschlange.Count == 0) BatchAbschliessen();
        else lblToyota.Text = "Einsortiert: " + (batchGesamt - erwartet.Count) + " von " + batchGesamt;
    }

    void BatchAbschliessen()
    {
        dlTimer.Stop();
        btnDownloadsStoppen.Visible = false;
        if (trayStopp != null) trayStopp.Visible = false;
        string text = batchKopiert + " neue Pakete von der Toyota-Seite einsortiert.";
        if (batchUnbekannt > 0) text += "\n" + batchUnbekannt + " nicht zugeordnet – zum Zuordnen hier klicken.";
        if (batchProbleme > 0) text += "\n" + batchProbleme + " Probleme – zum Ansehen hier klicken.";
        Melden("Toyota-Pakete aktualisiert", text, batchUnbekannt + batchProbleme > 0 ? ToolTipIcon.Warning : ToolTipIcon.Info);
        einst.LetztePruefungText = batchKopiert + " neue Pakete einsortiert"; einst.Speichern();
        ToyotaStatusZeigen();
    }
}
