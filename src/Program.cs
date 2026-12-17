using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

static class App
{
    // Interner Name: NIE ändern (Ordner, Registry). Umbenennen nur über DisplayName.
    public const string AppName = "TruckCom-Sortierer";
    public const string DisplayName = "TruckCom Paket-Sortierer";
    public const string ExeName = "TruckCom-Sortierer.exe";
    public const string Repo = "benjaminstockey-a11y/truckcom-sortierer";
    const string Urheber = "Entwickelt von Benjamin Stockey";

    public static string InstallDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName); }
    }
    public static string InstalledExe { get { return Path.Combine(InstallDir, ExeName); } }
    public static string DataDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName); }
    }
    public static string CurrentExe { get { return Assembly.GetExecutingAssembly().Location; } }

    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2

        var argListe = new List<string>(args);
        if (argListe.Contains("--urheber"))
        {
            MessageBox.Show(DisplayName + " " + AppVersion.Text + "\n\n" + Urheber, DisplayName);
            return;
        }
        if (argListe.Contains("--uninstall")) { Installer.Deinstallieren(); return; }
        if (argListe.Contains("--adminkanal"))
        {
            var e = Einstellungen.Laden();
            e.Adminkanal = !e.Adminkanal; e.Speichern();
            MessageBox.Show("Adminkanal (Testversionen) ist jetzt " + (e.Adminkanal ? "AN" : "AUS") + ".", DisplayName);
            return;
        }

        bool installiert = string.Equals(Path.GetFullPath(CurrentExe), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);
        if (!installiert && !argListe.Contains("--portable"))
        {
            Installer.Installieren();
            return;
        }

        Installer.AltlastenEntfernen();
        Installer.SymboleAuffrischenFallsNoetig();
        string quelle = null;
        foreach (var a in args) if (!a.StartsWith("--")) { quelle = a; break; }
        bool hintergrund = argListe.Contains("--hintergrund");

        // Nur eine Instanz je Windows-Sitzung (Remote-Server: jeder Benutzer hat seine eigene).
        bool neu;
        using (var mutex = new System.Threading.Mutex(true, "Local\\" + AppName + "-Instanz", out neu))
        {
            if (!neu)
            {
                // Nach einem Update kurz warten, bis die alte Instanz beendet ist
                bool frei = false;
                if (argListe.Contains("--nach-update"))
                {
                    try { frei = mutex.WaitOne(15000); } catch (System.Threading.AbandonedMutexException) { frei = true; }
                }
                if (!frei)
                {
                    if (!hintergrund) Einzelinstanz.AndereZeigen();
                    return;
                }
            }
            Application.Run(new MainForm(quelle, hintergrund));
        }
    }
}

// ---------------- Einstellungen (%APPDATA%\TruckCom-Sortierer) ----------------

class Einstellungen
{
    public string ZielBT = "";
    public string ZielWS = "";
    public string LetzteQuelle = "";
    public bool Unterordner = false;
    public bool Ersetzen = false;
    public bool Adminkanal = false;
    public bool Ueberwachen = true;
    public bool ToyotaAuto = true;
    public string SymbolVersion = "";
    public DateTime LetztePruefung = DateTime.MinValue;
    public string LetztePruefungText = "";
    public bool HinweisHintergrundGezeigt = false;
    // Gemerkte Zuordnungen: Ordner in der Quelle -> Typ (für Pakete, die nicht am Inhalt erkennbar sind)
    public Dictionary<string, PaketTyp> Regeln = new Dictionary<string, PaketTyp>(StringComparer.OrdinalIgnoreCase);

    static string Datei { get { return Path.Combine(App.DataDir, "einstellungen.txt"); } }

    public static Einstellungen Laden()
    {
        var e = new Einstellungen();
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        e.ZielBT = Path.Combine(desktop, "TruckCom Pakete", "TruckCom ToyotaBT");
        e.ZielWS = Path.Combine(desktop, "TruckCom Pakete", "TruckCom Warehouse Service");
        try
        {
            if (File.Exists(Datei))
            {
                foreach (var zeile in File.ReadAllLines(Datei, Encoding.UTF8))
                {
                    int i = zeile.IndexOf('=');
                    if (i <= 0) continue;
                    string k = zeile.Substring(0, i), v = zeile.Substring(i + 1);
                    switch (k)
                    {
                        case "ZielBT": e.ZielBT = v; break;
                        case "ZielWS": e.ZielWS = v; break;
                        case "LetzteQuelle": e.LetzteQuelle = v; break;
                        case "Unterordner": e.Unterordner = v == "1"; break;
                        case "Ersetzen": e.Ersetzen = v == "1"; break;
                        case "Adminkanal": e.Adminkanal = v == "1"; break;
                        case "Ueberwachen": e.Ueberwachen = v == "1"; break;
                        case "ToyotaAuto": e.ToyotaAuto = v == "1"; break;
                        case "SymbolVersion": e.SymbolVersion = v; break;
                        case "LetztePruefung": { long t; if (long.TryParse(v, out t)) e.LetztePruefung = new DateTime(t); break; }
                        case "LetztePruefungText": e.LetztePruefungText = v; break;
                        case "HinweisHintergrund": e.HinweisHintergrundGezeigt = v == "1"; break;
                        case "Regel":
                            {
                                int j = v.IndexOf('|');
                                if (j > 0)
                                {
                                    string t = v.Substring(0, j), ordner = v.Substring(j + 1);
                                    if (t == "BT") e.Regeln[ordner] = PaketTyp.ToyotaBT;
                                    else if (t == "WS") e.Regeln[ordner] = PaketTyp.WarehouseService;
                                }
                                break;
                            }
                    }
                }
            }
        }
        catch { }
        return e;
    }

    public void Speichern()
    {
        try
        {
            Directory.CreateDirectory(App.DataDir);
            var zeilen = new List<string> {
                "ZielBT=" + ZielBT, "ZielWS=" + ZielWS, "LetzteQuelle=" + LetzteQuelle,
                "Unterordner=" + (Unterordner ? "1" : "0"), "Ersetzen=" + (Ersetzen ? "1" : "0"),
                "Adminkanal=" + (Adminkanal ? "1" : "0"),
                "Ueberwachen=" + (Ueberwachen ? "1" : "0"),
                "ToyotaAuto=" + (ToyotaAuto ? "1" : "0"),
                "SymbolVersion=" + SymbolVersion,
                "LetztePruefung=" + LetztePruefung.Ticks,
                "LetztePruefungText=" + LetztePruefungText,
                "HinweisHintergrund=" + (HinweisHintergrundGezeigt ? "1" : "0") };
            foreach (var r in Regeln)
                zeilen.Add("Regel=" + (r.Value == PaketTyp.ToyotaBT ? "BT" : "WS") + "|" + r.Key);
            File.WriteAllLines(Datei, zeilen.ToArray(), Encoding.UTF8);
        }
        catch { }
    }
}

// ---------------- Selbst-Installation ----------------

static class Installer
{
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + App.AppName;

    public static void Installieren()
    {
        bool update = File.Exists(App.InstalledExe);
        string frage = update
            ? App.DisplayName + " ist bereits installiert.\n\nJetzt auf Version " + AppVersion.Text + " aktualisieren?"
            : App.DisplayName + " (Version " + AppVersion.Text + ") jetzt installieren?\n\nEs werden Verknüpfungen auf dem Desktop und im Startmenü angelegt. Adminrechte sind nicht nötig.";
        if (MessageBox.Show(frage, App.DisplayName + " - Setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        try
        {
            EigeneInstanzBeenden();
            Directory.CreateDirectory(App.InstallDir);
            ExeErsetzen(App.CurrentExe, App.InstalledExe);
            VerknuepfungenAnlegen();
            RegistryEintragen();
            Process.Start(App.InstalledExe);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Installation fehlgeschlagen:\n" + ex.Message, App.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // Laufende EXE nicht überschreiben: alte zu *.old umbenennen, neue an ihren Platz.
    public static void ExeErsetzen(string neueDatei, string ziel)
    {
        string tmp = ziel + ".tmp";
        File.Copy(neueDatei, tmp, true);
        if (File.Exists(ziel))
        {
            string alt = ziel + ".old";
            try { if (File.Exists(alt)) File.Delete(alt); } catch { alt = ziel + "." + DateTime.Now.Ticks + ".old"; }
            File.Move(ziel, alt);
        }
        File.Move(tmp, ziel);
    }

    public static void AltlastenEntfernen()
    {
        try
        {
            foreach (var f in Directory.GetFiles(App.InstallDir, "*.old")) { try { File.Delete(f); } catch { } }
            foreach (var f in Directory.GetFiles(App.InstallDir, "*.tmp")) { try { File.Delete(f); } catch { } }
        }
        catch { }
    }

    // Nur die eigene Instanz (gleiche Windows-Sitzung, gleicher Pfad) beenden – wichtig auf dem Remote-Server.
    static void EigeneInstanzBeenden()
    {
        int sitzung = Process.GetCurrentProcess().SessionId;
        int ich = Process.GetCurrentProcess().Id;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(App.ExeName)))
        {
            try
            {
                if (p.Id == ich || p.SessionId != sitzung) continue;
                string pfad = p.MainModule.FileName;
                if (!string.Equals(pfad, App.InstalledExe, StringComparison.OrdinalIgnoreCase)) continue;
                p.CloseMainWindow();
                if (!p.WaitForExit(3000)) { p.Kill(); p.WaitForExit(3000); }
            }
            catch { }
        }
    }

    static string DesktopLink
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), App.DisplayName + ".lnk"); }
    }
    static string StartmenueLink
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), App.DisplayName + ".lnk"); }
    }

    static void VerknuepfungenAnlegen()
    {
        Verknuepfung(DesktopLink);
        Verknuepfung(StartmenueLink);
    }

    // Über WScript.Shell (COM) – ohne PowerShell (Sophos).
    static void Verknuepfung(string lnk)
    {
        try
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object link = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
            Type lt = link.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { App.InstalledExe });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { App.InstallDir });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { App.InstalledExe + ",0" });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "TruckCom-Pakete sortieren" });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
        catch { }
    }

    static void RegistryEintragen()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", App.DisplayName);
            k.SetValue("DisplayVersion", AppVersion.Text);
            k.SetValue("DisplayIcon", App.InstalledExe + ",0");
            k.SetValue("Publisher", App.DisplayName);
            k.SetValue("InstallLocation", App.InstallDir);
            k.SetValue("UninstallString", "\"" + App.InstalledExe + "\" --uninstall");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }

    public static void RegistryVersionAktualisieren()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey, true))
                if (k != null) k.SetValue("DisplayVersion", AppVersion.Text);
        }
        catch { }
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll")]
    static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    // Nach einem Update mit neuem Symbol: Verknüpfungen neu anlegen und Windows-Symbolspeicher auffrischen
    public static void SymboleAuffrischenFallsNoetig()
    {
        try
        {
            bool installiert = string.Equals(Path.GetFullPath(App.CurrentExe), Path.GetFullPath(App.InstalledExe), StringComparison.OrdinalIgnoreCase);
            if (!installiert) return;
            var e = Einstellungen.Laden();
            if (e.SymbolVersion == AppVersion.Text) return;
            foreach (var lnk in new[] { DesktopLink, StartmenueLink })
            {
                // Nur vorhandene Verknüpfungen erneuern (vom Benutzer gelöschte nicht wieder anlegen)
                if (!File.Exists(lnk)) continue;
                try { File.Delete(lnk); } catch { }
                Verknuepfung(lnk);
            }
            RegistryVersionAktualisieren();
            SHChangeNotify(0x08000000, 0x1000, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED: Symbole neu laden
            try
            {
                var psi = new ProcessStartInfo("ie4uinit.exe", "-show") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden };
                Process.Start(psi);
            }
            catch { }
            e.SymbolVersion = AppVersion.Text;
            e.Speichern();
        }
        catch { }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    // Mit Windows im Hintergrund starten (nur für die Download-Überwachung)
    public static void Autostart(bool an)
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (k == null) return;
                if (an) k.SetValue(App.AppName, "\"" + App.InstalledExe + "\" --hintergrund");
                else if (k.GetValue(App.AppName) != null) k.DeleteValue(App.AppName, false);
            }
        }
        catch { }
    }

    public static void Deinstallieren()
    {
        if (MessageBox.Show(App.DisplayName + " wirklich deinstallieren?", App.DisplayName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        bool datenWeg = MessageBox.Show("Auch die Einstellungen (Zielordner) löschen?\n\nDie bereits kopierten Pakete bleiben in jedem Fall erhalten.",
                App.DisplayName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        try { File.Delete(DesktopLink); } catch { }
        try { File.Delete(StartmenueLink); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey); } catch { }
        Autostart(false);
        if (datenWeg) { try { Directory.Delete(App.DataDir, true); } catch { } }
        // Die laufende EXE kann sich nicht selbst löschen -> per cmd kurz danach entfernen
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + App.InstallDir + "\"");
            psi.WindowStyle = ProcessWindowStyle.Hidden; psi.CreateNoWindow = true;
            Process.Start(psi);
        }
        catch { }
        MessageBox.Show(App.DisplayName + " wurde deinstalliert.", App.DisplayName);
    }
}

// ---------------- Updates über GitHub-Release (version.json) ----------------

class UpdateInfo { public string Version, Url, Sha256, Text; }

static class Updater
{
    static string VersionJsonUrl(bool admin)
    {
        return admin
            ? "https://github.com/" + App.Repo + "/releases/download/adminkanal/version.json"
            : "https://github.com/" + App.Repo + "/releases/latest/download/version.json";
    }

    public static UpdateInfo Pruefen(bool admin)
    {
        UpdateInfo beste = null;
        foreach (bool kanal in admin ? new[] { true, false } : new[] { false })
        {
            try
            {
                string json;
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers[HttpRequestHeader.UserAgent] = App.AppName;
                    json = wc.DownloadString(VersionJsonUrl(kanal));
                }
                var info = new UpdateInfo();
                info.Version = Feld(json, "version");
                info.Url = Feld(json, "url");
                info.Sha256 = (Feld(json, "sha256") ?? "").ToLowerInvariant();
                info.Text = Feld(json, "notes") ?? "";
                if (info.Version == null || info.Url == null) continue;
                if (Vergleiche(info.Version, AppVersion.Text) <= 0) continue;
                if (beste == null || Vergleiche(info.Version, beste.Version) > 0) beste = info;
            }
            catch { }
        }
        return beste;
    }

    public static void Installieren(UpdateInfo info, bool neuStarten, string startArgumente = "")
    {
        if (!info.Url.StartsWith("https://github.com/" + App.Repo + "/", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Ungültige Download-Adresse.");
        byte[] daten;
        using (var wc = new WebClient())
        {
            wc.Headers[HttpRequestHeader.UserAgent] = App.AppName;
            daten = wc.DownloadData(info.Url);
        }
        if (daten.Length < 2 || daten[0] != (byte)'M' || daten[1] != (byte)'Z') throw new Exception("Download ist keine Programmdatei.");
        if (Sortierer.Sha256(daten) != info.Sha256) throw new Exception("Prüfsumme stimmt nicht - Update abgebrochen.");

        string neu = App.InstalledExe + ".download";
        File.WriteAllBytes(neu, daten);
        Installer.ExeErsetzen(neu, App.InstalledExe);
        try { File.Delete(neu); } catch { }
        Installer.RegistryVersionAktualisieren();
        if (neuStarten) Process.Start(App.InstalledExe, ("--nach-update " + startArgumente).Trim());
    }

    static string Feld(string json, string name)
    {
        var m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
        if (!m.Success) return null;
        return Regex.Unescape(m.Groups[1].Value);
    }

    // "1.2.3" / "1.2.3-test.4"
    public static int Vergleiche(string a, string b)
    {
        int[] x = Teile(a), y = Teile(b);
        for (int i = 0; i < 4; i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]);
        return 0;
    }

    static int[] Teile(string v)
    {
        var r = new int[4];
        string haupt = v, test = null;
        int t = v.IndexOf("-test.", StringComparison.OrdinalIgnoreCase);
        if (t >= 0) { haupt = v.Substring(0, t); test = v.Substring(t + 6); }
        var p = haupt.TrimStart('v').Split('.');
        for (int i = 0; i < 3 && i < p.Length; i++) int.TryParse(p[i], out r[i]);
        // Endversion zählt höher als jede Testversion derselben Nummer
        int n;
        r[3] = test == null ? int.MaxValue : (int.TryParse(test, out n) ? n : 0);
        return r;
    }
}

// Zweiter Start: vorhandenes Fenster nach vorne holen statt zweite Instanz
static class Einzelinstanz
{
    static string Name { get { return "Local\\" + App.AppName + "-Zeigen"; } }

    public static void AndereZeigen()
    {
        try
        {
            using (var ev = System.Threading.EventWaitHandle.OpenExisting(Name)) ev.Set();
        }
        catch { }
    }

    public static System.Threading.EventWaitHandle Erstellen()
    {
        return new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, Name);
    }
}
