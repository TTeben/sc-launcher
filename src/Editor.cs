// The window for choosing apps: shown on the first start, and from "Edit list".
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ScLauncher
{
    class ListEditor : Form
    {
        public readonly Config Cfg; readonly FindOptions find; readonly bool first;
        public bool Saved;
        readonly ListView list = new ListView(); readonly Label intro = new Label(), note = new Label();
        readonly Button add = new Button(), search = new Button(), remove = new Button(), up = new Button(), down = new Button(), ok = new Button(), cancel = new Button();
        readonly CheckBox closeSelf = new CheckBox(), closeApps = new CheckBox();
        readonly ComboBox lang = new ComboBox(); bool filling; string noteEn = "", noteTr = "";

        public ListEditor(Config c, bool first, FindOptions o)
        {
            Cfg = c; this.first = first; find = o;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9f); ClientSize = new Size(720, 492); MinimumSize = new Size(620, 450);
            StartPosition = FormStartPosition.CenterScreen; BackColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            AnchorStyles tr = AnchorStyles.Top | AnchorStyles.Right, bl = AnchorStyles.Bottom | AnchorStyles.Left, br = AnchorStyles.Bottom | AnchorStyles.Right;
            intro.SetBounds(16, 12, 688, 40); intro.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            list.SetBounds(16, 58, 540, 300); list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            list.View = View.Details; list.CheckBoxes = true; list.FullRowSelect = true; list.HideSelection = false; list.MultiSelect = false; list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.Columns.Add("", 160); list.Columns.Add("", 355);
            Button[] side = { add, search, remove, up, down };
            for (int i = 0; i < side.Length; i++) { side[i].SetBounds(570, 58 + i * 36, 134, 30); side[i].Anchor = tr; Controls.Add(side[i]); }
            closeSelf.SetBounds(18, 364, 686, 24); closeSelf.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; closeSelf.Checked = c.CloseSelf;
            closeApps.SetBounds(18, 388, 686, 24); closeApps.Anchor = closeSelf.Anchor; closeApps.Checked = c.CloseApps;
            closeSelf.CheckedChanged += delegate { Cfg.CloseSelf = closeSelf.Checked; Config.SetKey(Cfg.PanelRaw, "closewithlauncher", closeSelf.Checked ? "yes" : "no"); };
            closeApps.CheckedChanged += delegate { Cfg.CloseApps = closeApps.Checked; Config.SetKey(Cfg.PanelRaw, "closeapps", closeApps.Checked ? "yes" : "no"); };
            note.SetBounds(16, 418, 688, 20); note.ForeColor = Color.FromArgb(150, 80, 0); note.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lang.SetBounds(16, 450, 120, 26); lang.Anchor = bl; lang.DropDownStyle = ComboBoxStyle.DropDownList; lang.Items.Add("English"); lang.Items.Add("T\u00FCrk\u00E7e");
            ok.SetBounds(414, 446, 170, 32); ok.Anchor = br; cancel.SetBounds(594, 446, 110, 32); cancel.Anchor = br;
            Controls.AddRange(new Control[] { intro, list, closeSelf, closeApps, note, lang, ok, cancel });
            lang.SelectedIndex = L.Tr ? 1 : 0;
            lang.SelectedIndexChanged += delegate { L.Tr = lang.SelectedIndex == 1; Config.SetKey(Cfg.PanelRaw, "language", L.Tr ? "tr" : "en"); Cfg.Language = L.Tr ? "tr" : "en"; Texts(); };
            add.Click += delegate { Pick(); }; search.Click += delegate { Search(); }; remove.Click += delegate { RemoveSelected(); };
            up.Click += delegate { MoveSelected(-1); }; down.Click += delegate { MoveSelected(1); };
            ok.Click += delegate { if (SaveList()) Close(); }; cancel.Click += delegate { Close(); };
            list.ItemChecked += delegate(object s, ItemCheckedEventArgs e) { if (filling) return; AppEntry a = (AppEntry)e.Item.Tag; a.Auto = e.Item.Checked; Config.SetKey(a.Raw, "auto", a.Auto ? "yes" : "no"); };
            list.SelectedIndexChanged += delegate { Buttons(); };
            ResumeLayout(false); PerformAutoScale();
            if (first) Search(); else Fill(null);
            Texts();
        }

        void Texts()
        {
            Text = "SC Launcher - " + L.T("choose your apps", "uygulamalar\u0131n\u0131 se\u00E7");
            intro.Text = first ? L.T("Welcome! These are the Star Citizen apps found on this PC. Tick the ones that should start automatically; the others stay in the panel with a Start button. Nothing starts until you save.",
                                     "Ho\u015F geldin! Bu bilgisayarda bulunan Star Citizen uygulamalar\u0131 a\u015Fa\u011F\u0131da. Otomatik a\u00E7\u0131lmas\u0131n\u0131 istediklerini i\u015Faretle; di\u011Ferleri panelde Ba\u015Flat d\u00FC\u011Fmesiyle durur. Kaydedene kadar hi\u00E7bir \u015Fey ba\u015Flat\u0131lmaz.")
                               : L.T("Tick the apps that should start automatically. They start from top to bottom, and the RSI Launcher always starts last.",
                                     "Otomatik a\u00E7\u0131lmas\u0131n\u0131 istedi\u011Fin uygulamalar\u0131 i\u015Faretle. Yukar\u0131dan a\u015Fa\u011F\u0131ya s\u0131rayla a\u00E7\u0131l\u0131rlar; RSI Launcher her zaman en son a\u00E7\u0131l\u0131r.");
            list.Columns[0].Text = L.T("App", "Uygulama"); list.Columns[1].Text = L.T("Location", "Konum");
            add.Text = L.T("Add app...", "Uygulama ekle..."); search.Text = L.T("Find apps", "Uygulamalar\u0131 bul"); remove.Text = L.T("Remove", "Kald\u0131r");
            up.Text = L.T("Move up", "Yukar\u0131 ta\u015F\u0131"); down.Text = L.T("Move down", "A\u015Fa\u011F\u0131 ta\u015F\u0131");
            ok.Text = first ? L.T("Save and start", "Kaydet ve ba\u015Flat") : L.T("Save", "Kaydet"); cancel.Text = L.T("Cancel", "Vazge\u00E7");
            closeSelf.Text = L.T("When the RSI Launcher closes, close SC Launcher too", "RSI Launcher kapanınca SC Launcher da kapansın");
            closeApps.Text = L.T("When the RSI Launcher closes, close the apps SC Launcher opened", "RSI Launcher kapanınca SC Launcher'ın açtığı uygulamalar da kapansın");
            Note(noteEn, noteTr); Buttons();
        }

        void Note(string en, string tr)
        {
            noteEn = en; noteTr = tr;
            note.Text = en.Length > 0 ? L.T(en, tr) : Cfg.Launcher() == null ? L.T("The RSI Launcher was not found. Click \"Add app...\" and pick RSI Launcher.exe.", "RSI Launcher bulunamad\u0131. \"Uygulama ekle...\" d\u00FC\u011Fmesiyle RSI Launcher.exe dosyas\u0131n\u0131 se\u00E7.") : "";
        }

        AppEntry Selected() { return list.SelectedItems.Count == 0 ? null : (AppEntry)list.SelectedItems[0].Tag; }

        void Fill(AppEntry select)
        {
            Cfg.LauncherLast(); filling = true; list.BeginUpdate(); list.Items.Clear();
            foreach (AppEntry a in Cfg.Apps)
            {
                ListViewItem i = new ListViewItem(a.Name); i.SubItems.Add(a.Path); i.Checked = a.Auto; i.Tag = a; i.ToolTipText = a.Path;
                if (!File.Exists(a.Path)) i.ForeColor = Color.Firebrick;
                list.Items.Add(i); if (a == select) i.Selected = true;
            }
            list.EndUpdate(); filling = false; Buttons();
        }

        void Buttons()
        {
            AppEntry a = Selected(); int i = a == null ? -1 : Cfg.Apps.IndexOf(a), last = Cfg.Apps.Count - (Cfg.Launcher() == null ? 1 : 2);
            remove.Enabled = a != null; up.Enabled = a != null && !a.IsLauncher && i > 0; down.Enabled = a != null && !a.IsLauncher && i < last;
        }

        void Search()
        {
            Cursor = Cursors.WaitCursor; int n = 0;
            foreach (AppEntry e in Finder.Find(find))
            {
                bool have = false;
                foreach (AppEntry a in Cfg.Apps) if (string.Equals(a.Name, e.Name, StringComparison.OrdinalIgnoreCase) || string.Equals(a.Path, e.Path, StringComparison.OrdinalIgnoreCase)) have = true;
                if (!have) { Cfg.Apps.Add(e); n++; }
            }
            Cursor = Cursors.Default; Fill(null);
            if (Cfg.Launcher() == null) Note("", ""); else Note(n + " app(s) found and added.", n + " uygulama bulundu ve eklendi.");
        }

        void Pick()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = L.T("Pick a program or shortcut", "Bir program veya k\u0131sayol se\u00E7");
                d.Filter = L.T("Programs and shortcuts", "Programlar ve k\u0131sayollar") + "|*.exe;*.lnk;*.url;*.bat;*.cmd"; d.DereferenceLinks = true;
                if (d.ShowDialog(this) == DialogResult.OK) AddFile(d.FileName);
            }
        }

        public void AddFile(string path)
        {
            AppEntry e = Finder.FromFile(path);
            if (e.IsLauncher && Cfg.Launcher() != null) { AppEntry l = Cfg.Launcher(); l.Path = path; Config.SetKey(l.Raw, "path", Config.Short(path)); Fill(l); Note("RSI Launcher location updated.", "RSI Launcher konumu g\u00FCncellendi."); return; }
            string name = e.Name; int n = 2;
            while (Cfg.Find(name) != null || name.ToLowerInvariant() == "panel") name = e.Name + " " + n++;
            e.Raw[0] = "[" + name + "]"; e.Name = name;
            Cfg.Apps.Add(e); Fill(e); Note(name + " added.", name + " eklendi.");
        }

        public void SetClosing(bool self, bool apps) { closeSelf.Checked = self; closeApps.Checked = apps; }
        public void PlainColors() { foreach (ListViewItem i in list.Items) i.ForeColor = SystemColors.WindowText; } // example paths in the help picture
        public void SelectApp(string name) { foreach (ListViewItem i in list.Items) i.Selected = i.Text == name; }
        public void RemoveSelected() { AppEntry a = Selected(); if (a == null) return; Cfg.Apps.Remove(a); Fill(null); Note(a.Name + " removed from the list. The program itself is untouched.", a.Name + " listeden kald\u0131r\u0131ld\u0131. Program\u0131n kendisine dokunulmad\u0131."); }

        public void MoveSelected(int by)
        {
            AppEntry a = Selected(); if (a == null || a.IsLauncher) return;
            int i = Cfg.Apps.IndexOf(a), j = i + by;
            if (j < 0 || j >= Cfg.Apps.Count || Cfg.Apps[j].IsLauncher) return;
            Cfg.Apps.RemoveAt(i); Cfg.Apps.Insert(j, a); Fill(a);
        }

        public bool SaveList()
        {
            try { Cfg.Save(); Saved = true; return true; }
            catch (Exception x) { MessageBox.Show(this, L.T("The list could not be saved:", "Liste kaydedilemedi:") + "\n" + Cfg.File + "\n\n" + x.Message, "SC Launcher"); return false; }
        }
    }
}
