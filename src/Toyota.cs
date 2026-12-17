using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Ein Eintrag der Toyota-SharePoint-Liste
class SpEintrag
{
    public string Name;
    public DateTime Geaendert;
    public string Typ;          // "Element" oder "Ordner"
    public string Pfad;         // z. B. sites/TruckComMachineSoftwareWHCB/Shared Documents/Machine Software Toyota WH/...
    public string Ordner;       // Pfad ab "Shared Documents/" (wie im OneDrive-Download)
    public string Url;          // direkter Download-Link
}

// Liest die Toyota-Dateiliste über Excel (Excel übernimmt die Anmeldung bei SharePoint).
static class ToyotaListe
{
    public static string Datei { get { return Path.Combine(App.DataDir, "toyota-liste.xlsx"); } }
    static string GeladenDatei { get { return Path.Combine(App.DataDir, "toyota-geladen.txt"); } }

    // Standard-Bereiche (Ordner ab "Shared Documents/") und Ausschlüsse
    public static readonly string[] Bereiche = { "Machine Software Toyota WH/", "Machine Software BT WH/" };
    public static readonly string[] Ausschluesse = { "/Automated Guided Vehicles" };

    public static bool Eingerichtet { get { return File.Exists(Datei); } }

    // Prüft, ob eine Excel-Datei die SharePoint-Verbindung enthält, und kopiert sie in den Datenordner.
    public static void Einrichten(string quelle)
    {
        // Auch lesen, wenn die Datei gerade in Excel geöffnet ist
        byte[] inhalt;
        try
        {
            using (var fs = new FileStream(quelle, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream()) { fs.CopyTo(ms); inhalt = ms.ToArray(); }
        }
        catch (Exception ex) { throw new Exception("Die Datei konnte nicht gelesen werden: " + ex.Message); }
        string tmp = Path.Combine(Path.GetTempPath(), "toyota-liste-pruefen-" + Guid.NewGuid().ToString("N") + ".xlsx");
        File.WriteAllBytes(tmp, inhalt);
        string adresse;
        try { adresse = SharePointAdresse(tmp); } finally { try { File.Delete(tmp); } catch { } }
        if (adresse == null)
            throw new Exception("Diese Excel-Datei enthält keine SharePoint-Verbindung.\n\nBitte auf der Toyota-Seite „In Excel exportieren“ wählen, die Tabelle in Excel als .xlsx speichern und diese Datei hier auswählen.");
        Directory.CreateDirectory(App.DataDir);
        File.WriteAllBytes(Datei, inhalt);
    }

    // Liest aus connections.xml die SharePoint-Adresse (https://host)
    public static string SharePointAdresse(string xlsx)
    {
        try
        {
            using (var fs = new FileStream(xlsx, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                var e = z.GetEntry("xl/connections.xml");
                if (e == null) return null;
                string xml;
                using (var r = new StreamReader(e.Open(), Encoding.UTF8)) xml = r.ReadToEnd();
                var m = Regex.Match(xml, @"(https://[^/&;""<]+)/[^&;""<]*_vti_bin", RegexOptions.IgnoreCase);
                return m.Success ? m.Groups[1].Value : null;
            }
        }
        catch { return null; }
    }

    // ---------- Excel fernsteuern ----------

    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    // Aktualisiert die Liste über Excel. sichtbar=true zeigt Excel (für eine nötige Anmeldung).
    public static List<SpEintrag> Aktualisieren(bool sichtbar, int timeoutSekunden)
    {
        if (!Eingerichtet) throw new Exception("Toyota-Liste ist noch nicht eingerichtet.");
        string host = SharePointAdresse(Datei);
        if (host == null) throw new Exception("Die eingerichtete Excel-Datei enthält keine SharePoint-Verbindung.");

        List<SpEintrag> ergebnis = null;
        Exception fehler = null;
        int excelPid = 0;
        var t = new Thread(() =>
        {
            dynamic xl = null, wb = null;
            try
            {
                Type typ = Type.GetTypeFromProgID("Excel.Application");
                if (typ == null) throw new Exception("Microsoft Excel ist auf diesem Rechner nicht installiert.");
                xl = Activator.CreateInstance(typ);
                try { uint pid; GetWindowThreadProcessId(new IntPtr((int)xl.Hwnd), out pid); excelPid = (int)pid; } catch { }
                xl.Visible = sichtbar;
                xl.DisplayAlerts = false;
                xl.AskToUpdateLinks = false;
                wb = xl.Workbooks.Open(Datei, 0, false);
                wb.RefreshAll();
                try { xl.CalculateUntilAsyncQueriesDone(); } catch { }
                dynamic ws = wb.Worksheets[1];
                dynamic lo = ws.ListObjects[1];
                object[,] werte = (object[,])lo.Range.Value2;
                ergebnis = Auswerten(werte, host);
                wb.Close(true);   // aktualisierte Daten behalten
                wb = null;
            }
            catch (Exception ex) { fehler = ex; }
            finally
            {
                try { if (wb != null) wb.Close(false); } catch { }
                try { if (xl != null) xl.Quit(); } catch { }
                try { if (xl != null) Marshal.FinalReleaseComObject(xl); } catch { }
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        if (!t.Join(timeoutSekunden * 1000))
        {
            // Excel hängt (z. B. wartet auf eine Anmeldung) -> eigene Excel-Instanz beenden
            try { if (excelPid > 0) Process.GetProcessById(excelPid).Kill(); } catch { }
            throw new TimeoutException("Excel hat die Toyota-Liste nicht rechtzeitig aktualisiert (evtl. ist eine Anmeldung nötig).");
        }
        if (fehler != null) throw new Exception("Excel konnte die Toyota-Liste nicht aktualisieren: " + fehler.Message, fehler);
        if (ergebnis == null || ergebnis.Count == 0) throw new Exception("Die Toyota-Liste ist leer – evtl. ist eine Anmeldung bei Toyota nötig.");
        return ergebnis;
    }

    // Wertet die Tabelle aus (Spalten per Überschrift: Name, Modified, Item Type, Path)
    public static List<SpEintrag> Auswerten(object[,] werte, string host)
    {
        int z0 = werte.GetLowerBound(0), z1 = werte.GetUpperBound(0);
        int s0 = werte.GetLowerBound(1), s1 = werte.GetUpperBound(1);
        int cName = -1, cMod = -1, cTyp = -1, cPfad = -1;
        for (int s = s0; s <= s1; s++)
        {
            string h = Convert.ToString(werte[z0, s]);
            if (h == "Name") cName = s;
            else if (h == "Modified" || h == "Geändert") cMod = s;
            else if (h == "Item Type" || h == "Elementtyp") cTyp = s;
            else if (h == "Path" || h == "Pfad") cPfad = s;
        }
        if (cName < 0 || cTyp < 0 || cPfad < 0) throw new Exception("Unerwarteter Aufbau der Toyota-Liste (Spalten Name/Item Type/Path fehlen).");
        var liste = new List<SpEintrag>();
        for (int z = z0 + 1; z <= z1; z++)
        {
            string name = Convert.ToString(werte[z, cName]);
            if (string.IsNullOrEmpty(name)) continue;
            var e = new SpEintrag();
            e.Name = name.Trim();
            e.Typ = Convert.ToString(werte[z, cTyp]);
            e.Pfad = Convert.ToString(werte[z, cPfad]).Trim('/');
            object m = cMod >= 0 ? werte[z, cMod] : null;
            if (m is double) e.Geaendert = DateTime.FromOADate((double)m);
            else if (m is DateTime) e.Geaendert = (DateTime)m;
            else { DateTime d; DateTime.TryParse(Convert.ToString(m), out d); e.Geaendert = d; }
            int i = e.Pfad.IndexOf("Shared Documents/", StringComparison.OrdinalIgnoreCase);
            e.Ordner = i >= 0 ? e.Pfad.Substring(i + "Shared Documents/".Length) : e.Pfad;
            e.Url = host + "/" + string.Join("/", (e.Pfad + "/" + e.Name).Split('/').Select(Uri.EscapeDataString));
            liste.Add(e);
        }
        return liste;
    }

    // ---------- Neue Pakete finden ----------

    public static bool ImBereich(SpEintrag e)
    {
        if (!string.Equals(e.Typ, "Element", StringComparison.OrdinalIgnoreCase) && !string.Equals(e.Typ, "Item", StringComparison.OrdinalIgnoreCase)) return false;
        if (!e.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return false;
        string o = e.Ordner + "/";
        if (!Bereiche.Any(b => o.StartsWith(b, StringComparison.OrdinalIgnoreCase))) return false;
        if (Ausschluesse.Any(a => o.IndexOf(a + "/", StringComparison.OrdinalIgnoreCase) >= 0)) return false;
        return true;
    }

    // Pakete im Bereich, die in keinem Zielordner liegen und noch nicht angestoßen wurden
    public static List<SpEintrag> Fehlende(List<SpEintrag> liste, string zielBT, string zielWS)
    {
        var vorhanden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var z in new[] { zielBT, zielWS })
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(z) && Directory.Exists(z))
                    foreach (var f in Directory.EnumerateFiles(z, "*.zip", SearchOption.AllDirectories)) vorhanden.Add(Path.GetFileName(f));
            }
            catch { }
        }
        var geladen = GeladenLesen();
        var gesehen = GesehenLesen();
        return liste.Where(ImBereich)
                    .Where(e => !vorhanden.Contains(e.Name))
                    .Where(e => !gesehen.Contains(e.Name))
                    .Where(e => !geladen.Contains(Schluessel(e)))
                    .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderByDescending(x => x.Geaendert).First())
                    .OrderBy(e => e.Ordner).ThenBy(e => e.Name)
                    .ToList();
    }

    static string Schluessel(SpEintrag e) { return e.Name.ToLowerInvariant() + "|" + e.Geaendert.ToString("yyyyMMddHHmmss"); }

    // Alle Paketnamen, die schon einmal in einem Download/einer Quelle waren (auch wenn TruckCom die ZIP danach verarbeitet/entfernt)
    static string GesehenDatei { get { return Path.Combine(App.DataDir, "pakete-gesehen.txt"); } }

    static HashSet<string> GesehenLesen()
    {
        try { return File.Exists(GesehenDatei) ? new HashSet<string>(File.ReadAllLines(GesehenDatei, Encoding.UTF8), StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
        catch { return new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
    }

    public static void GesehenMerken(IEnumerable<string> namen)
    {
        try
        {
            var vorhanden = GesehenLesen();
            var neu = namen.Where(n => !string.IsNullOrEmpty(n)).Select(OhneZaehler).Where(n => vorhanden.Add(n)).ToList();
            if (neu.Count == 0) return;
            Directory.CreateDirectory(App.DataDir);
            File.AppendAllLines(GesehenDatei, neu, Encoding.UTF8);
        }
        catch { }
    }

    static HashSet<string> GeladenLesen()
    {
        try { return File.Exists(GeladenDatei) ? new HashSet<string>(File.ReadAllLines(GeladenDatei, Encoding.UTF8)) : new HashSet<string>(); }
        catch { return new HashSet<string>(); }
    }

    // Merkt sich, dass ein Download angestoßen wurde (damit nicht täglich neu geladen wird, falls er nicht zuordenbar ist)
    public static void AlsGeladenMerken(SpEintrag e)
    {
        try { Directory.CreateDirectory(App.DataDir); File.AppendAllLines(GeladenDatei, new[] { Schluessel(e) }, Encoding.UTF8); } catch { }
    }

    // Fahrzeugbereich eines Pakets, z. B. "Machine Software BT WH/RT Reach truck"
    public static string Bereich(SpEintrag e)
    {
        var teile = e.Ordner.Split('/');
        return string.Join("/", teile.Take(Math.Min(2, teile.Length)));
    }

    // Link zur SharePoint-Ordneransicht eines Bereichs (dort „Herunterladen“ klicken = ein ZIP für alles)
    public static string OrdnerUrl(SpEintrag e)
    {
        int h = e.Url.IndexOf('/', 8);
        string host = h > 0 ? e.Url.Substring(0, h) : e.Url;
        int i = e.Pfad.IndexOf("Shared Documents", StringComparison.OrdinalIgnoreCase);
        string bibliothek = i >= 0 ? e.Pfad.Substring(0, i + "Shared Documents".Length) : e.Pfad;
        string ordner = "/" + bibliothek + "/" + Bereich(e);
        return host + "/" + string.Join("/", bibliothek.Split('/').Select(Uri.EscapeDataString))
             + "/Forms/AllItems.aspx?id=" + Uri.EscapeDataString(ordner);
    }

    // Browser hängt bei doppelten Namen " (1)" an
    public static string OhneZaehler(string dateiname)
    {
        return Regex.Replace(dateiname, @"\s?\(\d+\)(?=\.zip$)", "", RegexOptions.IgnoreCase);
    }
}
