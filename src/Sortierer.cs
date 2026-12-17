using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

public enum PaketTyp { Unbekannt, ToyotaBT, WarehouseService }

public class Paket
{
    public string Name;          // z. B. 242062-002.zip
    public string Herkunft;      // Ordnerpfad innerhalb der Quelle
    public PaketTyp Typ;
    public string Grund;         // woran erkannt
    public string Hash;
    public long Groesse;
    public string Status = "";
    public Func<Stream> Oeffnen; // liefert den Dateiinhalt als Stream (nichts wird im Speicher gehalten)

    public string TypText
    {
        get
        {
            switch (Typ)
            {
                case PaketTyp.ToyotaBT: return "TruckCom ToyotaBT";
                case PaketTyp.WarehouseService: return "TruckCom Warehouse Service";
                default: return "Unbekannt";
            }
        }
    }
}

public class KopierErgebnis
{
    public int Kopiert, Vorhanden, Doppelt, Konflikt, Ersetzt, Uebersprungen, Fehler;
}

// Liest auch sehr große Downloads (> 2 GB, ZIP64): Die Quelle wird nie komplett in den Speicher geladen,
// sondern direkt von der Festplatte gelesen. Nur einzelne (kleine) Pakete werden kurz gepuffert.
public static class Sortierer
{
    const long SpeicherGrenze = 128L * 1024 * 1024; // größere Einträge werden über eine Temp-Datei gepuffert
    static readonly List<IDisposable> offen = new List<IDisposable>();
    public static volatile bool Abbrechen;
    static Action<string> detailMeldung;     // Feinanzeige (verschachtelte ZIPs, MB-Fortschritt)

    static void Pruefe() { if (Abbrechen) throw new OperationCanceledException(); }
    static void Detail(string text) { var d = detailMeldung; if (d != null) d(text); }
    static string tempOrdner;

    // Gibt geöffnete Quellen und Temp-Dateien frei (vor neuem Einlesen und beim Beenden).
    public static void Schliessen()
    {
        foreach (var d in offen) { try { d.Dispose(); } catch { } }
        offen.Clear();
        if (tempOrdner != null)
        {
            try { Directory.Delete(tempOrdner, true); } catch { }
            tempOrdner = null;
        }
    }

    static string TempDatei()
    {
        if (tempOrdner == null)
        {
            tempOrdner = Path.Combine(Path.GetTempPath(), "TruckCom-Sortierer", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempOrdner);
        }
        return Path.Combine(tempOrdner, Guid.NewGuid().ToString("N") + ".zip");
    }

    // ---------- Einlesen ----------

    // fortschritt(nr, gesamt, name)
    public static List<Paket> Einlesen(string quelle, Action<int, int, string> fortschritt, Action<string> detail = null)
    {
        Schliessen();
        Abbrechen = false;
        detailMeldung = detail;
        var liste = new List<Paket>();
        if (Directory.Exists(quelle))
        {
            var dateien = Directory.EnumerateFiles(quelle, "*.zip", SearchOption.AllDirectories).ToList();
            int n = 0;
            foreach (var datei in dateien)
            {
                n++; Pruefe();
                if (fortschritt != null) fortschritt(n, dateien.Count, Path.GetFileName(datei));
                VerarbeitenDatei(liste, datei, Path.GetFileName(datei), RelativerOrdner(quelle, datei), fortschritt, 0);
            }
        }
        else if (File.Exists(quelle))
        {
            VerarbeitenDatei(liste, quelle, Path.GetFileName(quelle), "", fortschritt, 0, true);
        }
        else
        {
            throw new FileNotFoundException("Quelle nicht gefunden: " + quelle);
        }
        return liste.OrderBy(p => p.Typ).ThenBy(p => p.Herkunft).ThenBy(p => p.Name).ToList();
    }

    // Eine ZIP-Datei auf der Festplatte: entweder selbst ein Paket oder ein Container mit Paketen.
    static void VerarbeitenDatei(List<Paket> liste, string pfad, string name, string ordner,
                                 Action<int, int, string> fortschritt, int tiefe, bool istQuelle = false)
    {
        ZipArchive zip = null;
        try { zip = new ZipArchive(new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16), ZipArchiveMode.Read); }
        catch (InvalidDataException)
        {
            if (istQuelle) throw new InvalidDataException("Die Datei ist keine gültige ZIP-Datei oder unvollständig heruntergeladen.");
            zip = null;
        }

        PaketTyp typ; string grund;
        if (zip != null && ErkennenAusZip(zip, out typ, out grund))
        {
            zip.Dispose();
            liste.Add(NeuesPaket(name, ordner, typ, grund, HashDatei(pfad), new FileInfo(pfad).Length,
                                 delegate { return File.OpenRead(pfad); }));
            return;
        }
        if (zip != null && HatZips(zip) && tiefe < 3)
        {
            offen.Add(zip);
            string praefix = istQuelle ? "" : (ordner.Length > 0 ? ordner + "/" + name : name);
            ContainerDurchsuchen(liste, zip, praefix, istQuelle ? fortschritt : null, tiefe);
            return;
        }
        if (zip != null) zip.Dispose();
        if (istQuelle) return; // ZIP ohne Pakete -> leere Liste

        typ = AusOrdnername(ordner);
        liste.Add(NeuesPaket(name, ordner, typ, typ == PaketTyp.Unbekannt ? "nicht erkannt" : "Ordnername",
                             HashDatei(pfad), new FileInfo(pfad).Length, delegate { return File.OpenRead(pfad); }));
    }

    static void ContainerDurchsuchen(List<Paket> liste, ZipArchive zip, string praefix, Action<int, int, string> fortschritt, int tiefe)
    {
        var eintraege = zip.Entries.Where(e => e.Name.Length > 0 && e.FullName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)).ToList();
        int n = 0;
        foreach (var eintrag in eintraege)
        {
            n++; Pruefe();
            if (fortschritt != null) fortschritt(n, eintraege.Count, eintrag.Name);
            else Detail("in " + (praefix.Contains("/") ? praefix.Substring(praefix.LastIndexOf('/') + 1) : praefix) + ": Paket " + n + " von " + eintraege.Count + "  " + eintrag.Name);
            string ordner = eintrag.FullName.Substring(0, eintrag.FullName.Length - eintrag.Name.Length).TrimEnd('/', '\\').Replace('\\', '/');
            if (praefix.Length > 0) ordner = ordner.Length > 0 ? praefix + "/" + ordner : praefix;
            VerarbeitenEintrag(liste, eintrag, ordner, tiefe);
        }
    }

    // Ein ZIP-Eintrag innerhalb eines Containers.
    static void VerarbeitenEintrag(List<Paket> liste, ZipArchiveEntry eintrag, string ordner, int tiefe)
    {
        ZipArchiveEntry e = eintrag;
        Func<Stream> oeffnen = delegate { return e.Open(); };

        // Kurz puffern (seekbar machen) und dabei Prüfsumme bilden
        string tempPfad;
        string hash;
        long groesse;
        Stream puffer = Puffern(oeffnen, eintrag.Length, out tempPfad, out hash, out groesse);
        bool behalten = false;
        try
        {
            ZipArchive inner = null;
            try { inner = new ZipArchive(puffer, ZipArchiveMode.Read, true); } catch { inner = null; }

            PaketTyp typ; string grund;
            if (inner != null && ErkennenAusZip(inner, out typ, out grund))
            {
                inner.Dispose();
                liste.Add(NeuesPaket(eintrag.Name, ordner, typ, grund, hash, groesse, oeffnen));
                return;
            }
            if (inner != null && HatZips(inner) && tiefe < 3)
            {
                // Gezippter Container in der ZIP: Puffer offen lassen, solange die Liste gebraucht wird
                behalten = true;
                offen.Add(inner);
                offen.Add(puffer);
                string p = ordner.Length > 0 ? ordner + "/" + eintrag.Name : eintrag.Name;
                ContainerDurchsuchen(liste, inner, p, null, tiefe + 1);
                return;
            }
            if (inner != null) inner.Dispose();

            typ = AusOrdnername(ordner);
            liste.Add(NeuesPaket(eintrag.Name, ordner, typ, typ == PaketTyp.Unbekannt ? "nicht erkannt" : "Ordnername", hash, groesse, oeffnen));
        }
        finally
        {
            if (!behalten)
            {
                puffer.Dispose();
                if (tempPfad != null) { try { File.Delete(tempPfad); } catch { } }
            }
        }
    }

    // Liest einen Stream vollständig in einen seekbaren Puffer (Speicher oder Temp-Datei) und berechnet SHA-256.
    static Stream Puffern(Func<Stream> oeffnen, long erwarteteLaenge, out string tempPfad, out string hash, out long laenge)
    {
        tempPfad = null;
        Stream ziel;
        if (erwarteteLaenge > SpeicherGrenze)
        {
            tempPfad = TempDatei();
            ziel = new FileStream(tempPfad, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose);
        }
        else ziel = new MemoryStream(erwarteteLaenge > 0 ? (int)erwarteteLaenge : 4096);

        using (var sha = SHA256.Create())
        using (var quelle = oeffnen())
        {
            var buf = new byte[1 << 16];
            int r;
            long gelesen = 0;
            DateTime letzte = DateTime.Now;
            while ((r = quelle.Read(buf, 0, buf.Length)) > 0)
            {
                sha.TransformBlock(buf, 0, r, null, 0);
                ziel.Write(buf, 0, r);
                gelesen += r;
                if ((DateTime.Now - letzte).TotalMilliseconds > 400)
                {
                    letzte = DateTime.Now; Pruefe();
                    Detail("großer Eintrag: " + (gelesen >> 20) + " von " + (erwarteteLaenge >> 20) + " MB entpackt");
                }
            }
            sha.TransformFinalBlock(buf, 0, 0);
            hash = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
        }
        laenge = ziel.Length;
        ziel.Position = 0;
        return ziel;
    }

    static bool HatZips(ZipArchive zip)
    {
        return zip.Entries.Any(e => e.FullName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
    }

    static Paket NeuesPaket(string name, string ordner, PaketTyp typ, string grund, string hash, long groesse, Func<Stream> oeffnen)
    {
        var p = new Paket();
        p.Name = name; p.Herkunft = ordner; p.Typ = typ; p.Grund = grund; p.Hash = hash; p.Groesse = groesse; p.Oeffnen = oeffnen;
        PaketTyp laut = AusOrdnername(ordner);
        if (grund == "Inhalt" && laut != PaketTyp.Unbekannt && laut != typ)
            p.Status = "Achtung: liegt im Ordner " + (laut == PaketTyp.ToyotaBT ? "ToyotaBT" : "Warehouse") + ", Inhalt passt aber zu " + p.TypText;
        return p;
    }

    // Erkennt das Format am Inhalt des Pakets.
    // Warehouse Service: NuGet-Pakete (.nupkg/.nuspec)
    // ToyotaBT (TruckCom TE): Ordner Node/, Package/, Software/ mit XML/TC2
    public static bool ErkennenAusZip(ZipArchive zip, out PaketTyp typ, out string grund)
    {
        bool nupkg = false, pkg = false, sw = false, node = false;
        foreach (var e in zip.Entries)
        {
            string n = e.FullName.Replace('\\', '/').ToLowerInvariant();
            if (n.EndsWith(".nupkg") || n.EndsWith(".nuspec")) nupkg = true;
            if (n.StartsWith("package/")) pkg = true;
            if (n.StartsWith("software/")) sw = true;
            if (n.StartsWith("node/")) node = true;
        }
        if (nupkg) { typ = PaketTyp.WarehouseService; grund = "Inhalt"; return true; }
        if (pkg && (sw || node)) { typ = PaketTyp.ToyotaBT; grund = "Inhalt"; return true; }
        typ = PaketTyp.Unbekannt; grund = ""; return false;
    }

    // Wendet gemerkte Zuordnungen an: nur auf Pakete, die NICHT am Inhalt erkannt wurden.
    // Gilt für den Ordner selbst und alle Unterordner (längste passende Regel gewinnt).
    public static void RegelnAnwenden(List<Paket> pakete, Dictionary<string, PaketTyp> regeln)
    {
        foreach (var p in pakete)
        {
            if (p.Grund == "Inhalt") continue;
            string treffer = null;
            foreach (var r in regeln.Keys)
            {
                bool passt = string.Equals(p.Herkunft, r, StringComparison.OrdinalIgnoreCase)
                          || (p.Herkunft ?? "").StartsWith(r + "/", StringComparison.OrdinalIgnoreCase);
                if (passt && (treffer == null || r.Length > treffer.Length)) treffer = r;
            }
            if (treffer != null) { p.Typ = regeln[treffer]; p.Grund = "gemerkt"; }
            else if (p.Grund == "gemerkt" || p.Grund == "manuell")
            {
                p.Typ = AusOrdnername(p.Herkunft);
                p.Grund = p.Typ == PaketTyp.Unbekannt ? "nicht erkannt" : "Ordnername";
            }
        }
    }

    // Eine einzelne Datei als Paket aufnehmen (z. B. Einzeldownload von der Toyota-Seite in unbekanntem Format)
    public static Paket DateiAlsPaket(string pfad, string ordner)
    {
        var typ = AusOrdnername(ordner);
        return NeuesPaket(Path.GetFileName(pfad), ordner, typ, typ == PaketTyp.Unbekannt ? "nicht erkannt" : "Ordnername",
                          HashDatei(pfad), new FileInfo(pfad).Length, delegate { return File.OpenRead(pfad); });
    }

    public static PaketTyp AusOrdnername(string ordner)
    {
        string o = (ordner ?? "").ToLowerInvariant();
        if (o.Contains("warehouse service")) return PaketTyp.WarehouseService;
        if (o.Contains("toyotabt") || o.Contains("toyota bt")) return PaketTyp.ToyotaBT;
        return PaketTyp.Unbekannt;
    }

    // ---------- Kopieren ----------

    public static KopierErgebnis Kopieren(List<Paket> pakete, string zielBT, string zielWS, bool unterordner,
                                          bool ersetzen, Action<int, Paket> fortschritt)
    {
        Abbrechen = false;
        detailMeldung = null;
        var erg = new KopierErgebnis();
        var schonGeschrieben = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // Zielpfad -> Hash
        int i = 0;
        foreach (var p in pakete)
        {
            i++;
            if (Abbrechen) { p.Status = "abgebrochen"; erg.Uebersprungen++; continue; }
            try
            {
                string basis = p.Typ == PaketTyp.ToyotaBT ? zielBT : p.Typ == PaketTyp.WarehouseService ? zielWS : null;
                if (basis == null) { p.Status = "nicht kopiert (Typ unbekannt)"; erg.Uebersprungen++; continue; }
                if (string.IsNullOrWhiteSpace(basis)) { p.Status = "kein Zielordner eingestellt"; erg.Uebersprungen++; continue; }

                string zielOrdner = basis;
                if (unterordner) zielOrdner = Path.Combine(basis, UnterordnerFuer(p.Herkunft));
                string ziel = Path.Combine(zielOrdner, p.Name);

                string frueher;
                if (schonGeschrieben.TryGetValue(ziel, out frueher))
                {
                    if (frueher == p.Hash) { p.Status = "doppelt in der Quelle (gleich, 1x kopiert)"; erg.Doppelt++; }
                    else { p.Status = "KONFLIKT: gleicher Name, anderer Inhalt - nicht kopiert"; erg.Konflikt++; }
                    continue;
                }

                if (File.Exists(ziel))
                {
                    bool gleich = new FileInfo(ziel).Length == p.Groesse && HashDatei(ziel) == p.Hash;
                    if (gleich)
                    {
                        p.Status = "schon vorhanden"; erg.Vorhanden++; schonGeschrieben[ziel] = p.Hash; continue;
                    }
                    if (!ersetzen)
                    {
                        p.Status = "im Ziel mit anderem Inhalt vorhanden - nicht ersetzt"; erg.Konflikt++; continue;
                    }
                }

                Directory.CreateDirectory(zielOrdner);
                bool gabEs = File.Exists(ziel);
                string tmp = ziel + ".tmp";
                using (var src = p.Oeffnen())
                using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    src.CopyTo(dst, 1 << 16);
                if (gabEs) File.Delete(ziel);
                File.Move(tmp, ziel);
                schonGeschrieben[ziel] = p.Hash;
                if (gabEs) { p.Status = "ersetzt"; erg.Ersetzt++; } else { p.Status = "kopiert"; erg.Kopiert++; }
            }
            catch (Exception ex)
            {
                p.Status = "Fehler: " + ex.Message; erg.Fehler++;
            }
            finally
            {
                if (fortschritt != null) fortschritt(i, p);
            }
        }
        return erg;
    }

    // Letzter Ordner der Herkunft = Fahrzeugtyp (z. B. "8FBRE14_16_18_20_25")
    static string UnterordnerFuer(string herkunft)
    {
        string h = (herkunft ?? "").TrimEnd('/');
        string letzter = h.Contains("/") ? h.Substring(h.LastIndexOf('/') + 1) : h;
        if (letzter.Length == 0) letzter = "Ohne Ordner";
        foreach (char c in Path.GetInvalidFileNameChars()) letzter = letzter.Replace(c, '_');
        return letzter.Trim().TrimEnd('.');
    }

    // ---------- Hilfen ----------

    static string RelativerOrdner(string basis, string datei)
    {
        string b = Path.GetFullPath(basis).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        string d = Path.GetDirectoryName(Path.GetFullPath(datei)) + Path.DirectorySeparatorChar;
        string rel = d.StartsWith(b, StringComparison.OrdinalIgnoreCase) ? d.Substring(b.Length) : d;
        return rel.Replace('\\', '/').TrimEnd('/');
    }

    public static string HashDatei(string pfad)
    {
        using (var sha = SHA256.Create())
        using (var fs = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
        {
            var buf = new byte[1 << 16];
            int r; long gelesen = 0, gesamt = fs.Length;
            DateTime letzte = DateTime.Now;
            while ((r = fs.Read(buf, 0, buf.Length)) > 0)
            {
                sha.TransformBlock(buf, 0, r, null, 0);
                gelesen += r;
                if (gesamt > (64L << 20) && (DateTime.Now - letzte).TotalMilliseconds > 400)
                {
                    letzte = DateTime.Now; Pruefe();
                    Detail("prüfe " + Path.GetFileName(pfad) + ": " + (gelesen >> 20) + " von " + (gesamt >> 20) + " MB");
                }
            }
            sha.TransformFinalBlock(buf, 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
        }
    }

    public static string Sha256(byte[] daten)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(daten)).Replace("-", "").ToLowerInvariant();
    }
}
