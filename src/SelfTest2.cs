// Self-test, second half: a made-up "friend's PC" in a folder, the list editor, both languages and the first start.
// Also draws the pictures used in the help files. Only closes processes it started itself.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScLauncher
{
    static class SelfTest2
    {
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Native.EnumProc p, IntPtr l);
        static readonly StringBuilder rows = new StringBuilder(); static int no, failed; static string dir;

        static void Check(string name, bool ok, string detail) { no++; if (!ok) failed++; rows.AppendLine(string.Format("| F{0:00} | {1} | {2} | {3} |", no, ok ? "PASS" : "FAIL", name, detail.Replace("|", "/").Replace("\r", "").Replace("\n", " "))); }
        static bool Until(int ms, Func<bool> f) { DateTime end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { if (f()) return true; Thread.Sleep(50); } return f(); }
        static void Put(string rel) { string f = dir + "\\pc\\" + rel; Directory.CreateDirectory(Path.GetDirectoryName(f)); File.Copy(Application.ExecutablePath, f, true); }
        static string Names(List<AppEntry> l) { List<string> n = new List<string>(); foreach (AppEntry a in l) n.Add(a.Name); return string.Join(", ", n.ToArray()); }

        static IntPtr Window(int pid, string starts)
        {
            IntPtr f = IntPtr.Zero;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l) { uint p; Native.GetWindowThreadProcessId(h, out p); if (p == pid && Native.IsWindowVisible(h) && Native.Title(h).StartsWith(starts)) { f = h; return false; } return true; }, IntPtr.Zero);
            return f;
        }
        static IntPtr Child(IntPtr w, string text) { IntPtr f = IntPtr.Zero; EnumChildWindows(w, delegate(IntPtr h, IntPtr l) { if (Native.Title(h) == text) { f = h; return false; } return true; }, IntPtr.Zero); return f; }

        public static int Run(string folder)
        {
            dir = Path.GetFullPath(folder); Directory.CreateDirectory(dir);
            try { Tests(); } catch (Exception x) { Check("self-test ran to the end", false, x.ToString()); }
            finally
            {
                foreach (string n in new string[] { "FriendCopy", "RSI Launcher", "VoiceAttack" }) foreach (Process p in Process.GetProcessesByName(n)) using (p)
                { string i = Native.ImagePath(p.Id); if (i != null && i.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) try { p.Kill(); p.WaitForExit(3000); } catch { } }
            }
            File.WriteAllText(dir + "\\test-summary.md", "# ScLauncher - " + (failed == 0 ? "PASS" : "FAIL") + "\r\nRun: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  Admin: " +
                new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator) + "  Script: " + Application.ExecutablePath + "\r\n\r\n| Test | Result | Name | Detail |\r\n|---|---|---|---|\r\n" + rows);
            return failed == 0 ? 0 : 1;
        }

        static void Tests()
        {
            // A friend's PC: RSI Launcher on another drive, VoiceAttack from Steam, no FFB-Bridge, two Spooner versions
            Put("DriveX\\Games\\RSI Launcher\\RSI Launcher.exe"); Put("Steam\\steamapps\\common\\VoiceAttack 2\\VoiceAttack.exe"); Put("Local\\Discord\\Update.exe");
            Put("DriveC\\Tools\\SpoonerSystems-Beta-0.1.9\\bin\\SpoonerSystems.exe"); Put("DriveC\\Tools\\SpoonerSystems-Beta-0.1.10\\bin\\SpoonerSystems.exe");
            Put("DriveC\\Program Files\\Eyeware\\BeamEyeTracker\\ThirdParty\\opentrack.exe"); Put("DriveX\\odd place\\TrackIR5.exe");
            Directory.CreateDirectory(dir + "\\pc\\Shortcuts");
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic lk = sh.CreateShortcut(dir + "\\pc\\Shortcuts\\TrackIR 5.lnk"); lk.TargetPath = dir + "\\pc\\DriveX\\odd place\\TrackIR5.exe"; lk.Save();
            FindOptions fake = FindOptions.Fake(dir + "\\pc"); List<AppEntry> f = Finder.Find(fake);
            Check("finds apps on other drives, in Steam and by shortcut", Names(f) == "TrackIR, VoiceAttack, SpoonerSystems, Discord, RSI Launcher", Names(f));
            Check("takes the newest of several versions", f.Exists(delegate(AppEntry a) { return a.Name == "SpoonerSystems" && a.Path.Contains("0.1.10"); }), "");
            Check("only the RSI Launcher is ticked at first", f.TrueForAll(delegate(AppEntry a) { return a.Auto == a.IsLauncher; }), "");
            Check("empty PC gives an empty list, no error", Finder.Find(FindOptions.Fake(dir + "\\nothing-here")).Count == 0, "");
            Check("Discord is recognised by its own process name", f.Exists(delegate(AppEntry a) { return a.Name == "Discord" && a.ProcName == "Discord" && a.Args.Contains("--processStart"); }), "");
            string moved = Finder.Relocate(dir + "\\pc\\DriveC\\Tools\\SpoonerSystems-Beta-0.1.7\\bin\\SpoonerSystems.exe", fake);
            Check("finds an app again after its version folder changed", moved != null && moved.Contains("0.1.10"), "");
            Check("does not invent a new place for an unknown app", Finder.Relocate(dir + "\\pc\\DriveC\\Gone\\nothing.exe", fake) == null, "");

            // A version 1.0 list with comments goes through the editor
            string old = dir + "\\old.ini";
            File.WriteAllLines(old, new string[] { "# my own note", "[panel]", "collapsed = no", "", "# about one", "[One]", "path = %LOCALAPPDATA%\\one.exe", "auto = yes", "", "[RSI Launcher]", "path = X:\\RSI Launcher.exe", "auto = yes", "launcher = yes", "", "[Two]", "path = X:\\two.exe", "auto = no", "readytimeout = 20" });
            L.Tr = false;
            using (ListEditor e = new ListEditor(Config.Load(old), false, fake))
            {
                e.StartPosition = FormStartPosition.Manual; e.Location = new Point(60, 60); e.Show(); Application.DoEvents(); e.AddFile(dir + "\\pc\\DriveX\\odd place\\TrackIR5.exe"); e.SelectApp("TrackIR"); e.MoveSelected(-1); e.SelectApp("One"); e.RemoveSelected(); e.SaveList();
            }
            Config c = Config.Load(old); string t = File.ReadAllText(old);
            Check("editor: add, move, remove and save", Names(c.Apps) == "TrackIR, Two, RSI Launcher", Names(c.Apps));
            Check("editor keeps other settings and notes, and a .bak", t.Contains("# my own note") && c.Find("Two").ReadyTimeout == 20 && File.Exists(old + ".bak") && File.ReadAllText(old + ".bak").Contains("[One]"), "");
            File.WriteAllLines(old, new string[] { "[One]", "path = %LOCALAPPDATA%\\one.exe", "auto = yes" }); c = Config.Load(old); c.Set("panel", "language", "tr"); c = Config.Load(old);
            Check("language is saved, and %names% in paths stay as written", c.Language == "tr" && File.ReadAllText(old).Contains("%LOCALAPPDATA%\\one.exe"), "");
            Check("a user folder is written as a %name%", Config.Short(Environment.GetEnvironmentVariable("LOCALAPPDATA") + "\\x\\y.exe") == "%LOCALAPPDATA%\\x\\y.exe", "");

            // First start on that PC, driven through the real program in Turkish
            string app = dir + "\\FriendCopy.exe", ini = dir + "\\first\\apps.ini"; Directory.CreateDirectory(dir + "\\first"); File.Copy(Application.ExecutablePath, app, true);
            foreach (string x in new string[] { ini, ini + ".bak" }) if (File.Exists(x)) File.Delete(x);
            ProcessStartInfo si = new ProcessStartInfo(app, "-config \"" + ini + "\" -fakepc \"" + dir + "\\pc\" -culture tr-TR -nostart"); si.UseShellExecute = false;
            using (Process p = Process.Start(si))
            {
                IntPtr w = IntPtr.Zero; bool open = Until(8000, delegate { w = Window(p.Id, "SC Launcher - uygulamalar"); return w != IntPtr.Zero; });
                IntPtr b = Child(w, "Kaydet ve ba\u015Flat");
                Check("first start opens the choice window, in Turkish on a Turkish PC", open && b != IntPtr.Zero, "");
                Check("nothing is written before Save", !File.Exists(ini), "");
                Native.PostMessage(b, 0xF5, IntPtr.Zero, IntPtr.Zero);
                Check("Save writes the list and opens the panel", Until(8000, delegate { return File.Exists(ini) && Window(p.Id, Panel.PanelTitle) != IntPtr.Zero; }), "");
                Check("the saved list has only what this PC has", File.Exists(ini) && Names(Config.Load(ini).Apps) == "TrackIR, VoiceAttack, SpoonerSystems, Discord, RSI Launcher", "");
                try { p.Kill(); p.WaitForExit(3000); } catch { }
            }
            File.Delete(ini);
            using (Process p = Process.Start(new ProcessStartInfo(app, "-config \"" + ini + "\" -fakepc \"" + dir + "\\nothing-here\" -culture en-US -nostart") { UseShellExecute = false }))
            {
                IntPtr w = IntPtr.Zero; bool open = Until(8000, delegate { w = Window(p.Id, "SC Launcher - choose"); return w != IntPtr.Zero; });
                bool hint = Child(w, "The RSI Launcher was not found. Click \"Add app...\" and pick RSI Launcher.exe.") != IntPtr.Zero;
                Native.PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero); bool gone = p.WaitForExit(5000);
                Check("no RSI Launcher: says so; closing the window writes nothing", open && hint && gone && !File.Exists(ini), "");
                if (!gone) p.Kill();
            }
            Pictures();
            Check("help pictures drawn in both languages", File.Exists(dir + "\\panel-en.png") && File.Exists(dir + "\\panel-tr.png") && File.Exists(dir + "\\setup-en.png") && File.Exists(dir + "\\setup-tr.png"), "");
        }

        // Invented example paths, so the pictures show nobody's real folders.
        static void Pictures()
        {
            string demo = dir + "\\demo.ini"; Config n = Config.New(demo);
            string[] d = { "FFB-Bridge|C:\\Apps\\FFB-Bridge\\FfbBridge.Desktop.exe|1", "MOZA Cockpit|C:\\Program Files (x86)\\MOZA Cockpit\\MOZA Cockpit.exe|0", "VoiceAttack|D:\\Games\\VoiceAttack\\VoiceAttack.exe|1", "GameGlass Hub|C:\\Apps\\GameGlass Hub\\GameGlass Hub.exe|1", "Discord|C:\\Apps\\Discord\\Discord.exe|0", "RSI Launcher|D:\\Games\\RSI Launcher\\RSI Launcher.exe|1" };
            foreach (string s in d) { string[] q = s.Split('|'); AppEntry e = Finder.FromFile(q[1]); e.Name = q[0]; e.Raw[0] = "[" + q[0] + "]"; Config.SetKey(e.Raw, "auto", q[2] == "1" ? "yes" : "no"); n.Apps.Add(e); }
            n.Save();
            foreach (bool tr in new bool[] { false, true })
            {
                L.Tr = tr; string x = tr ? "tr" : "en"; Config c = Config.Load(demo);
                c.Apps[0].Running = c.Apps[5].Running = true; c.Apps[2].Busy = true; c.Apps[3].Error = "x";
                using (Panel p = new Panel(c, false, null, null)) p.Picture(dir + "\\panel-" + x + ".png", 2f, false);
                using (Panel p = new Panel(c, false, null, null)) p.Picture(dir + "\\tab-" + x + ".png", 2f, true);
                using (ListEditor e = new ListEditor(Config.Load(demo), false, FindOptions.Fake(dir + "\\nothing-here")))
                {
                    e.StartPosition = FormStartPosition.Manual; e.Location = new Point(60, 60); e.Show(); e.PlainColors(); Application.DoEvents(); Thread.Sleep(150); Application.DoEvents();
                    using (Bitmap b = new Bitmap(e.Width, e.Height)) { e.DrawToBitmap(b, new Rectangle(0, 0, e.Width, e.Height)); b.Save(dir + "\\setup-" + x + ".png", System.Drawing.Imaging.ImageFormat.Png); }
                }
            }
        }
    }
}
