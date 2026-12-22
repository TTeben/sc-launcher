// Languages, the app list file (apps.ini) and its editing without losing comments.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ScLauncher
{
    static class L
    {
        public static bool Tr;
        public static string T(string en, string tr) { return Tr ? tr : en; }
        public static void Set(string v) { Tr = v == "tr" || (v != "en" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr"); }
    }

    class Config
    {
        public string File, Language = "auto";
        public List<AppEntry> Apps = new List<AppEntry>();
        public List<string> PanelRaw = new List<string>();
        public bool Collapsed, CloseSelf, CloseApps; // what to do once the RSI Launcher has closed
        public int CloseDelay = 10; public string Game = "StarCitizen";
        public DateTime Stamp;

        static readonly string[] Header = {
            "# SC Launcher app list. Easiest to change with the \"Edit list\" button in the panel.",
            "# SC Launcher uygulama listesi. En kolayi paneldeki \"Duzenle\" dugmesini kullanmaktir.",
            "#",
            "# [Name]        shown in the panel; apps start from top to bottom, the RSI Launcher always last",
            "# path, args    the program and optional extra words for it; %LOCALAPPDATA% and similar names work",
            "# auto          yes = starts together with SC Launcher",
            "# process       the name to look for when the running program is called something else",
            "# match = path  tell apart two programs with the same file name",
            "# needs         wait until that app is ready before starting this one",
            "# readyfile / readytext / readytimeout",
            "#               the app is ready once this text is in this file; give up after so many seconds",
            "#",
            "# In [panel]:",
            "# closewithlauncher   yes = SC Launcher closes itself after the RSI Launcher has closed",
            "# closeapps           yes = the apps that SC Launcher opened are closed then too",
            "# closedelay          seconds to wait first, in case the RSI Launcher is only restarting (10)",
            "# game                nothing is closed while this program runs (StarCitizen)",
            "" };

        static bool Yes(string v) { v = v.Trim().ToLowerInvariant(); return v == "yes" || v == "true" || v == "1" || v == "on"; }

        public static Config New(string file)
        {
            Config c = new Config(); c.File = file; c.PanelRaw.AddRange(Header);
            c.PanelRaw.Add("[panel]"); c.PanelRaw.Add("collapsed = no"); c.PanelRaw.Add("language = auto"); c.PanelRaw.Add("closewithlauncher = no"); c.PanelRaw.Add("closeapps = no"); c.PanelRaw.Add("");
            return c;
        }

        public static Config Load(string file)
        {
            Config c = new Config(); c.File = file; c.Stamp = System.IO.File.GetLastWriteTimeUtc(file);
            AppEntry e = null; bool panel = false; List<string> raw = null, pending = new List<string>();
            foreach (string line in System.IO.File.ReadAllLines(file))
            {
                string s = line.Trim();
                if (s.Length == 0 || s[0] == '#' || s[0] == ';') { pending.Add(line); continue; }
                if (s[0] == '[' && s.EndsWith("]"))
                {
                    string n = s.Substring(1, s.Length - 2).Trim();
                    panel = n.ToLowerInvariant() == "panel"; e = null;
                    if (panel) raw = c.PanelRaw; else { e = new AppEntry(); e.Name = n; c.Apps.Add(e); raw = e.Raw; }
                    raw.AddRange(pending); pending.Clear(); raw.Add(line);
                    continue;
                }
                if (raw != null) { raw.AddRange(pending); pending.Clear(); raw.Add(line); }
                int i = s.IndexOf('=');
                if (i < 1) continue;
                string k = s.Substring(0, i).Trim().ToLowerInvariant(), v = s.Substring(i + 1).Trim();
                if (panel) { if (k == "collapsed") c.Collapsed = Yes(v); else if (k == "language") c.Language = v.ToLowerInvariant();
                    else if (k == "closewithlauncher") c.CloseSelf = Yes(v); else if (k == "closeapps") c.CloseApps = Yes(v); else if (k == "game") c.Game = v;
                    else if (k == "closedelay") { int d; if (int.TryParse(v, out d) && d >= 0) c.CloseDelay = d; }
                    continue; }
                if (e == null) continue;
                switch (k)
                {
                    case "path": e.Path = Environment.ExpandEnvironmentVariables(v.Trim('"')); break;
                    case "args": e.Args = Environment.ExpandEnvironmentVariables(v); break;
                    case "auto": e.Auto = Yes(v); break;
                    case "process": e.ProcName = v; break;
                    case "match": e.Match = v.ToLowerInvariant(); break;
                    case "needs": e.Needs = v; break;
                    case "readyfile": e.ReadyFile = Environment.ExpandEnvironmentVariables(v.Trim('"')); break;
                    case "readytext": e.ReadyText = v; break;
                    case "readytimeout": int t; if (int.TryParse(v, out t)) e.ReadyTimeout = t; break;
                    case "launcher": e.IsLauncher = Yes(v); break;
                }
            }
            if (raw != null) raw.AddRange(pending);
            if (c.PanelRaw.Count == 0) c.PanelRaw.AddRange(new string[] { "[panel]", "collapsed = no", "" });
            c.LauncherLast();
            return c;
        }

        // The launcher always goes last, whatever its place in the file.
        public void LauncherLast() { AppEntry l = Launcher(); if (l != null) { Apps.Remove(l); Apps.Add(l); } }
        public AppEntry Launcher() { foreach (AppEntry a in Apps) if (a.IsLauncher) return a; return null; }
        public AppEntry Find(string name) { foreach (AppEntry a in Apps) if (string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)) return a; return null; }

        // C:\Users\someone\AppData\Local\... is written as %LOCALAPPDATA%\... so a list never carries a user name for it.
        public static string Short(string path)
        {
            foreach (string v in new string[] { "LOCALAPPDATA", "APPDATA", "USERPROFILE" })
            {
                string d = Environment.GetEnvironmentVariable(v);
                if (!string.IsNullOrEmpty(d) && path.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase)) return "%" + v + "%" + path.Substring(d.Length);
            }
            return path;
        }

        // Changes or adds one "key = value" line in a section's lines.
        public static void SetKey(List<string> raw, string key, string value)
        {
            int head = 0, last = 0;
            for (int i = 0; i < raw.Count; i++)
            {
                string s = raw[i].Trim();
                if (s.StartsWith("[") && s.EndsWith("]")) { head = last = i; continue; }
                if (s.Length == 0 || s[0] == '#' || s[0] == ';' || s.IndexOf('=') < 1) continue;
                last = i;
                if (string.Equals(s.Substring(0, s.IndexOf('=')).Trim(), key, StringComparison.OrdinalIgnoreCase)) { raw[i] = key + " = " + value; return; }
            }
            raw.Insert(Math.Max(head, last) + 1, key + " = " + value);
        }

        void Write(List<string> lines)
        {
            string tmp = File + ".tmp";
            System.IO.File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(true));
            if (System.IO.File.Exists(File)) System.IO.File.Replace(tmp, File, File + ".bak"); else System.IO.File.Move(tmp, File);
            Stamp = System.IO.File.GetLastWriteTimeUtc(File);
        }

        // One value of one section, read fresh from the file so nothing else changes. Keeps the old file as .bak.
        public void Set(string section, string key, string value)
        {
            Config now = Load(File);
            List<string> raw = section == "panel" ? now.PanelRaw : now.Find(section) != null ? now.Find(section).Raw : null;
            if (raw == null) return;
            SetKey(raw, key, value); Write(now.Lines());
        }

        List<string> Lines()
        {
            List<string> all = new List<string>(PanelRaw);
            foreach (AppEntry a in Apps) { if (all.Count > 0 && all[all.Count - 1].Trim().Length > 0) all.Add(""); all.AddRange(a.Raw); }
            return all;
        }

        public void Save() { LauncherLast(); Write(Lines()); }
    }
}
