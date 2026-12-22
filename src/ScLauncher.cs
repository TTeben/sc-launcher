// SC Launcher - starts Star Citizen companion apps, then docks a small panel beside the RSI Launcher.
// C# 5 / .NET Framework 4.8, built with the csc.exe that ships with Windows (see Build.ps1).
// It never touches the RSI Launcher or the game: it only reads the launcher window's position.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("SC Launcher")]
[assembly: AssemblyProduct("SC Launcher")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace ScLauncher
{
    static class Native
    {
        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint f, StringBuilder s, ref int n);

        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 16, SWP_SHOWWINDOW = 64;
        public const uint GW_HWNDNEXT = 2, GW_HWNDPREV = 3;

        public static void MakeDpiAware() { try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { } }

        public static string Title(IntPtr h) { StringBuilder s = new StringBuilder(300); GetWindowText(h, s, 300); return s.ToString(); }

        // The visible frame, without the invisible resize border GetWindowRect includes.
        public static Rectangle Bounds(IntPtr h)
        {
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r);
            return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        }

        public static bool Cloaked(IntPtr h) { int v; return DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0; }

        public static string ImagePath(int pid)
        {
            IntPtr p = OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return null;
            try { StringBuilder s = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(p, 0, s, ref n) ? s.ToString() : null; }
            finally { CloseHandle(p); }
        }

        // Asks every normal window of these processes to close, as its X button does. Never forces anything.
        public static void AskToClose(ICollection<int> pids)
        {
            if (pids.Count == 0) return;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (pids.Contains((int)pid) && IsWindowVisible(h) && Title(h).Length > 0 && !Cloaked(h)) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
        }

        // The largest visible, titled top-level window of any of these processes.
        public static IntPtr MainWindow(ICollection<int> pids)
        {
            IntPtr best = IntPtr.Zero; long area = -1;
            if (pids.Count == 0) return best;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains((int)pid) || !IsWindowVisible(h) || Title(h).Length == 0 || Cloaked(h)) return true;
                RECT r; GetWindowRect(h, out r);
                long a = IsIconic(h) ? 0 : (long)(r.R - r.L) * (r.B - r.T);
                if (a > area) { area = a; best = h; }
                return true;
            }, IntPtr.Zero);
            return best;
        }
    }

    class AppEntry
    {
        public string Name = "", Path = "", Args = "", Match = "name", Needs = "", ReadyFile = "", ReadyText = "", ProcName = "";
        public List<string> Raw = new List<string>(); // this app's lines in the list file
        public volatile bool Opened;                  // for files whose program can't be followed (.bat, .url)
        public bool Tracked { get { return ProcName.Length > 0 || Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase); } }
        public bool Auto, IsLauncher;
        public int ReadyTimeout = 45;
        public volatile bool Running, Busy;
        public volatile string Error;

        public List<int> Pids()
        {
            List<int> r = new List<int>();
            string exe;
            if (!Tracked) return r;
            try { exe = ProcName.Length > 0 ? ProcName : System.IO.Path.GetFileNameWithoutExtension(Path); } catch { return r; }
            if (string.IsNullOrEmpty(exe)) return r;
            foreach (Process p in Process.GetProcessesByName(exe))
            {
                using (p)
                {
                    if (Match == "path")
                    {
                        string img = Native.ImagePath(p.Id);
                        if (img != null && !string.Equals(img, Path, StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    r.Add(p.Id);
                }
            }
            return r;
        }

        // Running, and (when a ready file is given) that file says so for this run of the app.
        public bool Ready()
        {
            List<int> pids = Pids();
            if (pids.Count == 0) return false;
            if (ReadyFile.Length == 0) return true;
            try
            {
                DateTime start = DateTime.MinValue;
                try { using (Process p = Process.GetProcessById(pids[0])) start = p.StartTime; } catch { }
                if (!File.Exists(ReadyFile) || File.GetLastWriteTime(ReadyFile) < start) return false;
                using (FileStream f = new FileStream(ReadyFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader r = new StreamReader(f)) return r.ReadToEnd().Contains(ReadyText);
            }
            catch { return false; }
        }
    }

    static class Log
    {
        public static string File;
        static readonly object gate = new object();
        public static void Write(string s)
        {
            if (File == null) return;
            lock (gate) { try { if (System.IO.File.Exists(File) && new FileInfo(File).Length > 500000) System.IO.File.WriteAllText(File, ""); System.IO.File.AppendAllText(File, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + s + Environment.NewLine); } catch { } }
        }
    }

    class Starter
    {
        public delegate void Notify(string message);

        // Apps opened by SC Launcher in this session and not closed since.
        static readonly HashSet<string> opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static void Forget(string path) { lock (opened) opened.Remove(path); }

        // Closes those apps together; one that another app needs is closed after that other app. Returns the names of apps that stayed open.
        public static List<string> CloseOpened(Config c, Notify say)
        {
            List<AppEntry> mine = new List<AppEntry>(); List<string> left = new List<string>();
            lock (opened) foreach (AppEntry e in c.Apps) if (!e.IsLauncher && opened.Contains(e.Path)) mine.Add(e);
            say(L.T("Closing the apps...", "Uygulamalar kapatılıyor..."));
            foreach (bool needed in new bool[] { false, true })
            {
                List<AppEntry> now = mine.FindAll(delegate(AppEntry e) { return needed == mine.Exists(delegate(AppEntry x) { return string.Equals(x.Needs, e.Name, StringComparison.OrdinalIgnoreCase); }); });
                foreach (AppEntry e in now) Native.AskToClose(e.Pids());
                DateTime end = DateTime.Now.AddSeconds(5);
                while (DateTime.Now < end && now.Exists(delegate(AppEntry e) { return e.Pids().Count > 0; })) Thread.Sleep(150);
                foreach (AppEntry e in now)
                {
                    bool gone = e.Pids().Count == 0;
                    Log.Write(gone ? e.Name + ": closed" : "still open: " + e.Name);
                    if (!gone) left.Add(e.Name);
                    Forget(e.Path);
                }
            }
            return left;
        }

        public static string Launch(AppEntry e)
        {
            if (!File.Exists(e.Path)) return L.T("not found: ", "bulunamadı: ") + e.Path;
            try
            {
                ProcessStartInfo i = new ProcessStartInfo(e.Path, e.Args);
                i.UseShellExecute = true; // lets Windows ask for administrator rights if the app needs them
                i.WorkingDirectory = Path.GetDirectoryName(e.Path);
                using (Process p = Process.Start(i)) { }
                e.Opened = true; return null;
            }
            catch (Win32Exception x) { return x.NativeErrorCode == 1223 ? L.T("cancelled at the Windows prompt", "Windows onayında iptal edildi") : x.Message; }
            catch (Exception x) { return x.Message; }
        }

        public static void StartOne(AppEntry e, Notify say)
        {
            e.Busy = true; e.Error = null;
            say(L.T("Starting " + e.Name + "...", e.Name + " başlatılıyor..."));
            string err = Launch(e);
            if (err == null && e.Tracked)
            {
                for (int i = 0; i < 40 && e.Pids().Count == 0; i++) Thread.Sleep(150);
                e.Running = e.Pids().Count > 0;
                if (!e.Running) err = L.T("started, but closed again", "açıldı ama hemen kapandı");
            }
            if (err == null && e.Tracked && !e.IsLauncher) lock (opened) opened.Add(e.Path);
            e.Error = err; e.Busy = false;
            Log.Write(e.Name + ": " + (err == null ? "started" : "FAILED, " + err));
            say(err == null ? L.T(e.Name + " started.", e.Name + " açıldı.") : e.Name + ": " + err);
        }

        public static void RunAll(Config c, Notify say)
        {
            int bad = 0;
            foreach (AppEntry e in c.Apps.ToArray())
            {
                if (!e.Auto) continue;
                if (e.Pids().Count > 0 || (!e.Tracked && e.Opened)) { e.Running = e.Tracked; e.Error = null; Log.Write(e.Name + ": already open, skipped"); continue; }
                AppEntry dep = e.Needs.Length > 0 ? c.Find(e.Needs) : null;
                if (dep != null && dep.Pids().Count > 0)
                {
                    e.Busy = true;
                    say(L.T(e.Name + ": waiting for " + dep.Name + " to be ready...", e.Name + ": " + dep.Name + " hazır olana kadar bekleniyor..."));
                    DateTime end = DateTime.Now.AddSeconds(dep.ReadyTimeout);
                    bool ok;
                    while (!(ok = dep.Ready()) && DateTime.Now < end) Thread.Sleep(300);
                    e.Busy = false;
                    if (!ok) { e.Error = L.T(dep.Name + " was not ready in time", dep.Name + " zamanında hazır olmadı"); Log.Write(e.Name + ": NOT STARTED, " + e.Error); bad++; continue; }
                }
                StartOne(e, say);
                if (e.Error != null) bad++;
                Thread.Sleep(400);
            }
            Log.Write("start-up finished, problems: " + bad);
            say(bad == 0 ? L.T("All ticked apps are open.", "İşaretli uygulamaların hepsi açık.") : L.T(bad + " app(s) had a problem. Point at a red dot to see why.", bad + " uygulamada sorun var. Nedenini görmek için kırmızı noktanın üzerine gel."));
        }

        public static string DryRun(Config c)
        {
            StringBuilder b = new StringBuilder("DRY RUN - nothing was started" + Environment.NewLine);
            foreach (AppEntry e in c.Apps)
            {
                int n = e.Pids().Count;
                string s = !File.Exists(e.Path) ? "NOT FOUND" : n > 0 ? "already open" : e.Auto ? "WOULD START" : "off";
                b.AppendLine(string.Format("{0,-13} {1,-18} auto={2,-3} {3}{4}", s, e.Name, e.Auto ? "yes" : "no", e.Path,
                    e.Needs.Length > 0 ? "  (waits for " + e.Needs + ")" : "") + (e.ReadyFile.Length > 0 && n > 0 ? "  ready=" + e.Ready() : ""));
            }
            return b.ToString();
        }
    }

    // All panel geometry, in physical pixels, so the self-test can click the same places.
    class PanelLayout
    {
        public int W, H; public float S; public Rectangle Fold, StartAll, Edit, Hide, Message, Lang, Help; public Rectangle[] Row, Check, Button;
        public PanelLayout(int n, float s, bool collapsed)
        {
            S = s; Row = new Rectangle[n]; Check = new Rectangle[n]; Button = new Rectangle[n];
            W = P(collapsed ? 26 : 300);
            int y = P(40);
            for (int i = 0; i < n; i++)
            {
                Row[i] = new Rectangle(0, y, W, P(34));
                Check[i] = new Rectangle(P(186), y + P(9), P(16), P(16));
                Button[i] = new Rectangle(P(222), y + P(5), P(66), P(24));
                y += P(34);
            }
            y += P(6);
            Message = new Rectangle(P(12), y, W - P(24), P(34)); y += P(38);
            StartAll = new Rectangle(P(12), y, P(130), P(26));
            Edit = new Rectangle(P(150), y, P(66), P(26));
            Hide = new Rectangle(P(222), y, P(66), P(26));
            H = y + P(26) + P(10);
            Fold = collapsed ? new Rectangle(0, 0, W, H) : new Rectangle(W - P(34), P(6), P(26), P(26));
            if (!collapsed) { Lang = new Rectangle(P(214), P(9), P(24), P(20)); Help = new Rectangle(P(240), P(9), P(22), P(20)); }
        }
        public int P(int v) { return (int)Math.Round(v * S); }
    }

    class Panel : Form
    {
        public const string PanelTitle = "SC Launcher Panel";
        Config cfg; readonly string snapshot;
        IntPtr target = IntPtr.Zero;
        float scale = 1f; PanelLayout lay;
        IntPtr lastAbove, lastFore; bool posFailed; bool docked, floating = true, userHidden, onRight = true, sequence, shown;
        Point mouse = new Point(-1, -1);
        string message = "";
        Rectangle lastPlace; DateTime lastMove = DateTime.MinValue, lastFind = DateTime.MinValue, dockedAt = DateTime.MinValue;
        string warnedFor, offerFor, offerPath; DateTime warnedAt; ListEditor editor;
        readonly System.Windows.Forms.Timer follow = new System.Windows.Forms.Timer(), status = new System.Windows.Forms.Timer();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly EventWaitHandle again;
        volatile bool closing;

        public Panel(Config c, bool start, EventWaitHandle again, string snapshot)
        {
            cfg = c; this.again = again; this.snapshot = snapshot;
            Text = PanelTitle; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual; BackColor = Color.FromArgb(18, 24, 33); DoubleBuffered = true;
            Relayout();
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 40, wa.Top + 80);
            if (again == null) return; // only drawing a picture
            BuildTray();
            follow.Interval = 100; follow.Tick += delegate { Follow(); };
            status.Interval = 1500; status.Tick += delegate { RefreshStatus(); };
            Shown += delegate
            {
                shown = true;
                scale = Native.GetDpiForWindow(Handle) / 96f; Relayout();
                RefreshStatus(); follow.Start(); status.Start(); Follow();
                if (start) StartSequence(); else message = L.T("Click Start to open an app.", "Bir uygulamayı açmak için Başlat düğmesine bas.");
            };
            Thread t = new Thread(delegate()
            {
                while (true)
                {
                    again.WaitOne();
                    if (closing) return;
                    try { BeginInvoke((MethodInvoker)delegate { userHidden = false; floating = true; StartSequence(); }); } catch { return; }
                }
            });
            t.IsBackground = true; t.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } } // no activate, tool window
        protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } base.WndProc(ref m); } // clicks never take focus

        void BuildTray()
        {
            Icon ic = null;
            try { ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            tray.Icon = ic ?? SystemIcons.Application; tray.Text = "SC Launcher"; tray.Visible = true;
            ContextMenuStrip m = new ContextMenuStrip();
            m.Opening += delegate
            {
                m.Items.Clear();
                foreach (AppEntry a in cfg.Apps)
                {
                    AppEntry e = a;
                    ToolStripMenuItem it = new ToolStripMenuItem(e.Name + ": " + (e.Running ? L.T("show", "göster") : L.T("start", "başlat")));
                    it.Checked = e.Running; it.Click += delegate { Act(e); }; m.Items.Add(it);
                }
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(L.T("Help", "Yardım"), null, delegate { OpenHelp(); });
                m.Items.Add(L.T("Start all ticked apps", "İşaretli uygulamaları başlat"), null, delegate { StartSequence(); });
                m.Items.Add(L.T("Show panel", "Paneli göster"), null, delegate { ShowPanel(); });
                m.Items.Add(L.T("Edit app list", "Uygulama listesini düzenle"), null, delegate { EditList(); });
                m.Items.Add(L.T("Exit SC Launcher (apps stay open)", "SC Launcher'dan çık (uygulamalar açık kalır)"), null, delegate { Close(); });
            };
            m.Items.Add("..."); // Opening does not fire for an empty menu
            tray.ContextMenuStrip = m;
            tray.DoubleClick += delegate { ShowPanel(); };
        }

        void ShowPanel() { userHidden = false; floating = true; if (!docked && !Visible) Show(); lastPlace = Rectangle.Empty; Follow(); }
        void EditList()
        {
            if (editor != null) { editor.Activate(); return; }
            try
            {
                editor = new ListEditor(Config.Load(cfg.File), false, FindOptions.Real());
                editor.FormClosed += delegate { editor = null; RefreshStatus(); };
                editor.Show(); editor.Activate();
            }
            catch (Exception x) { editor = null; Say(x.Message); }
        }

        void OpenHelp()
        {
            // The PDF first; the plain text guide when the PDF is missing or nothing on this PC opens it.
            string name = L.T("Help (English)", "Yardim (Turkce)"), f = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), name);
            if (File.Exists(f + ".pdf")) try { Process.Start(f + ".pdf"); return; } catch (Exception x) { Log.Write("help: " + x.Message); }
            if (!File.Exists(f + ".txt")) { Say(L.T("The help file is missing: ", "Yardım dosyası bulunamadı: ") + name + ".txt"); return; }
            try { Process.Start("notepad.exe", "\"" + f + ".txt\""); } catch (Exception x) { Say(x.Message); }
        }

        // Draws the panel into a file, for the help.
        public void Picture(string file, float s, bool folded)
        {
            scale = s; cfg.Collapsed = folded; message = L.T("Click Start to open an app.", "Bir uygulamayı açmak için Başlat düğmesine bas."); Relayout();
            using (Bitmap b = new Bitmap(lay.W, lay.H)) { using (Graphics g = Graphics.FromImage(b)) { g.Clear(BackColor); OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, lay.W, lay.H))); } b.Save(file, System.Drawing.Imaging.ImageFormat.Png); }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closing = true; if (again != null) again.Set(); follow.Stop(); status.Stop(); tray.Visible = false; tray.Dispose();
            base.OnFormClosed(e);
        }

        void Relayout() { lay = new PanelLayout(cfg.Apps.Count, scale, cfg.Collapsed); Size = new Size(lay.W, lay.H); lastPlace = Rectangle.Empty; Invalidate(); }

        void Say(string s)
        {
            if (closing) return;
            if (InvokeRequired) { try { BeginInvoke((MethodInvoker)delegate { Say(s); }); } catch { } return; }
            message = s; Invalidate();
        }

        static void Work(ThreadStart a) { Thread t = new Thread(a); t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); }

        void StartSequence()
        {
            if (sequence) return;
            sequence = true; Config c = cfg;
            Work(delegate
            {
                try { Starter.RunAll(c, Say); } catch (Exception x) { Log.Write("start-up error: " + x); Say(x.Message); }
                try { BeginInvoke((MethodInvoker)delegate { sequence = false; RefreshStatus(); }); } catch { }
            });
        }

        void Act(AppEntry e)
        {
            if (e.Busy) return;
            List<int> pids = e.Pids();
            if (pids.Count > 0)
            {
                IntPtr w = Native.MainWindow(pids);
                if (w == IntPtr.Zero) { Say(L.T(e.Name + " is running without a window. Look for its icon by the clock.", e.Name + " penceresiz çalışıyor. Saatin yanındaki simgesine bak.")); return; }
                if (Native.IsIconic(w)) Native.ShowWindow(w, 9);
                Native.SetForegroundWindow(w);
                return;
            }
            if (!File.Exists(e.Path))
            {
                if (offerFor == e.Name && offerPath != null && File.Exists(offerPath))
                {
                    e.Path = offerPath; cfg.Set(e.Name, "path", Config.Short(offerPath)); offerFor = null;
                }
                else
                {
                    offerPath = Finder.Relocate(e.Path, FindOptions.Real()); offerFor = e.Name;
                    if (offerPath == null) Say(L.T(e.Name + " was not found. Click Edit list to pick it again.", e.Name + " bulunamadı. Düzenle ile yeniden seç."));
                    else Say(L.T("Found again. Click Start to use: ", "Yeniden bulundu. Kullanmak için Başlat: ") + Path.GetDirectoryName(offerPath));
                    return;
                }
            }
            AppEntry dep = e.Needs.Length > 0 ? cfg.Find(e.Needs) : null;
            if (dep != null && !dep.Ready() && !(warnedFor == e.Name && DateTime.Now - warnedAt < TimeSpan.FromSeconds(15)))
            {
                warnedFor = e.Name; warnedAt = DateTime.Now;
                Say(L.T(dep.Name + " isn't ready yet and should open first. Click again to start " + e.Name + " anyway.", "Önce " + dep.Name + " hazır olmalı. Yine de " + e.Name + " açılsın istiyorsan tekrar bas."));
                return;
            }
            warnedFor = null; e.Busy = true; Invalidate();
            Work(delegate { try { Starter.StartOne(e, Say); } catch (Exception x) { e.Busy = false; Say(x.Message); } });
        }

        bool launcherSeen, finishing; DateTime launcherGone = DateTime.MinValue;

        // The RSI Launcher has really closed: not restarting, and the game is not running either.
        void WatchLauncher()
        {
            AppEntry l = cfg.Launcher();
            if (l == null || finishing) return;
            if (l.Running) { launcherSeen = true; launcherGone = DateTime.MinValue; return; }
            if (!launcherSeen || sequence || l.Busy || editor != null || GameRunning()) { launcherGone = DateTime.MinValue; return; }
            if (launcherGone == DateTime.MinValue) launcherGone = DateTime.Now;
            if (DateTime.Now - launcherGone < TimeSpan.FromSeconds(cfg.CloseDelay)) return;
            launcherSeen = false;
            if (!cfg.CloseApps) { if (cfg.CloseSelf) { Log.Write("RSI Launcher closed: closing SC Launcher"); Close(); } return; }
            finishing = true; Config c = cfg; Log.Write("RSI Launcher closed: closing the apps opened here");
            Work(delegate
            {
                List<string> left = new List<string>();
                try { left = Starter.CloseOpened(c, Say); } catch (Exception x) { Log.Write("closing error: " + x); }
                try
                {
                    if (left.Count > 0)
                    {
                        BeginInvoke((MethodInvoker)delegate { tray.ShowBalloonTip(5000, "SC Launcher", L.T("Still open: ", "Hâlâ açık: ") + string.Join(", ", left.ToArray()), ToolTipIcon.None); });
                        if (c.CloseSelf) Thread.Sleep(5000);
                    }
                    BeginInvoke((MethodInvoker)delegate { finishing = false; Say(""); if (c.CloseSelf) Close(); });
                }
                catch { }
            });
        }

        bool GameRunning()
        {
            if (cfg.Game.Length == 0) return false;
            Process[] g = Process.GetProcessesByName(cfg.Game); foreach (Process p in g) p.Dispose();
            return g.Length > 0;
        }

        void RefreshStatus()
        {
            try
            {
                if (!sequence && File.Exists(cfg.File) && File.GetLastWriteTimeUtc(cfg.File) != cfg.Stamp) { cfg = Config.Load(cfg.File); L.Set(cfg.Language); Relayout(); Say(L.T("App list reloaded.", "Uygulama listesi yenilendi.")); }
            }
            catch (Exception x) { Say(L.T("App list: ", "Uygulama listesi: ") + x.Message); }
            foreach (AppEntry e in cfg.Apps) { bool r = e.Pids().Count > 0; if (r) e.Error = null; else if (!e.Busy) Starter.Forget(e.Path); e.Running = r; }
            WatchLauncher();
            Invalidate();
            if (snapshot != null && docked && DateTime.Now - dockedAt > TimeSpan.FromSeconds(2))
            {
                try { using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(snapshot, System.Drawing.Imaging.ImageFormat.Png); } } catch { }
            }
        }

        // Works out where the panel goes: right of the launcher, else left, else inside its right edge.
        public static Rectangle Place(Rectangle r, Rectangle work, int w, int h, float s, out bool right, out bool over)
        {
            over = false; right = true;
            int x, y = r.Top;
            if (r.Right + w <= work.Right) x = r.Right;
            else if (r.Left - w >= work.Left) { x = r.Left - w; right = false; }
            else { x = Math.Min(r.Right, work.Right) - w; y = Math.Max(r.Top, work.Top) + (int)(44 * s); over = true; }
            y = Math.Max(work.Top, Math.Min(y, work.Bottom - h));
            return new Rectangle(x, y, w, h);
        }

        void Follow()
        {
            if (!shown || closing) return;
            if (target != IntPtr.Zero && (!Native.IsWindow(target) || !Native.IsWindowVisible(target))) target = IntPtr.Zero;
            if (target == IntPtr.Zero && DateTime.Now - lastFind > TimeSpan.FromMilliseconds(500))
            {
                lastFind = DateTime.Now;
                AppEntry L = cfg.Launcher();
                if (L != null) target = Native.MainWindow(L.Pids());
                if (target != IntPtr.Zero) lastPlace = Rectangle.Empty;
            }
            if (target == IntPtr.Zero)
            {
                if (docked) { docked = false; floating = false; Log.Write("launcher window closed"); }
                SetShown((floating || sequence) && !userHidden);
                follow.Interval = 100; return;
            }
            if (!docked) { docked = true; dockedAt = DateTime.Now; Log.Write("docked to the launcher window"); }
            if (Native.IsIconic(target) || userHidden) { SetShown(false); follow.Interval = 100; return; }

            float s = Native.GetDpiForWindow(target) / 96f;
            if (s > 0 && Math.Abs(s - scale) > 0.01f) { scale = s; Relayout(); }
            Rectangle r = Native.Bounds(target);
            bool right, over;
            Rectangle p = Place(r, Screen.FromHandle(target).WorkingArea, lay.W, lay.H, scale, out right, out over);
            if (right != onRight) { onRight = right; Invalidate(); }
            SetShown(true);
            if (p != lastPlace)
            {
                if (Native.SetWindowPos(Handle, IntPtr.Zero, p.X, p.Y, p.Width, p.Height, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER)) { lastPlace = p; lastMove = DateTime.Now; }
                else if (!posFailed) { posFailed = true; Log.Write("could not place the panel, Windows error " + Marshal.GetLastWin32Error()); }
            }
            KeepDepth();
            follow.Interval = DateTime.Now - lastMove < TimeSpan.FromSeconds(1) ? 10 : 60;
        }

        // Keeps the panel directly in front of the launcher in the window stack. The RSI Launcher runs as administrator,
        // and Windows refuses to stack a normal window relative to such a window, so use the first ordinary window above it.
        void KeepDepth()
        {
            IntPtr above = Native.GetWindow(target, Native.GW_HWNDPREV), fg = Native.GetForegroundWindow();
            if (above == Handle || (above == lastAbove && fg == lastFore)) return;
            lastAbove = above; lastFore = fg;
            const uint only = Native.SWP_NOACTIVATE | Native.SWP_NOMOVE | Native.SWP_NOSIZE;
            for (int i = 0; i < 30 && above != IntPtr.Zero; i++)
            {
                if (above == Handle) return; // only administrator windows in between
                if (Native.SetWindowPos(Handle, above, 0, 0, 0, 0, only)) return;
                above = Native.GetWindow(above, Native.GW_HWNDPREV);
            }
            Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, only);
        }

        void SetShown(bool v) { if (v != Visible) { if (v) { Show(); lastPlace = Rectangle.Empty; lastAbove = IntPtr.Zero; lastFore = IntPtr.Zero; } else Hide(); } }

        // ---- drawing and clicks ----
        static readonly Color Ink = Color.FromArgb(226, 233, 242), Dim = Color.FromArgb(138, 152, 170), Line = Color.FromArgb(44, 56, 73), Accent = Color.FromArgb(74, 163, 223);

        Font F(float px, bool bold) { return new Font("Segoe UI", px * scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }

        void Btn(Graphics g, Rectangle r, string t, bool strong, bool enabled)
        {
            bool hot = enabled && r.Contains(mouse);
            using (SolidBrush b = new SolidBrush(strong ? (hot ? Color.FromArgb(48, 120, 172) : Color.FromArgb(35, 96, 141)) : (hot ? Color.FromArgb(48, 62, 82) : Color.FromArgb(31, 41, 55)))) g.FillRectangle(b, r);
            using (Font f = F(12, false)) TextRenderer.DrawText(g, t, f, r, enabled ? Ink : Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (cfg.Collapsed)
            {
                using (Font f = F(14, true)) TextRenderer.DrawText(g, onRight ? "\u203A" : "\u2039", f, new Rectangle(0, lay.P(6), Width, lay.P(26)), Accent, TextFormatFlags.HorizontalCenter);
                for (int i = 0; i < cfg.Apps.Count; i++) Dot(g, cfg.Apps[i], Width / 2, lay.Row[i].Top + lay.Row[i].Height / 2);
                return;
            }
            using (Font f = F(14, true)) TextRenderer.DrawText(g, L.T("SC Apps", "SC Uygulamaları"), f, new Point(lay.P(12), lay.P(10)), Ink);
            using (Font f = F(11, false)) TextRenderer.DrawText(g, L.T("Auto", "Oto"), f, new Rectangle(lay.P(174), lay.P(12), lay.P(40), lay.P(18)), Dim, TextFormatFlags.HorizontalCenter);
            using (Font f = F(16, true)) TextRenderer.DrawText(g, onRight ? "\u2039" : "\u203A", f, lay.Fold, lay.Fold.Contains(mouse) ? Ink : Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            using (Font f = F(11, true))
            {
                TextRenderer.DrawText(g, L.Tr ? "EN" : "TR", f, lay.Lang, lay.Lang.Contains(mouse) ? Ink : Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, "?", f, lay.Help, lay.Help.Contains(mouse) ? Ink : Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            string tip = lay.Lang.Contains(mouse) ? L.T("Türkçe'ye geç", "Switch to English") : lay.Help.Contains(mouse) ? L.T("Open the help file.", "Yardım dosyasını aç.") : null;
            for (int i = 0; i < cfg.Apps.Count; i++)
            {
                AppEntry e = cfg.Apps[i]; Rectangle r = lay.Row[i];
                using (Pen p = new Pen(Line)) g.DrawLine(p, lay.P(12), r.Top, Width - lay.P(12), r.Top);
                Dot(g, e, lay.P(18), r.Top + r.Height / 2);
                using (Font f = F(13, false)) TextRenderer.DrawText(g, e.Name, f, new Rectangle(lay.P(32), r.Top, lay.P(146), r.Height), Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                Rectangle c = lay.Check[i];
                using (Pen p = new Pen(c.Contains(mouse) ? Ink : Dim, Math.Max(1f, scale))) g.DrawRectangle(p, c);
                if (e.Auto) using (Pen p = new Pen(Accent, 2.2f * scale)) g.DrawLines(p, new Point[] { new Point(c.Left + lay.P(3), c.Top + lay.P(8)), new Point(c.Left + lay.P(7), c.Top + lay.P(12)), new Point(c.Left + lay.P(13), c.Top + lay.P(4)) });
                Btn(g, lay.Button[i], e.Busy ? "..." : e.Running ? L.T("Show", "Göster") : L.T("Start", "Başlat"), !e.Running && !e.Busy, !e.Busy);
                if (r.Contains(mouse))
                {
                    if (c.Contains(mouse)) tip = e.Auto ? L.T("Starts automatically with SC Launcher. Click to change.", "SC Launcher ile otomatik açılır. Değiştirmek için tıkla.") : L.T("Doesn't start automatically. Click to change.", "Otomatik açılmaz. Değiştirmek için tıkla.");
                    else if (e.Error != null) tip = e.Name + ": " + e.Error;
                }
            }
            using (Font f = F(11.5f, false)) TextRenderer.DrawText(g, tip ?? message, f, lay.Message, Dim, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            Btn(g, lay.StartAll, L.T("Start all ticked", "Hepsini başlat"), true, !sequence);
            Btn(g, lay.Edit, L.T("Edit list", "Düzenle"), false, true);
            Btn(g, lay.Hide, L.T("Hide", "Gizle"), false, true);
        }

        void Dot(Graphics g, AppEntry e, int x, int y)
        {
            int r = lay.P(5);
            Color c = e.Busy ? Color.FromArgb(240, 180, 60) : e.Running ? Color.FromArgb(70, 200, 120) : e.Error != null ? Color.FromArgb(226, 86, 86) : Color.FromArgb(84, 97, 115);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
        }

        protected override void OnMouseMove(MouseEventArgs e) { mouse = e.Location; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { mouse = new Point(-1, -1); Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs m)
        {
            if (m.Button != MouseButtons.Left) return;
            try
            {
                if (lay.Fold.Contains(m.Location)) { cfg.Collapsed = !cfg.Collapsed; cfg.Set("panel", "collapsed", cfg.Collapsed ? "yes" : "no"); Relayout(); Follow(); return; }
                if (cfg.Collapsed) return;
                if (lay.Lang.Contains(m.Location)) { L.Tr = !L.Tr; cfg.Language = L.Tr ? "tr" : "en"; cfg.Set("panel", "language", cfg.Language); message = ""; Invalidate(); return; }
                if (lay.Help.Contains(m.Location)) { OpenHelp(); return; }
                if (lay.StartAll.Contains(m.Location)) { StartSequence(); return; }
                if (lay.Edit.Contains(m.Location)) { EditList(); return; }
                if (lay.Hide.Contains(m.Location))
                {
                    userHidden = true; SetShown(false);
                    tray.ShowBalloonTip(3000, "SC Launcher", L.T("Still here: double-click this icon to show the panel.", "Hâlâ buradayım: paneli göstermek için bu simgeye çift tıkla."), ToolTipIcon.None); return;
                }
                for (int i = 0; i < cfg.Apps.Count; i++)
                {
                    AppEntry e = cfg.Apps[i];
                    if (Rectangle.Inflate(lay.Check[i], lay.P(6), lay.P(6)).Contains(m.Location)) { e.Auto = !e.Auto; cfg.Set(e.Name, "auto", e.Auto ? "yes" : "no"); Invalidate(); return; }
                    if (lay.Button[i].Contains(m.Location)) { Act(e); return; }
                }
            }
            catch (Exception x) { Log.Write("click error: " + x); Say(x.Message); }
        }
    }

    // A harmless window the self-test uses in place of real apps and the RSI Launcher.
    class StandIn : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }
        public StandIn(string[] a)
        {
            Text = Program.Arg(a, "-standin") ?? "Stand-in"; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            string at = Program.Arg(a, "-at") ?? "100,100,260,140"; string[] q = at.Split(',');
            Bounds = new Rectangle(int.Parse(q[0]), int.Parse(q[1]), int.Parse(q[2]), int.Parse(q[3]));
            string log = Program.Arg(a, "-log"), rf = Program.Arg(a, "-readyfile"), rt = Program.Arg(a, "-readytext"), rd = Program.Arg(a, "-readydelay");
            if (Program.Arg(a, "-stubborn") != null) FormClosing += delegate(object s, FormClosingEventArgs e) { e.Cancel = true; };
            Shown += delegate
            {
                if (log != null) File.AppendAllText(log, Text + "|" + DateTime.Now.Ticks + Environment.NewLine);
                System.Windows.Forms.Timer end = new System.Windows.Forms.Timer(); end.Interval = 120000; end.Tick += delegate { Close(); }; end.Start();
                if (rf == null) return;
                File.WriteAllText(rf, "session started" + Environment.NewLine);
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer(); t.Interval = int.Parse(rd ?? "1500");
                t.Tick += delegate { t.Stop(); File.AppendAllText(rf, rt + Environment.NewLine); if (log != null) File.AppendAllText(log, "READY|" + DateTime.Now.Ticks + Environment.NewLine); };
                t.Start();
            };
        }
    }

    static class Program
    {
        public static string Arg(string[] a, string name) { for (int i = 0; i + 1 < a.Length; i++) if (string.Equals(a[i], name, StringComparison.OrdinalIgnoreCase)) return a[i + 1]; return null; }
        static bool Has(string[] a, string name) { foreach (string s in a) if (string.Equals(s, name, StringComparison.OrdinalIgnoreCase)) return true; return false; }

        // Next to the program when that folder can be written to, otherwise in the user's own settings folder.
        static string DefaultFile()
        {
            string here = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "apps.ini");
            string mine = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScLauncher", "apps.ini");
            try { using (FileStream f = new FileStream(here + ".test", FileMode.Create, FileAccess.Write, FileShare.None, 8, FileOptions.DeleteOnClose)) { } return here; }
            catch { Directory.CreateDirectory(Path.GetDirectoryName(mine)); if (File.Exists(here) && !File.Exists(mine)) File.Copy(here, mine); return mine; }
        }

        [STAThread]
        static int Main(string[] a)
        {
            Native.MakeDpiAware();
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if (Has(a, "-standin")) { Application.Run(new StandIn(a)); return 0; }
            string cul = Arg(a, "-culture");
            if (cul != null) Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = new System.Globalization.CultureInfo(cul);
            if (Has(a, "-selftest")) return SelfTest.Run(Arg(a, "-selftest"));
            if (Has(a, "-selftest3")) return SelfTest3.Run(Arg(a, "-selftest3"), Arg(a, "-part") ?? "");
            if (Has(a, "-selftest2")) return SelfTest2.Run(Arg(a, "-selftest2"));
            L.Set("auto");

            string file = Arg(a, "-config");
            if (file == null)
            {
                if (Application.ExecutablePath.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(L.T("Please unzip SC Launcher into a folder of its own first, then start it from there.", "Lütfen önce SC Launcher'ı bir klasöre çıkar, sonra oradan başlat."), "SC Launcher");
                    return 3;
                }
                file = DefaultFile();
            }
            file = Path.GetFullPath(file);
            FindOptions pc = Arg(a, "-fakepc") != null ? FindOptions.Fake(Path.GetFullPath(Arg(a, "-fakepc"))) : null;
            Config c = null; bool setup = !File.Exists(file);
            if (!setup)
            {
                try { c = Config.Load(file); if (c.Apps.Count == 0) setup = true; else L.Set(c.Language); }
                catch (Exception x) { MessageBox.Show(L.T("Can't read the app list:", "Uygulama listesi okunamıyor:") + "\n" + file + "\n\n" + x.Message, "SC Launcher"); return 2; }
            }
            if (setup && Has(a, "-dryrun")) { c = Config.New(file); c.Apps = Finder.Find(pc ?? FindOptions.Real()); }
            if (Has(a, "-dryrun"))
            {
                string t = Starter.DryRun(c), o = Arg(a, "-out");
                if (o != null) File.WriteAllText(o, t); else MessageBox.Show(t, "SC Launcher");
                return 0;
            }
            Log.File = Path.Combine(Path.GetDirectoryName(file), "sclauncher.log");
            // One copy per app list. Starting it again tells the open copy to start whatever is missing.
            string id = "ScLauncher-" + file.ToLowerInvariant().GetHashCode().ToString("x");
            bool first, made;
            using (Mutex m = new Mutex(true, id, out first))
            using (EventWaitHandle again = new EventWaitHandle(false, EventResetMode.AutoReset, id + "-again", out made))
            {
                if (!first) { again.Set(); return 0; }
                if (setup)
                {
                    using (ListEditor ed = new ListEditor(c ?? Config.New(file), true, pc ?? FindOptions.Real())) { Application.Run(ed); if (!ed.Saved) return 0; }
                    c = Config.Load(file); L.Set(c.Language);
                    if (c.Apps.Count == 0) return 0;
                }
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log.Write("error: " + e.Exception); };
                Log.Write("SC Launcher started, " + c.Apps.Count + " apps in the list");
                Application.Run(new Panel(c, !Has(a, "-nostart"), again, Arg(a, "-snapshot")));
                GC.KeepAlive(m);
            }
            return 0;
        }
    }
}
