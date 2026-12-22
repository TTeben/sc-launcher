// Finds known Star Citizen companion apps on this PC. Read-only: shortcuts, installed programs, running programs, usual folders.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ScLauncher
{
    class FindOptions
    {
        public List<string> Shortcuts = new List<string>(), Drives = new List<string>(), Extra = new List<string>(), Steam = new List<string>();
        public string Local; public bool System;

        public static FindOptions Real()
        {
            FindOptions o = new FindOptions(); o.System = true;
            o.Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (Environment.SpecialFolder f in new Environment.SpecialFolder[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
                o.Shortcuts.Add(Environment.GetFolderPath(f));
            foreach (DriveInfo d in DriveInfo.GetDrives()) try { if (d.DriveType == DriveType.Fixed && d.IsReady) o.Drives.Add(d.Name.TrimEnd('\\')); } catch { }
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            o.Extra.Add(home + "\\Downloads"); o.Extra.Add(home + "\\Documents"); o.Extra.Add(home + "\\Desktop");
            try
            {
                string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (steam != null)
                {
                    steam = steam.Replace('/', '\\'); o.Steam.Add(steam);
                    string vdf = steam + "\\steamapps\\libraryfolders.vdf";
                    if (File.Exists(vdf)) foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"")) o.Steam.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                }
            }
            catch { }
            return o;
        }

        // A made-up PC inside one folder, for the self-test.
        public static FindOptions Fake(string dir)
        {
            FindOptions o = new FindOptions(); o.Local = dir + "\\Local"; o.Shortcuts.Add(dir + "\\Shortcuts"); o.Drives.Add(dir + "\\DriveC"); o.Drives.Add(dir + "\\DriveX"); o.Steam.Add(dir + "\\Steam");
            return o;
        }
    }

    static class Finder
    {
        class Known
        {
            public string Name, Shortcut, Needs = "", ReadyFile = "", ReadyText = "", Match = "", Proc = "", Args = "", Not; public string[] Exe = new string[0], Places = new string[0]; public bool Launcher;
            public Known(string name, string exe, params string[] places) { Name = name; if (exe.Length > 0) Exe = exe.Split('|'); Places = places; }
        }

        static List<Known> All()
        {
            List<Known> k = new List<Known>();
            Known f = new Known("FFB-Bridge", "FfbBridge.Desktop.exe", @"{local}\Programs\ffb-bridge\FfbBridge.Desktop.exe");
            f.ReadyFile = @"%LOCALAPPDATA%\ffb-bridge\last-session.log"; f.ReadyText = "moza-lifecycle|Ready|"; k.Add(f);
            Known m = new Known("MOZA Cockpit", "MOZA Cockpit.exe", @"{drive}\Program Files (x86)\MOZA Cockpit\MOZA Cockpit.exe"); m.Needs = "FFB-Bridge"; k.Add(m);
            k.Add(new Known("Beam Eye Tracker", "BeamEyeTracker.exe", @"{drive}\Program Files\Eyeware\BeamEyeTracker\BeamEyeTracker.exe"));
            Known o = new Known("opentrack", "opentrack.exe", @"{drive}\Program Files (x86)\opentrack\opentrack.exe", @"{drive}\Program Files\opentrack\opentrack.exe"); o.Match = "path"; o.Not = "\\ThirdParty\\"; k.Add(o);
            k.Add(new Known("TrackIR", "TrackIR5.exe|TrackIR.exe", @"{drive}\Program Files (x86)\TrackIR5\TrackIR5.exe", @"{drive}\Program Files (x86)\NaturalPoint\TrackIR5\TrackIR5.exe") { Not = "\\opentrack\\" });
            k.Add(new Known("Tobii", "") { Shortcut = "^Tobii (Game Hub|Ghost|Experience)" });
            k.Add(new Known("Joystick Gremlin", "joystick_gremlin.exe", @"{drive}\Program Files (x86)\H2ik\Joystick Gremlin\joystick_gremlin.exe"));
            k.Add(new Known("VoiceAttack", "VoiceAttack.exe", @"{drive}\Program Files (x86)\VoiceAttack\VoiceAttack.exe", @"{drive}\Program Files\VoiceAttack\VoiceAttack.exe", @"{drive}\Games\VoiceAttack\VoiceAttack.exe"));
            k.Add(new Known("GameGlass Hub", "GameGlass Hub.exe|GameGlass.exe", @"{local}\Programs\GameGlass Hub\GameGlass Hub.exe"));
            k.Add(new Known("SpoonerSystems", "SpoonerSystems.exe"));
            k.Add(new Known("Stream Deck", "StreamDeck.exe", @"{drive}\Program Files\Elgato\StreamDeck\StreamDeck.exe"));
            k.Add(new Known("OBS Studio", "obs64.exe", @"{drive}\Program Files\obs-studio\bin\64bit\obs64.exe"));
            k.Add(new Known("Discord", "", @"{local}\Discord\Update.exe") { Args = "--processStart Discord.exe", Proc = "Discord" });
            k.Add(new Known("RSI Launcher", "RSI Launcher.exe", @"{drive}\Program Files\Roberts Space Industries\RSI Launcher\RSI Launcher.exe", @"{drive}\Roberts Space Industries\RSI Launcher\RSI Launcher.exe", @"{drive}\Games\RSI Launcher\RSI Launcher.exe", @"{drive}\Games\Roberts Space Industries\RSI Launcher\RSI Launcher.exe") { Launcher = true });
            return k;
        }

        class Link { public string Name, Target; }

        static List<Link> Links(FindOptions o)
        {
            List<Link> r = new List<Link>(); dynamic shell = null;
            try { shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); } catch { return r; }
            foreach (string d in o.Shortcuts)
            {
                string[] files; try { files = Directory.Exists(d) ? Directory.GetFiles(d, "*.lnk", SearchOption.AllDirectories) : new string[0]; } catch { continue; }
                foreach (string f in files) try { Link l = new Link(); l.Name = Path.GetFileNameWithoutExtension(f); l.Target = (string)shell.CreateShortcut(f).TargetPath; if (!string.IsNullOrEmpty(l.Target)) r.Add(l); } catch { }
            }
            return r;
        }

        // Folders of installed programs, from the Windows list of installed programs.
        static List<string> Installed()
        {
            List<string> r = new List<string>();
            foreach (RegistryHive h in new RegistryHive[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (RegistryView v in new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 })
                    try
                    {
                        using (RegistryKey b = RegistryKey.OpenBaseKey(h, v)) using (RegistryKey u = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                        {
                            if (u == null) continue;
                            foreach (string n in u.GetSubKeyNames()) using (RegistryKey k = u.OpenSubKey(n))
                            {
                                if (k == null) continue;
                                string p = k.GetValue("InstallLocation") as string, i = k.GetValue("DisplayIcon") as string;
                                try { if (!string.IsNullOrEmpty(p)) r.Add(p.Trim('"').TrimEnd('\\')); if (!string.IsNullOrEmpty(i)) r.Add(Path.GetDirectoryName(i.Split(',')[0].Trim('"'))); } catch { }
                            }
                        }
                    }
                    catch { }
            return r;
        }

        static string[] Dirs(string d, string pattern) { try { return Directory.Exists(d) ? Directory.GetDirectories(d, pattern) : new string[0]; } catch { return new string[0]; } }

        public static List<AppEntry> Find(FindOptions o)
        {
            List<Link> links = Links(o); List<string> installed = o.System ? Installed() : new List<string>();
            List<AppEntry> found = new List<AppEntry>();
            foreach (Known k in All())
            {
                List<string> c = new List<string>();
                foreach (string exe in k.Exe)
                {
                    if (o.System) foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))) using (p) { string img = Native.ImagePath(p.Id); if (img != null) c.Add(img); }
                    foreach (Link l in links) if (l.Target.EndsWith("\\" + exe, StringComparison.OrdinalIgnoreCase)) c.Add(l.Target);
                    foreach (string d in installed) if (d != null) c.Add(d + "\\" + exe);
                    foreach (string s in o.Steam) foreach (string d in Dirs(s + "\\steamapps\\common", "*")) c.Add(d + "\\" + exe);
                }
                if (k.Shortcut != null) foreach (Link l in links) if (Regex.IsMatch(l.Name, k.Shortcut, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) && l.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) c.Add(l.Target);
                foreach (string p in k.Places) { if (p.StartsWith("{local}")) c.Add(p.Replace("{local}", o.Local)); else foreach (string d in o.Drives) c.Add(p.Replace("{drive}", d)); }
                if (k.Name == "SpoonerSystems")
                {
                    // Unzipped anywhere: look one and two folders deep, newest version first.
                    List<string> roots = new List<string>(o.Drives), hits = new List<string>(); roots.AddRange(o.Extra);
                    foreach (string root in roots)
                    {
                        string b = root + "\\"; hits.AddRange(Dirs(b, "SpoonerSystems*"));
                        foreach (string d in Dirs(b, "*")) hits.AddRange(Dirs(d, "SpoonerSystems*"));
                    }
                    hits.Sort(delegate(string x, string y) { return Newer(y, x); });
                    foreach (string h in hits) c.Add(h + "\\bin\\SpoonerSystems.exe");
                }
                foreach (string p in c)
                {
                    if (k.Not != null && p.IndexOf(k.Not, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    bool ok; try { ok = File.Exists(p); } catch { ok = false; }
                    if (!ok) continue;
                    found.Add(Entry(k.Name, p, k)); break;
                }
            }
            return found;
        }

        static AppEntry Entry(string name, string path, Known k)
        {
            AppEntry e = new AppEntry(); e.Name = name; e.Path = path; e.Raw.Add("[" + name + "]"); e.Raw.Add("path = " + Config.Short(path)); e.Raw.Add("auto = no");
            if (k != null)
            {
                if (k.Args.Length > 0) { e.Args = k.Args; e.Raw.Add("args = " + k.Args); }
                if (k.Proc.Length > 0) { e.ProcName = k.Proc; e.Raw.Add("process = " + k.Proc); }
                if (k.Match.Length > 0) { e.Match = k.Match; e.Raw.Add("match = " + k.Match); }
                if (k.Needs.Length > 0) { e.Needs = k.Needs; e.Raw.Add("needs = " + k.Needs); }
                if (k.ReadyFile.Length > 0) { e.ReadyFile = Environment.ExpandEnvironmentVariables(k.ReadyFile); e.ReadyText = k.ReadyText; e.Raw.Add("readyfile = " + k.ReadyFile); e.Raw.Add("readytext = " + k.ReadyText); }
                if (k.Launcher) { e.IsLauncher = true; e.Auto = true; Config.SetKey(e.Raw, "auto", "yes"); e.Raw.Add("launcher = yes"); }
            }
            return e;
        }

        // An entry for a program the user picked, with the right settings if it is a known one.
        public static AppEntry FromFile(string path)
        {
            foreach (Known k in All()) foreach (string x in k.Exe) if (string.Equals(Path.GetFileName(path), x, StringComparison.OrdinalIgnoreCase)) return Entry(k.Name, path, k);
            string n = null;
            try { if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
            if (string.IsNullOrEmpty(n) || n.Trim().Length == 0 || n.Length > 40) n = Path.GetFileNameWithoutExtension(path);
            return Entry(n.Replace("[", "(").Replace("]", ")").Trim(), path, null);
        }

        // Compares the numbers in two names: ...0.1.9 is older than ...0.1.10. Negative = a is older.
        public static int Newer(string a, string b)
        {
            MatchCollection x = Regex.Matches(Path.GetFileName(a), "[0-9]+"), y = Regex.Matches(Path.GetFileName(b), "[0-9]+");
            for (int i = 0; i < Math.Min(x.Count, y.Count); i++) { long p, q; long.TryParse(x[i].Value, out p); long.TryParse(y[i].Value, out q); if (p != q) return p < q ? -1 : 1; }
            return x.Count.CompareTo(y.Count);
        }

        // The program is gone: look for the same program in a sibling folder with another version number, then anywhere we know.
        public static string Relocate(string path, FindOptions o)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                while (dir != null && !Directory.Exists(dir))
                {
                    string parent = Path.GetDirectoryName(dir), gone = Path.GetFileName(dir);
                    if (parent != null && Directory.Exists(parent))
                    {
                        Match m = Regex.Match(gone, "^([^0-9]{3,})[0-9]");
                        if (m.Success)
                        {
                            List<string> c = new List<string>();
                            foreach (string d in Dirs(parent, m.Groups[1].Value + "*")) if (File.Exists(d + path.Substring(dir.Length))) c.Add(d);
                            c.Sort(Newer);
                            if (c.Count > 0) return c[c.Count - 1] + path.Substring(dir.Length);
                        }
                    }
                    dir = parent;
                }
            }
            catch { }
            foreach (AppEntry e in Find(o)) if (string.Equals(Path.GetFileName(e.Path), Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)) return e.Path;
            return null;
        }
    }
}
