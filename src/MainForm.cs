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
    ProgressBar fortschritt;

    static readonly Color Rot = Color.FromArgb(200, 30, 45);

    public MainForm(string startQuelle)
    {
        Text = App.DisplayName + "  " + AppVersion.Text;
        try { Icon = Icon.ExtractAssociatedIcon(App.CurrentExe); } catch { }
        Font = new Font("Segoe UI", 9.5f);
        MinimumSize = new Size(860, 560);
        Size = new Size(1100, 720);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (s, e) =>
        {
            var f = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (f != null && f.Length > 0) QuelleLaden(f[0]);
        };

        Aufbauen();

        Shown += (s, e) =>
        {
            if (!string.IsNullOrEmpty(startQuelle)) QuelleLaden(startQuelle);
            UpdateImHintergrund();
        };
        FormClosing += (s, e) =>
        {
            if (beschaeftigt) { e.Cancel = MessageBox.Show("Es wird gerade kopiert. Trotzdem beenden?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes; }
            EinstellungenUebernehmen();
            if (!e.Cancel) Sortierer.Schliessen();
            if (!e.Cancel && updateInfo != null && !updateInstalliert)
            {
                // Still installieren, ohne Neustart
                try { Updater.Installieren(updateInfo, false); updateInstalliert = true; } catch { }
            }
        };
    }

    bool updateInstalliert;

    void Aufbauen()
    {
        var haupt = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(10) };
        haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        haupt.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        haupt.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(haupt);

        // Update-Hinweis
        updateLeiste = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Color.FromArgb(255, 243, 205), Visible = false, Margin = new Padding(0, 0, 0, 8) };
        updateText = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
        updateKnopf = new Button { Text = "Jetzt aktualisieren", Dock = DockStyle.Right, Width = 160 };
        updateKnopf.Click += (s, e) => UpdateStarten();
        updateLeiste.Controls.Add(updateText); updateLeiste.Controls.Add(updateKnopf);
        haupt.Controls.Add(updateLeiste, 0, 0);
        updateLeiste.Dock = DockStyle.Fill;

        // 1. Quelle
        var grpQuelle = Gruppe("1.  Heruntergeladene ZIP-Datei (oder entpackten Ordner) wählen – oder einfach ins Fenster ziehen");
        var tq = Zeile(3);
        txtQuelle = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Text = "" };
        btnQuelleZip = new Button { Text = "ZIP-Datei wählen…", AutoSize = true };
        btnQuelleOrdner = new Button { Text = "Ordner wählen…", AutoSize = true };
        btnQuelleZip.Click += (s, e) =>
        {
            using (var d = new OpenFileDialog { Filter = "ZIP-Dateien (*.zip)|*.zip|Alle Dateien|*.*", Title = "TruckCom-Download wählen" })
            {
                if (File.Exists(einst.LetzteQuelle)) d.InitialDirectory = Path.GetDirectoryName(einst.LetzteQuelle);
                if (d.ShowDialog(this) == DialogResult.OK) QuelleLaden(d.FileName);
            }
        };
        btnQuelleOrdner.Click += (s, e) =>
        {
            using (var d = new FolderBrowserDialog { Description = "Entpackten Ordner mit den Paketen wählen" })
                if (d.ShowDialog(this) == DialogResult.OK) QuelleLaden(d.SelectedPath);
        };
        tq.Controls.Add(txtQuelle, 0, 0); tq.Controls.Add(btnQuelleZip, 1, 0); tq.Controls.Add(btnQuelleOrdner, 2, 0);
        grpQuelle.Controls.Add(tq);
        haupt.Controls.Add(grpQuelle, 0, 1);

        // 2. Ziele
        var grpZiel = Gruppe("2.  Zielordner (werden gespeichert)");
        var tz = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4 };
        tz.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        tz.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tz.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        tz.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        txtBT = new TextBox { Dock = DockStyle.Fill, Text = einst.ZielBT };
        txtWS = new TextBox { Dock = DockStyle.Fill, Text = einst.ZielWS };
        btnOeffnenBT = new Button { Text = "Öffnen", AutoSize = true };
        btnOeffnenWS = new Button { Text = "Öffnen", AutoSize = true };
        btnOeffnenBT.Click += (s, e) => OrdnerOeffnen(txtBT.Text);
        btnOeffnenWS.Click += (s, e) => OrdnerOeffnen(txtWS.Text);
        ZielZeile(tz, 0, "TruckCom ToyotaBT:", txtBT, btnOeffnenBT);
        ZielZeile(tz, 1, "TruckCom Warehouse Service:", txtWS, btnOeffnenWS);
        var optionen = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        chkUnterordner = new CheckBox { Text = "Fahrzeug-Unterordner beibehalten (sonst alle ZIPs direkt in den Zielordner)", AutoSize = true, Checked = einst.Unterordner };
        chkErsetzen = new CheckBox { Text = "Abweichende Dateien im Ziel ersetzen", AutoSize = true, Checked = einst.Ersetzen };
        optionen.Controls.Add(chkUnterordner); optionen.Controls.Add(chkErsetzen);
        var zielBox = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        zielBox.Controls.Add(tz); zielBox.Controls.Add(optionen);
        grpZiel.Controls.Add(zielBox);
        haupt.Controls.Add(grpZiel, 0, 2);

        // Zusammenfassung
        lblZusammenfassung = new Label { AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 8, 3, 4), Text = "Noch keine Datei geladen." };
        haupt.Controls.Add(lblZusammenfassung, 0, 3);

        // Manuelle Zuordnung für Pakete, die nicht automatisch erkannt werden
        zuordnenLeiste = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Visible = false, Margin = new Padding(0, 0, 0, 4), WrapContents = true };
        var lblZ = new Label { AutoSize = true, Text = "Markierte Pakete zuordnen:", Margin = new Padding(3, 8, 6, 3) };
        var bAlle = new Button { Text = "Alle unbekannten markieren", AutoSize = true };
        var bBT = new Button { Text = "→ TruckCom ToyotaBT", AutoSize = true, ForeColor = Rot };
        var bWS = new Button { Text = "→ TruckCom Warehouse Service", AutoSize = true, ForeColor = Color.FromArgb(0, 90, 170) };
        var bWeg = new Button { Text = "Zuordnung aufheben", AutoSize = true };
        var hinweis = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(8, 8, 3, 3),
            Text = "Wird je Ordner gemerkt und beim nächsten Download automatisch angewendet." };
        bAlle.Click += (s, e) => AlleUnbekanntenMarkieren();
        bBT.Click += (s, e) => MarkierteZuordnen(PaketTyp.ToyotaBT);
        bWS.Click += (s, e) => MarkierteZuordnen(PaketTyp.WarehouseService);
        bWeg.Click += (s, e) => MarkierteZuordnen(PaketTyp.Unbekannt);
        zuordnenLeiste.Controls.AddRange(new Control[] { lblZ, bAlle, bBT, bWS, bWeg, hinweis });
        haupt.Controls.Add(zuordnenLeiste, 0, 4);

        // Liste
        grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window,
            BorderStyle = BorderStyle.FixedSingle
        };
        grid.Columns.Add("paket", "Paket"); grid.Columns[0].FillWeight = 18;
        grid.Columns.Add("ziel", "Gehört zu"); grid.Columns[1].FillWeight = 22;
        grid.Columns.Add("herkunft", "Ordner in der Quelle"); grid.Columns[2].FillWeight = 45;
        grid.Columns.Add("status", "Status"); grid.Columns[3].FillWeight = 30;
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
        haupt.Controls.Add(grid, 0, 5);

        // Unten
        var unten = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, Margin = new Padding(0, 8, 0, 0) };
        unten.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        unten.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        unten.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        unten.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var statusBox = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Anchor = AnchorStyles.Left, WrapContents = false, Margin = new Padding(0) };
        lblStatus = new Label { AutoSize = true, Text = "" };
        lblDetail = new Label { AutoSize = true, Text = "", ForeColor = SystemColors.GrayText };
        statusBox.Controls.Add(lblStatus); statusBox.Controls.Add(lblDetail);
        btnAbbrechen = new Button { Text = "Abbrechen", AutoSize = true, Visible = false, Padding = new Padding(6, 4, 6, 4) };
        btnAbbrechen.Click += (s, e) => { Sortierer.Abbrechen = true; btnAbbrechen.Enabled = false; lblDetail.Text = "breche ab…"; };
        fortschritt = new ProgressBar { Dock = DockStyle.Fill, Visible = false };
        btnSortieren = new Button
        {
            Text = "3.  Sortieren und kopieren", AutoSize = true, Enabled = false, Padding = new Padding(10, 4, 10, 4),
            BackColor = Rot, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Font = new Font(Font, FontStyle.Bold)
        };
        btnSortieren.FlatAppearance.BorderSize = 0;
        btnSortieren.Click += (s, e) => Kopieren();
        unten.Controls.Add(statusBox, 0, 0); unten.Controls.Add(fortschritt, 1, 0); unten.Controls.Add(btnAbbrechen, 2, 0); unten.Controls.Add(btnSortieren, 3, 0);
        haupt.Controls.Add(unten, 0, 6);
    }

    static GroupBox Gruppe(string titel)
    {
        return new GroupBox { Text = titel, Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 6, 8, 8), Margin = new Padding(0, 0, 0, 6) };
    }

    static TableLayoutPanel Zeile(int spalten)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = spalten };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 1; i < spalten; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return t;
    }

    void ZielZeile(TableLayoutPanel t, int zeile, string text, TextBox box, Button oeffnen)
    {
        var lbl = new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 8, 3) };
        var waehlen = new Button { Text = "Ändern…", AutoSize = true };
        waehlen.Click += (s, e) =>
        {
            using (var d = new FolderBrowserDialog { Description = "Zielordner für " + text.TrimEnd(':'), ShowNewFolderButton = true })
            {
                if (Directory.Exists(box.Text)) d.SelectedPath = box.Text;
                if (d.ShowDialog(this) == DialogResult.OK) { box.Text = d.SelectedPath; EinstellungenUebernehmen(); }
            }
        };
        t.Controls.Add(lbl, 0, zeile); t.Controls.Add(box, 1, zeile); t.Controls.Add(waehlen, 2, zeile); t.Controls.Add(oeffnen, 3, zeile);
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

    void QuelleLaden(string pfad)
    {
        if (beschaeftigt) return;
        txtQuelle.Text = pfad;
        einst.LetzteQuelle = pfad; einst.Speichern();
        grid.Rows.Clear(); pakete.Clear();
        btnSortieren.Enabled = false;
        lblZusammenfassung.Text = "Lese ein…";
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
                    Sortierer.Schliessen();
                    lblZusammenfassung.Text = "Einlesen abgebrochen.";
                    lblStatus.Text = "";
                    return;
                }
                if (fehler != null)
                {
                    lblZusammenfassung.Text = "Datei konnte nicht gelesen werden.";
                    lblStatus.Text = "";
                    MessageBox.Show(this, "Die Datei konnte nicht gelesen werden:\n" + fehler.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                pakete = ergebnis;
                Sortierer.RegelnAnwenden(pakete, einst.Regeln);
                ListeAnzeigen();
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
        lblZusammenfassung.Text = string.Format("Gefunden: {0} Pakete   →   ToyotaBT: {1} ({2} verschiedene)   |   Warehouse Service: {3} ({4} verschiedene){5}",
            pakete.Count, bt, btEind, ws, wsEind, un > 0 ? "   |   Unbekannt: " + un : "");
        lblStatus.Text = chkUnterordner.Checked ? "" : "Doppelte Pakete (gleicher Name und Inhalt) werden nur einmal kopiert.";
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
        if (p.Typ == PaketTyp.Unbekannt) r.DefaultCellStyle.BackColor = Color.FromArgb(255, 230, 230);
        else if (p.Typ == PaketTyp.WarehouseService) r.Cells[1].Style.ForeColor = Color.FromArgb(0, 90, 170);
        else r.Cells[1].Style.ForeColor = Rot;
        string s = p.Status ?? "";
        if (s.StartsWith("Achtung") || s.StartsWith("KONFLIKT") || s.StartsWith("Fehler") || s.Contains("nicht ersetzt") || s.StartsWith("kein Zielordner"))
            r.Cells[3].Style.ForeColor = Color.DarkOrange;
        else if (s == "kopiert" || s == "ersetzt")
            r.Cells[3].Style.ForeColor = Color.ForestGreen;
        else
            r.Cells[3].Style.ForeColor = SystemColors.GrayText;
    }

    // ---------------- Kopieren ----------------

    void Kopieren()
    {
        if (beschaeftigt || pakete.Count == 0) return;
        EinstellungenUebernehmen();
        if (string.IsNullOrWhiteSpace(einst.ZielBT) || string.IsNullOrWhiteSpace(einst.ZielWS))
        {
            MessageBox.Show(this, "Bitte beide Zielordner angeben.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (string.Equals(Path.GetFullPath(einst.ZielBT).TrimEnd('\\'), Path.GetFullPath(einst.ZielWS).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "ToyotaBT und Warehouse Service haben denselben Zielordner. Bitte zwei verschiedene Ordner wählen.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                if (fehler != null) { MessageBox.Show(this, "Fehler beim Kopieren:\n" + fehler.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
                string msg = "Fertig.\n\n" +
                    "Neu kopiert: " + erg.Kopiert + "\n" +
                    (erg.Ersetzt > 0 ? "Ersetzt: " + erg.Ersetzt + "\n" : "") +
                    "Schon im Zielordner: " + erg.Vorhanden + "\n" +
                    (erg.Doppelt > 0 ? "Doppelt in der Quelle (nur 1x kopiert): " + erg.Doppelt + "\n" : "") +
                    (erg.Konflikt > 0 ? "\nACHTUNG – gleicher Name, anderer Inhalt (nicht kopiert): " + erg.Konflikt + "\n" : "") +
                    (erg.Uebersprungen > 0 ? "Nicht zuordenbar / übersprungen: " + erg.Uebersprungen + "\n" : "") +
                    (erg.Fehler > 0 ? "Fehler: " + erg.Fehler + "\n" : "");
                lblStatus.Text = "Fertig: " + erg.Kopiert + " kopiert, " + erg.Vorhanden + " schon vorhanden" + (erg.Konflikt + erg.Fehler > 0 ? ", " + (erg.Konflikt + erg.Fehler) + " Probleme (siehe Liste)" : "");
                MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, erg.Konflikt + erg.Fehler > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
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
                    if (!beschaeftigt && pakete.Count == 0)
                    {
                        updateLeiste.Visible = true;
                        UpdateStarten();
                        return;
                    }
                    // Sonst nicht mitten in der Arbeit stören: Hinweis zeigen, beim Schließen wird automatisch installiert.
                    updateText.Text = "Neue Version " + info.Version + " verfügbar" + (string.IsNullOrEmpty(info.Text) ? "" : ": " + info.Text) + "  –  wird beim Schließen automatisch installiert.";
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
        var t = new Thread(() =>
        {
            Exception fehler = null;
            try { Updater.Installieren(info, true); updateInstalliert = true; } catch (Exception ex) { fehler = ex; }
            BeginInvoke((Action)(() =>
            {
                if (fehler == null) { EinstellungenUebernehmen(); Environment.Exit(0); }
                updateKnopf.Enabled = true;
                updateText.Text = "Update fehlgeschlagen: " + fehler.Message;
            }));
        });
        t.IsBackground = true;
        t.Start();
    }
}
