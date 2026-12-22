// Self-test: runs the real program against stand-in apps and a stand-in launcher window.
// Everything lives in the folder it is given. It only closes processes it started itself.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScLauncher
{
    static class SelfTest
    {
        static readonly StringBuilder rows = new StringBuilder();
        static int no, failed;
        static string dir, ini, order, ready;

        static void Check(string name, bool ok, string detail)
        {
            no++; if (!ok) failed++;
            rows.AppendLine(string.Format("| T{0:00} | {1} | {2} | {3} |", no, ok ? "PASS" : "FAIL", name, detail.Replace("|", "/").Replace("\r", "").Replace("\n", " ")));
        }

        static bool Until(int ms, Func<bool> f) { DateTime end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { if (f()) return true; Thread.Sleep(40); } return f(); }

        // Processes whose program file is inside the test folder: ours, and nobody else's.
        static List<int> Mine(string exe)
        {
            List<int> r = new List<int>();
            foreach (Process p in Process.GetProcessesByName(exe)) using (p)
            {
                string img = Native.ImagePath(p.Id);
                if (img != null && img.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) r.Add(p.Id);
            }
            return r;
        }

        static void Kill(string exe) { foreach (int id in Mine(exe)) try { using (Process p = Process.GetProcessById(id)) { p.Kill(); p.WaitForExit(3000); } } catch { } }

        static IntPtr PanelWindow()
        {
            List<int> ids = Mine("PanelUnderTest"); IntPtr f = IntPtr.Zero;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l) { uint p; Native.GetWindowThreadProcessId(h, out p); if (ids.Contains((int)p) && Native.Title(h) == Panel.PanelTitle) { f = h; return false; } return true; }, IntPtr.Zero);
            return f;
        }

        static bool Beside(IntPtr panel, IntPtr launcher, bool right)
        {
            Native.RECT p; Native.GetWindowRect(panel, out p); Rectangle l = Native.Bounds(launcher);
            return Native.IsWindowVisible(panel) && Math.Abs(p.T - l.Top) <= 1 && (right ? Math.Abs(p.L - l.Right) <= 1 : Math.Abs(p.R - l.Left) <= 1);
        }

        static string Where(IntPtr panel, IntPtr launcher)
        {
            Native.RECT p; Native.GetWindowRect(panel, out p); Rectangle l = Native.Bounds(launcher);
            return string.Format("panel {0},{1}-{2},{3}; launcher {4},{5}-{6},{7}", p.L, p.T, p.R, p.B, l.Left, l.Top, l.Right, l.Bottom);
        }

        static void Click(IntPtr h, Rectangle r)
        {
            IntPtr lp = new IntPtr(((r.Top + r.Height / 2) << 16) | (r.Left + r.Width / 2));
            Native.PostMessage(h, 0x201, new IntPtr(1), lp); Native.PostMessage(h, 0x202, IntPtr.Zero, lp);
        }

        static void Move(IntPtr h, int x, int y, int w, int hh) { Native.SetWindowPos(h, IntPtr.Zero, x, y, w, hh, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER); }

        static void WriteConfig()
        {
            string log = " -log \"" + order + "\"";
            File.WriteAllLines(ini, new string[] {
                "# test list, this comment must survive", "[panel]", "collapsed = no", "",
                "[Launcher]", "launcher = yes", "auto = yes", "path = " + dir + "\\FakeLauncher.exe", "args = -standin Launcher -at 300,200,900,600" + log, "",
                "[Alpha]", "auto = yes", "path = " + dir + "\\StandAlpha.exe", "args = -standin Alpha -at 60,60,260,140 -readyfile \"" + ready + "\" -readytext IS-READY -readydelay 2500" + log, "readyfile = " + ready, "readytext = IS-READY", "readytimeout = 15", "",
                "[Needy]", "auto = yes", "needs = Alpha", "path = " + dir + "\\StandNeedy.exe", "args = -standin Needy -at 90,90,260,140" + log, "",
                "[Missing]", "auto = yes", "path = " + dir + "\\DoesNotExist.exe", "",
                "[Later]", "auto = no", "path = " + dir + "\\StandLater.exe", "args = -standin Later -at 120,120,260,140" + log
            }, new UTF8Encoding(true));
        }

        public static int Run(string folder)
        {
            dir = Path.GetFullPath(folder); Directory.CreateDirectory(dir);
            ini = dir + "\\apps.ini"; order = dir + "\\order.txt"; ready = dir + "\\ready.txt";
            string self = Application.ExecutablePath, app = dir + "\\PanelUnderTest.exe";
            string[] stand = { "FakeLauncher", "StandAlpha", "StandNeedy", "StandLater" };
            try
            {
                File.Copy(self, app, true); foreach (string s in stand) File.Copy(self, dir + "\\" + s + ".exe", true);
                WriteConfig(); File.WriteAllText(order, ""); File.WriteAllText(ready, "IS-READY from an older session");
                Tests(app);
            }
            catch (Exception x) { Check("self-test ran to the end", false, x.ToString()); }
            finally { Kill("PanelUnderTest"); foreach (string s in stand) Kill(s); }
            string sum = "# ScLauncher - " + (failed == 0 ? "PASS" : "FAIL") + "\r\nRun: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  Admin: " +
                new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator) + "  Script: " + self +
                "\r\n\r\n| Test | Result | Name | Detail |\r\n|---|---|---|---|\r\n" + rows;
            File.WriteAllText(dir + "\\test-summary.md", sum);
            return failed == 0 ? 0 : 1;
        }

        static void Tests(string app)
        {
            // Settings file
            Config c = Config.Load(ini);
            Check("launcher is moved to the end of the list", c.Apps.Count == 5 && c.Apps[4].IsLauncher && c.Apps[0].Name == "Alpha", "last: " + c.Apps[c.Apps.Count - 1].Name);
            c.Set("Later", "auto", "yes"); bool on = Config.Load(ini).Find("Later").Auto; c.Set("Later", "auto", "no");
            string text = File.ReadAllText(ini);
            Check("changing one setting keeps comments and other lines, and a .bak", on && !Config.Load(ini).Find("Later").Auto && text.Contains("this comment must survive") && text.Contains("needs = Alpha") && File.Exists(ini + ".bak"), "");

            // Placement rules, no windows needed
            bool right, over; Rectangle wa = new Rectangle(0, 0, 2560, 1400);
            Rectangle p1 = Panel.Place(new Rectangle(500, 100, 1300, 800), wa, 300, 400, 1f, out right, out over); bool a1 = right && !over && p1.X == 1800;
            Rectangle p2 = Panel.Place(new Rectangle(1200, 100, 1300, 800), wa, 300, 400, 1f, out right, out over); bool a2 = !right && !over && p2.Right == 1200;
            Rectangle p3 = Panel.Place(wa, wa, 300, 400, 1f, out right, out over); bool a3 = over && p3.Right == 2560 && p3.Y > 0;
            Rectangle p4 = Panel.Place(new Rectangle(-3500, 1200, 900, 600), new Rectangle(-3840, 0, 2560, 1400), 300, 400, 1f, out right, out over); bool a4 = p4.X == -2600 && p4.Bottom == 1400;
            Check("placement: right, left, maximized, second monitor", a1 && a2 && a3 && a4, a1 + " " + a2 + " " + a3 + " " + a4);

            // Dry run starts nothing
            string dry = dir + "\\dryrun.txt";
            using (Process p = Process.Start(app, "-config \"" + ini + "\" -dryrun -out \"" + dry + "\"")) p.WaitForExit(10000);
            string d = File.Exists(dry) ? File.ReadAllText(dry) : "";
            Check("dry run lists everything and starts nothing", d.Contains("WOULD START   Alpha") && d.Contains("NOT FOUND     Missing") && Mine("StandAlpha").Count == 0 && Mine("FakeLauncher").Count == 0, "");

            // Start-up
            using (Process p = Process.Start(app, "-config \"" + ini + "\" -snapshot \"" + dir + "\\panel.png\"")) { }
            bool up = Until(30000, delegate { return Mine("FakeLauncher").Count == 1; });
            Dictionary<string, long> t = new Dictionary<string, long>();
            Until(5000, delegate { return File.ReadAllText(order).Contains("Launcher|"); });
            foreach (string l in File.ReadAllLines(order)) { string[] q = l.Split('|'); if (q.Length == 2) t[q[0]] = long.Parse(q[1]); }
            Check("apps start and the launcher comes last", up && t.ContainsKey("Alpha") && t.ContainsKey("Needy") && t["Alpha"] < t["Needy"] && t["Needy"] < t["Launcher"], string.Join(", ", new List<string>(t.Keys).ToArray()));
            Check("dependent app waits for this session's ready text, not an old one", t.ContainsKey("READY") && t.ContainsKey("Needy") && t["Needy"] > t["READY"], "");
            Check("a missing app does not stop the others", File.ReadAllText(dir + "\\sclauncher.log").Contains("Missing: FAILED") && up, "");
            Check("an unticked app is not started", Mine("StandLater").Count == 0, "");

            // Docking
            IntPtr L = Native.MainWindow(Mine("FakeLauncher")), W = IntPtr.Zero;
            Check("panel docks on the right", Until(6000, delegate { W = PanelWindow(); return W != IntPtr.Zero && Beside(W, L, true); }), W == IntPtr.Zero ? "no panel" : Where(W, L));
            float s = Native.GetDpiForWindow(L) / 96f; PanelLayout lay = new PanelLayout(5, s, false);
            Move(L, 420, 260, 900, 600); Check("follows a move", Until(1500, delegate { return Beside(W, L, true); }), Where(W, L));
            Move(L, 420, 260, 1100, 700); Check("follows a resize", Until(1500, delegate { return Beside(W, L, true); }), Where(W, L));
            int worst = 0;
            for (int i = 0; i < 40; i++)
            {
                Move(L, 420 + i * 6, 260, 1100, 700); Stopwatch sw = Stopwatch.StartNew();
                while (!Beside(W, L, true) && sw.ElapsedMilliseconds < 500) Thread.Sleep(1);
                worst = Math.Max(worst, (int)sw.ElapsedMilliseconds);
            }
            Check("keeps up with a drag", worst < 150, "slowest catch-up " + worst + " ms over 40 steps");
            Rectangle wk = Screen.FromHandle(L).WorkingArea;
            Move(L, wk.Right - 1100, 260, 1100, 700); Check("switches to the left when there is no room", Until(1500, delegate { return Beside(W, L, false); }), Where(W, L));
            Move(L, 300, 200, 900, 600); Until(1500, delegate { return Beside(W, L, true); });
            Check("sits at the launcher's depth, not on top of everything", Until(1500, delegate { return Native.GetWindow(L, Native.GW_HWNDPREV) == W && (Native.GetWindowLong(W, -20) & 8) == 0; }), "");
            uint fg; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out fg);
            Check("never took the focus", !Mine("PanelUnderTest").Contains((int)fg), "");

            Native.ShowWindow(L, 7); Check("hides when the launcher is minimized", Until(2000, delegate { return !Native.IsWindowVisible(W); }), "");
            Native.ShowWindow(L, 4); Check("returns when the launcher is restored", Until(2000, delegate { return Beside(W, L, true); }), Where(W, L));

            // Clicks: order in the panel is Alpha, Needy, Missing, Later, Launcher
            Click(W, lay.Button[3]); Check("Start button opens an app later", Until(6000, delegate { return Mine("StandLater").Count == 1; }), "");
            Click(W, lay.Check[3]); Check("Auto tick box is saved to the list", Until(3000, delegate { return Config.Load(ini).Find("Later").Auto; }), "");
            Kill("StandNeedy"); Kill("StandAlpha"); Thread.Sleep(2000);
            Click(W, lay.Button[1]); Thread.Sleep(1500); bool held = Mine("StandNeedy").Count == 0;
            Click(W, lay.Button[1]); Check("warns first when the app it needs is not ready, second click starts it", held && Until(6000, delegate { return Mine("StandNeedy").Count == 1; }), "held back: " + held);
            Thread.Sleep(2500);
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out fg);
            Check("clicking the panel does not give it the focus", !Mine("PanelUnderTest").Contains((int)fg), "");
            Click(W, lay.Fold); int thin = new PanelLayout(5, s, true).W;
            Check("collapses to a thin tab that stays docked", Until(2000, delegate { Native.RECT r; Native.GetWindowRect(W, out r); return r.R - r.L == thin && Beside(W, L, true); }), Where(W, L));
            Click(W, new Rectangle(4, 40, 8, 8)); Check("opens again from the tab", Until(2000, delegate { Native.RECT r; Native.GetWindowRect(W, out r); return r.R - r.L == lay.W && Beside(W, L, true); }), "");

            // Second start: no duplicates, brings back what is missing
            using (Process p = Process.Start(app, "-config \"" + ini + "\"")) p.WaitForExit(5000);
            bool back = Until(12000, delegate { return Mine("StandAlpha").Count == 1; }); Thread.Sleep(2500);
            Check("starting it again opens only what is missing, no duplicates", back && Mine("PanelUnderTest").Count == 1 && Mine("StandAlpha").Count == 1 && Mine("StandNeedy").Count == 1 && Mine("StandLater").Count == 1 && Mine("FakeLauncher").Count == 1, "");

            // Launcher closes and comes back
            Kill("FakeLauncher"); Check("launcher closed: panel hides, program stays by the clock", Until(3000, delegate { return !Native.IsWindowVisible(W); }) && Mine("PanelUnderTest").Count == 1, "");
            using (Process p = Process.Start(dir + "\\FakeLauncher.exe", "-standin Launcher -at 340,220,900,600")) { }
            Check("launcher reopened: panel docks again", Until(6000, delegate { L = Native.MainWindow(Mine("FakeLauncher")); return L != IntPtr.Zero && Beside(W, L, true); }), "");
            Check("no errors in the program's log", !File.ReadAllText(dir + "\\sclauncher.log").Contains("error:"), "");
        }
    }
}
