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
    public string Status = "";
    public Func<byte[]> Lesen;   // liefert den Dateiinhalt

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

public static class Sortierer
{
    // ---------- Einlesen ----------

    public static List<Paket> Einlesen(string quelle, Action<string> fortschritt)
    {
        var liste = new List<Paket>();
        if (Directory.Exists(quelle))
        {
            foreach (var datei in Directory.EnumerateFiles(quelle, "*.zip", SearchOption.AllDirectories))
            {
                string rel = RelativerOrdner(quelle, datei);
                string pfad = datei;
                if (fortschritt != null) fortschritt(Path.GetFileName(datei));
                byte[] daten = File.ReadAllBytes(datei);
                Verarbeiten(liste, Path.GetFileName(datei), rel, daten, delegate { return File.ReadAllBytes(pfad); }, 0);
            }
        }
        else if (File.Exists(quelle))
        {
            byte[] daten = File.ReadAllBytes(quelle);
            using (var zip = new ZipArchive(new MemoryStream(daten), ZipArchiveMode.Read))
            {
                // Ist die gewählte Datei selbst schon ein einzelnes Paket?
                PaketTyp t; string g;
                if (ErkennenAusZip(zip, out t, out g))
                {
                    liste.Add(NeuesPaket(Path.GetFileName(quelle), "", t, g, daten, delegate { return daten; }));
                }
                else
                {
                    ContainerDurchsuchen(liste, zip, "", fortschritt, 0);
                }
            }
        }
        else
        {
            throw new FileNotFoundException("Quelle nicht gefunden: " + quelle);
        }
        return liste.OrderBy(p => p.Typ).ThenBy(p => p.Herkunft).ThenBy(p => p.Name).ToList();
    }

    static void ContainerDurchsuchen(List<Paket> liste, ZipArchive zip, string praefix, Action<string> fortschritt, int tiefe)
    {
        foreach (var eintrag in zip.Entries)
        {
            if (!eintrag.FullName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            if (fortschritt != null) fortschritt(eintrag.Name);
            byte[] daten = EintragLesen(eintrag);
            string ordner = eintrag.FullName.Length > eintrag.Name.Length
                ? eintrag.FullName.Substring(0, eintrag.FullName.Length - eintrag.Name.Length).TrimEnd('/')
                : "";
            if (praefix.Length > 0) ordner = ordner.Length > 0 ? praefix + "/" + ordner : praefix;
            byte[] kopie = daten;
            Verarbeiten(liste, eintrag.Name, ordner, daten, delegate { return kopie; }, tiefe);
        }
    }

    static void Verarbeiten(List<Paket> liste, string name, string ordner, byte[] daten, Func<byte[]> lesen, int tiefe)
    {
        PaketTyp typ = PaketTyp.Unbekannt; string grund = "";
        ZipArchive inner = null;
        try { inner = new ZipArchive(new MemoryStream(daten), ZipArchiveMode.Read); }
        catch { inner = null; }

        if (inner != null)
        {
            using (inner)
            {
                if (ErkennenAusZip(inner, out typ, out grund))
                {
                    liste.Add(NeuesPaket(name, ordner, typ, grund, daten, lesen));
                    return;
                }
                // Kein Paket, aber weitere ZIPs darin (z. B. gezippter Download in ZIP)?
                bool hatZips = inner.Entries.Any(e => e.FullName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
                if (hatZips && tiefe < 3)
                {
                    string p = ordner.Length > 0 ? ordner + "/" + name : name;
                    ContainerDurchsuchen(liste, inner, p, null, tiefe + 1);
                    return;
                }
            }
        }
        // Inhalt nicht eindeutig -> nach Ordnernamen
        typ = AusOrdnername(ordner);
        grund = typ == PaketTyp.Unbekannt ? "nicht erkannt" : "Ordnername";
        liste.Add(NeuesPaket(name, ordner, typ, grund, daten, lesen));
    }

    static Paket NeuesPaket(string name, string ordner, PaketTyp typ, string grund, byte[] daten, Func<byte[]> lesen)
    {
        var p = new Paket();
        p.Name = name; p.Herkunft = ordner; p.Typ = typ; p.Grund = grund; p.Lesen = lesen;
        p.Hash = Sha256(daten);
        // Widerspruch zwischen Ordnername und Inhalt melden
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
        var erg = new KopierErgebnis();
        var schonGeschrieben = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // Zielpfad -> Hash
        int i = 0;
        foreach (var p in pakete)
        {
            i++;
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
                    string vorhanden = Sha256(File.ReadAllBytes(ziel));
                    if (vorhanden == p.Hash)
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
                File.WriteAllBytes(tmp, p.Lesen());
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

    static byte[] EintragLesen(ZipArchiveEntry e)
    {
        using (var s = e.Open())
        using (var ms = new MemoryStream())
        {
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    static string RelativerOrdner(string basis, string datei)
    {
        string b = Path.GetFullPath(basis).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        string d = Path.GetDirectoryName(Path.GetFullPath(datei)) + Path.DirectorySeparatorChar;
        string rel = d.StartsWith(b, StringComparison.OrdinalIgnoreCase) ? d.Substring(b.Length) : d;
        return rel.Replace('\\', '/').TrimEnd('/');
    }

    public static string Sha256(byte[] daten)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(daten)).Replace("-", "").ToLowerInvariant();
    }
}
