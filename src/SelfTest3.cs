// Self-test, third part: what happens when the RSI Launcher closes. Stand-in apps only; only closes processes it started itself.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ScLauncher
{
    static class SelfTest3
    {
        static readonly StringBuilder rows = new StringBuilder(); static int no, failed; static string dir;
        // Halves A and B can run at the same time, so their stand-ins have different names. No part = both, one after the other.
        static string part = ""; static string[] Exes;
        static string N(string n) { return "Close" + part + n; }

        static void Check(string name, bool ok, string detail) { no++; if (!ok) failed++; rows.AppendLine(string.Format("| C{0:00} | {1} | {2} | {3} |", no, ok ? "PASS" : "FAIL", name, detail.Replace("|", "/").Replace("\r", "").Replace("\n", " "))); }
        static bool Until(int ms, Func<bool> f) { DateTime end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { if (f()) return true; Thread.Sleep(50); } return f(); }

        static List<int> Mine(string exe)
        {
            List<int> r = new List<int>();
            foreach (Process p in Process.GetProcessesByName(exe)) using (p) { string i = Native.ImagePath(p.Id); if (i != null && i.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) r.Add(p.Id); }
            return r;
        }
        static bool On(string exe) { return Mine(exe).Count > 0; }
        static void Kill(string exe) { foreach (int id in Mine(exe)) try { using (Process p = Process.GetProcessById(id)) { p.Kill(); p.WaitForExit(3000); } } catch { } }
        static void KillAll() { foreach (string e in Exes) Kill(e); }
        static void Open(string exe) { using (Process p = Process.Start(dir + "\\" + exe + ".exe", "-standin " + exe + " -at 200,200,260,140")) { } Until(4000, delegate { return Native.MainWindow(Mine(exe)) != IntPtr.Zero; }); }

        static string Log { get { return dir + "\\sclauncher.log"; } }

        // Starts the program with these settings and waits until it has opened everything.
        static bool Begin(bool self, bool apps, int delay, bool needs = false)
        {
            string ini = dir + "\\apps.ini"; if (File.Exists(Log)) File.Delete(Log);
            List<string> l = new List<string>(new string[] { "[panel]", "closewithlauncher = " + (self ? "yes" : "no"), "closeapps = " + (apps ? "yes" : "no"), "closedelay = " + delay, "game = " + N("Game") });
            foreach (string e in new string[] { N("Ours"), N("Before"), N("Stubborn"), N("Launcher") })
                l.AddRange(new string[] { "[" + e + "]", "path = " + dir + "\\" + e + ".exe", "args = -standin " + e + " -at 200,200,260,140" + (e == N("Stubborn") ? " -stubborn yes" : ""), "auto = yes", e == N("Launcher") ? "launcher = yes" : needs && e == N("Stubborn") ? "needs = " + N("Ours") : "" });
            File.WriteAllLines(ini, l.ToArray(), new UTF8Encoding(true));
            using (Process p = Process.Start(dir + "\\" + N("Panel") + ".exe", "-config \"" + ini + "\"")) { }
            bool ok = Until(15000, delegate { return File.Exists(Log) && Read().Contains("start-up finished") && On(N("Launcher")); });
            Thread.Sleep(2000); // one status round, so the panel has seen the launcher
            return ok;
        }
        static string Read() { try { using (FileStream f = new FileStream(Log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (StreamReader r = new StreamReader(f)) return r.ReadToEnd(); } catch { return ""; } }

        public static int Run(string folder, string half)
        {
            part = half; Exes = new string[] { N("Panel"), N("Launcher"), N("Game"), N("Ours"), N("Stubborn"), N("Before") };
            dir = Path.GetFullPath(folder); Directory.CreateDirectory(dir);
            try { KillAll(); foreach (string e in Exes) File.Copy(Application.ExecutablePath, dir + "\\" + e + ".exe", true); Tests(); }
            catch (Exception x) { Check("self-test ran to the end", false, x.ToString()); }
            finally { KillAll(); }
            File.WriteAllText(dir + "\\test-summary.md", "# ScLauncher - " + (failed == 0 ? "PASS" : "FAIL") + "\r\nRun: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  Admin: " +
                new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator) + "  Script: " + Application.ExecutablePath + "\r\n\r\n| Test | Result | Name | Detail |\r\n|---|---|---|---|\r\n" + rows);
            return failed == 0 ? 0 : 1;
        }

        static void Tests() { if (part != "B") HalfA(); if (part != "A") HalfB(); }

        static void HalfA()
        {
            // Settings
            string ini = dir + "\\settings.ini"; File.WriteAllLines(ini, new string[] { "[panel]", "collapsed = no", "[RSI Launcher]", "path = X:\\RSI Launcher.exe", "launcher = yes" });
            Config c = Config.Load(ini); Check("both options are off in an older list", !c.CloseSelf && !c.CloseApps && c.CloseDelay == 10 && c.Game == "StarCitizen", "");
            using (ListEditor e = new ListEditor(c, false, FindOptions.Fake(dir + "\\nothing-here"))) { e.SetClosing(true, true); e.SaveList(); }
            c = Config.Load(ini); bool on = c.CloseSelf && c.CloseApps;
            using (ListEditor e = new ListEditor(c, false, FindOptions.Fake(dir + "\\nothing-here"))) { e.SetClosing(false, true); e.SaveList(); }
            c = Config.Load(ini); Check("the tick boxes are saved separately", on && !c.CloseSelf && c.CloseApps, "");

            // Both on, with the game still running
            Open(N("Before")); bool up = Begin(true, true, 2); Open(N("Game"));
            Kill(N("Launcher")); Thread.Sleep(6000);
            Check("nothing closes while the game runs", up && On(N("Panel")) && On(N("Ours")) && On(N("Stubborn")), "");
            Kill(N("Game"));
            Check("then the apps it opened are closed", Until(8000, delegate { return !On(N("Ours")); }), "");
            Check("and SC Launcher closes itself", Until(20000, delegate { return !On(N("Panel")); }), "");
            Check("an app that was already open stays open", On(N("Before")), "");
            Check("an app that refuses is left open and noted, not forced", On(N("Stubborn")) && Read().Contains("still open: " + N("Stubborn")), "");
            KillAll();

        }

        static void HalfB()
        {
            // Only the apps; launcher restart; an app the user reopened
            bool up = Begin(false, true, 4, true); Kill(N("Launcher")); Thread.Sleep(1000); Open(N("Launcher")); Thread.Sleep(6000);
            Check("a quick launcher restart closes nothing", up && On(N("Ours")) && On(N("Panel")), "");
            Kill(N("Before")); Thread.Sleep(3500); Open(N("Before"));
            Kill(N("Launcher")); bool gone = Until(12000, delegate { return !On(N("Ours")); }); Thread.Sleep(1500);
            Check("apps only: apps close, SC Launcher stays", gone && On(N("Panel")), "");
            string log = Read(); Check("an app others need is closed after the rest", log.IndexOf(N("Ours") + ": closed") > log.IndexOf("still open: " + N("Stubborn")) && log.Contains("still open: " + N("Stubborn")), "");
            Check("an app the user reopened by hand stays open", On(N("Before")), "");
            KillAll();

            // Only itself, then neither
            up = Begin(true, false, 1); Kill(N("Launcher"));
            Check("itself only: SC Launcher closes, apps stay", up && Until(8000, delegate { return !On(N("Panel")); }) && On(N("Ours")), "");
            KillAll();
            up = Begin(false, false, 1); Kill(N("Launcher")); Thread.Sleep(5000);
            Check("both off: everything stays open", up && On(N("Panel")) && On(N("Ours")), "");
        }
    }
}
