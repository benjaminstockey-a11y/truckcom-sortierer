using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Überwacht einen Ordner (Standard: Downloads) auf neue, FERTIG heruntergeladene ZIP-Dateien.
// Browser laden erst in *.crdownload / *.partial und benennen am Ende in *.zip um – das wird erkannt.
class DownloadWaechter : IDisposable
{
    public event Action<string> NeueZip;  // wird im Hintergrund-Thread ausgelöst

    FileSystemWatcher fsw;
    Timer timer;
    readonly object sperre = new object();
    readonly Dictionary<string, long> kandidaten = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase); // Pfad -> zuletzt gesehene Größe
    readonly Dictionary<string, DateTime> stabilSeit = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
    public string Ordner { get; private set; }

    public static string DownloadsOrdner()
    {
        try
        {
            IntPtr p;
            var id = new Guid("374DE290-123F-4565-9164-39C4925E467B"); // FOLDERID_Downloads
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out p) == 0)
            {
                string s = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
                if (!string.IsNullOrEmpty(s)) return s;
            }
        }
        catch { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    public void Start(string ordner)
    {
        Stop();
        if (!Directory.Exists(ordner)) return;
        Ordner = ordner;
        fsw = new FileSystemWatcher(ordner, "*.zip");
        fsw.IncludeSubdirectories = false;
        fsw.NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite;
        fsw.InternalBufferSize = 64 * 1024;
        fsw.Created += (s, e) => Merken(e.FullPath);
        fsw.Changed += (s, e) => Merken(e.FullPath);
        fsw.Renamed += (s, e) => Merken(e.FullPath);
        fsw.EnableRaisingEvents = true;
        timer = new Timer(Pruefen, null, 2000, 2000);
    }

    public void Stop()
    {
        if (fsw != null) { try { fsw.EnableRaisingEvents = false; fsw.Dispose(); } catch { } fsw = null; }
        if (timer != null) { try { timer.Dispose(); } catch { } timer = null; }
        lock (sperre) { kandidaten.Clear(); stabilSeit.Clear(); }
    }

    public bool Aktiv { get { return fsw != null; } }

    void Merken(string pfad)
    {
        if (!pfad.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return;
        lock (sperre)
        {
            kandidaten[pfad] = -1;
            stabilSeit.Remove(pfad);
        }
    }

    // Alle 2 s: Datei gilt als fertig, wenn ihre Größe 4 s lang gleich bleibt und kein Programm mehr hineinschreibt.
    void Pruefen(object _)
    {
        List<string> fertig = new List<string>();
        lock (sperre)
        {
            foreach (var pfad in kandidaten.Keys.ToList())
            {
                try
                {
                    var fi = new FileInfo(pfad);
                    if (!fi.Exists) { kandidaten.Remove(pfad); stabilSeit.Remove(pfad); continue; }
                    long g = fi.Length;
                    if (g == 0 || g != kandidaten[pfad]) { kandidaten[pfad] = g; stabilSeit[pfad] = DateTime.Now; continue; }
                    if ((DateTime.Now - stabilSeit[pfad]).TotalSeconds < 4) continue;
                    // Schreibt noch jemand? (Öffnen ohne Schreib-Teilen schlägt dann fehl)
                    using (new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.Read)) { }
                    kandidaten.Remove(pfad); stabilSeit.Remove(pfad);
                    fertig.Add(pfad);
                }
                catch (IOException) { /* noch in Benutzung -> später erneut */ }
                catch (UnauthorizedAccessException) { kandidaten.Remove(pfad); }
            }
        }
        foreach (var f in fertig)
        {
            var h = NeueZip;
            if (h != null) { try { h(f); } catch { } }
        }
    }

    // Schnelle Vorprüfung: Enthält die ZIP überhaupt Pakete (= weitere ZIPs)? Sonst ist es ein fremder Download.
    public static bool EnthaeltPakete(string pfad)
    {
        try
        {
            using (var fs = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                PaketTyp t; string g;
                if (Sortierer.ErkennenAusZip(zip, out t, out g)) return true; // einzelnes Paket
                return zip.Entries.Any(e => e.FullName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
            }
        }
        catch { return false; }
    }

    public void Dispose() { Stop(); }
}

// Merkt sich, welche Downloads schon verarbeitet wurden (Pfad + Größe + Zeit), damit nichts doppelt läuft.
static class Verarbeitet
{
    static string Datei { get { return Path.Combine(App.DataDir, "verarbeitet.txt"); } }
    static readonly object sperre = new object();

    static string Schluessel(string pfad)
    {
        var fi = new FileInfo(pfad);
        return fi.FullName.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
    }

    public static bool Schon(string pfad)
    {
        try
        {
            lock (sperre)
            {
                if (!File.Exists(Datei)) return false;
                string k = Schluessel(pfad);
                return File.ReadAllLines(Datei, Encoding.UTF8).Any(z => z == k);
            }
        }
        catch { return false; }
    }

    public static void Merken(string pfad)
    {
        try
        {
            lock (sperre)
            {
                Directory.CreateDirectory(App.DataDir);
                var zeilen = File.Exists(Datei) ? File.ReadAllLines(Datei, Encoding.UTF8).ToList() : new List<string>();
                zeilen.Add(Schluessel(pfad));
                if (zeilen.Count > 500) zeilen = zeilen.Skip(zeilen.Count - 500).ToList();
                File.WriteAllLines(Datei, zeilen.ToArray(), Encoding.UTF8);
            }
        }
        catch { }
    }
}
