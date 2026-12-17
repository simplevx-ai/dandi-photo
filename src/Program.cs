﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Dandi
{
    static class Program
    {
        public const string Version = "1.1.0";

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--selftest") return SelfTest.Run(args[1], args.Length > 2 ? args[2] : null);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length >= 3 && args[0] == "--shot") // 화면 점검용: 창을 화면 밖에 그려 그림으로 저장  --shot <png> <원본> [현장명] [규칙]
            {
                var f = new MainForm { Shot = true, StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), ShowInTaskbar = false };
                f.Shown += async (s, e) => { f.Demo(args[2], args.Length > 3 ? args[3] : null, args.Length > 4 ? args[4] : null); await Task.Delay(2500); using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height)); b.Save(args[1]); } if (args.Length > 5) f.ShotDialog(args[5]); f.Close(); };
                Application.Run(f);
                return 0;
            }
            Application.Run(new MainForm());
            return 0;
        }
    }

    class MainForm : Form
    {
        static readonly Color Navy = Color.FromArgb(0x16, 0x28, 0x48), Mint = Color.FromArgb(0x64, 0xE2, 0xC8), Blue = Color.FromArgb(0x26, 0x71, 0xD9),
            Orange = Color.FromArgb(0xB4, 0x53, 0x09), Gray = Color.FromArgb(0x64, 0x74, 0x8B);
        readonly Font F = new Font("Malgun Gothic", 10.5f), FB = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);

        TextBox txtSrc, txtDst, txtPrefix, txtSite, txtRule;
        CheckBox chkSub, chkDup;
        ComboBox cboLayout, cboName, cboRules;
        RadioButton rbCopy, rbMove;
        Button btnPreview, btnRun, btnStop, btnUndo, btnOpen, btnRuleLoad, btnRuleSave, btnRuleDel;
        ListView list;
        ProgressBar bar;
        Label status, lblExample;
        bool autoDst = true;
        CancellationTokenSource cts;
        readonly string settingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DandiPhoto", "settings.txt");
        readonly string rulesFile = RuleStore.DefaultFile;
        List<RulePreset> rules = new List<RulePreset>();

        /// 화면 점검(--shot) 때는 창을 띄워도 다른 창의 포커스를 뺏지 않음
        public bool Shot;
        protected override bool ShowWithoutActivation => Shot;

        public MainForm()
        {
            Text = "단디 사진정리 v" + Program.Version + " · 무료 · 만든이 단디";
            Font = F; BackColor = Color.White;
            int h = 900;
            try { h = Math.Min(900, Math.Max(640, Screen.FromPoint(Cursor.Position).WorkingArea.Height - 10)); } catch { }
            Size = new Size(1040, h); MinimumSize = new Size(820, 640);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            AllowDrop = true;
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) =>
            {
                var p = ((string[])e.Data.GetData(DataFormats.FileDrop)).FirstOrDefault();
                if (p != null && File.Exists(p)) p = Path.GetDirectoryName(p);
                if (p != null && Directory.Exists(p)) SetSrc(p);
            };
            Build();
            LoadSettings();
            LoadRules();
            UpdateExample();
            FormClosing += (s, e) => { if (ShowInTaskbar) SaveSettings(); };
        }

        void Build()
        {
            // ── 머리말 ──
            var head = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Navy, Padding = new Padding(14, 10, 14, 10) };
            var logo = new PictureBox { Size = new Size(56, 56), Location = new Point(14, 11), SizeMode = PictureBoxSizeMode.Zoom };
            try { using (var st = typeof(Program).Assembly.GetManifestResourceStream("logo.png")) if (st != null) logo.Image = Image.FromStream(st); } catch { }
            var t1 = new Label { Text = "단디 사진정리", ForeColor = Color.White, Font = new Font("Malgun Gothic", 17f, FontStyle.Bold), AutoSize = true, Location = new Point(80, 8), BackColor = Color.Transparent };
            var t2 = new Label { Text = "무료 · 만든이 단디   |   사진·동영상을 날짜·종류·현장별 폴더로 나누고 이름까지 붙여 줍니다", ForeColor = Mint, Font = new Font("Malgun Gothic", 10f, FontStyle.Bold), AutoSize = true, Location = new Point(82, 44), BackColor = Color.Transparent };
            head.Controls.AddRange(new Control[] { logo, t1, t2 });

            // ── 설정 칸 ──
            var tbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(12, 10, 12, 4) };
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            txtSrc = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(4, 6, 4, 6) };
            txtSrc.Leave += (s, e) => SetSrc(txtSrc.Text.Trim());
            var bSrc = Btn("찾기…", (s, e) => { var p = PickFolder("정리할 사진이 들어 있는 폴더를 고르세요", txtSrc.Text); if (p != null) SetSrc(p); });
            AddRow(tbl, "① 정리할 폴더", txtSrc, bSrc);
            chkSub = new CheckBox { Text = "하위 폴더 안의 사진까지 함께 정리   (폴더를 이 창에 끌어다 놓아도 됩니다)", AutoSize = true, Checked = true, Margin = new Padding(4, 0, 4, 6) };
            AddRow(tbl, "", chkSub, null);

            txtDst = new TextBox { Dock = DockStyle.Fill, Margin = new Padding(4, 6, 4, 6) };
            txtDst.TextChanged += (s, e) => { if (txtDst.Focused) autoDst = false; };
            var bDst = Btn("찾기…", (s, e) => { var p = PickFolder("정리한 사진을 넣을 폴더를 고르세요", txtDst.Text); if (p != null) { txtDst.Text = p; autoDst = false; } });
            AddRow(tbl, "② 넣을 폴더", txtDst, bDst);

            cboLayout = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 460, Margin = new Padding(4, 6, 4, 6) };
            cboLayout.Items.AddRange(Organizer.Layouts); cboLayout.SelectedIndex = 1;
            cboLayout.SelectedIndexChanged += (s, e) => UpdateExample();
            AddRow(tbl, "③ 폴더 나누기", cboLayout, null);

            // ── ③ 안: 현장명 · 폴더 이름 규칙 · 저장한 규칙 ──
            var flowSite = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            txtSite = new TextBox { Width = 330, Margin = new Padding(4, 6, 10, 6) };
            txtSite.TextChanged += (s, e) => { if (txtSite.Focused) UseRule(); UpdateExample(); };
            flowSite.Controls.AddRange(new Control[] { txtSite, Hint("폴더 이름에 들어갈 현장 이름   (예: 대구 수성구 OO아파트)") });
            AddRow(tbl, "   현장명", flowSite, null);

            txtRule = new TextBox { Width = 330, Text = FolderRule.DefaultRule, Margin = new Padding(4, 6, 4, 2) };
            txtRule.TextChanged += (s, e) =>
            {
                if (txtRule.Focused) UseRule();
                UpdateExample();
                // 저장한 규칙과 글자가 같으면 목록에서도 그 규칙을 보여 줌 (불러오기는 하지 않음)
                string now = txtRule.Text.Trim();
                if (cboRules == null || (cboRules.SelectedItem is RulePreset cur && cur.Rule == now)) return;
                int i = rules.FindIndex(p => p.Rule == now);
                if (i >= 0 && i < cboRules.Items.Count) cboRules.SelectedIndex = i;
            };
            AddRow(tbl, "   폴더 이름 규칙", txtRule, null);
            txtRule.Anchor = AnchorStyles.Left;

            var flowEx = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 0, 2) };
            lblExample = new Label { AutoSize = true, ForeColor = Blue, Margin = new Padding(4, 2, 4, 2) };
            var lblHelp = new Label { AutoSize = true, Text = FolderRule.Help, Font = new Font("Malgun Gothic", 9f), ForeColor = Gray, Margin = new Padding(4, 0, 4, 4) };
            flowEx.Controls.AddRange(new Control[] { lblExample, lblHelp });
            AddRow(tbl, "", flowEx, null);

            var flowRules = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            cboRules = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330, Margin = new Padding(4, 6, 10, 6) };
            btnRuleLoad = SmallBtn("불러오기", (s, e) => LoadRule());
            btnRuleSave = SmallBtn("지금 규칙 저장", (s, e) => SaveRule());
            btnRuleDel = SmallBtn("지우기", (s, e) => DeleteRule());
            flowRules.Controls.AddRange(new Control[] { cboRules, btnRuleLoad, btnRuleSave, btnRuleDel });
            AddRow(tbl, "   저장한 규칙", flowRules, null);

            var flowName = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            cboName = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360, Margin = new Padding(4, 6, 10, 6) };
            cboName.Items.AddRange(Organizer.Namings); cboName.SelectedIndex = 1;
            cboName.SelectedIndexChanged += (s, e) => txtPrefix.Enabled = cboName.SelectedIndex == 2;
            txtPrefix = new TextBox { Width = 130, Text = "현장", Enabled = false, Margin = new Padding(4, 6, 4, 6) };
            flowName.Controls.AddRange(new Control[] { cboName, new Label { Text = "앞글자:", AutoSize = true, Margin = new Padding(4, 10, 0, 0) }, txtPrefix });
            AddRow(tbl, "④ 파일 이름", flowName, null);

            var flowHow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            rbCopy = new RadioButton { Text = "복사  (원본은 그대로 둠 · 추천)", AutoSize = true, Checked = true, Margin = new Padding(4, 6, 20, 6) };
            rbMove = new RadioButton { Text = "이동  (원본 자리에서 옮김)", AutoSize = true, Margin = new Padding(4, 6, 4, 6) };
            flowHow.Controls.AddRange(new Control[] { rbCopy, rbMove });
            AddRow(tbl, "⑤ 방법", flowHow, null);
            chkDup = new CheckBox { Text = "똑같은 사진(내용이 완전히 같은 파일)은 한 번만 넣기", AutoSize = true, Checked = true, Margin = new Padding(4, 6, 4, 6) };
            AddRow(tbl, "⑥ 같은 사진", chkDup, null);

            // ── 버튼 ──
            var flowBtn = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(14, 4, 14, 8) };
            btnPreview = Btn("미리 보기", (s, e) => Preview(), Blue);
            btnRun = Btn("정리 시작", (s, e) => RunAll(), Navy);
            btnStop = Btn("멈춤", (s, e) => cts?.Cancel()); btnStop.Enabled = false;
            btnUndo = Btn("되돌리기", (s, e) => UndoLast());
            btnOpen = Btn("결과 폴더 열기", (s, e) => { if (Directory.Exists(txtDst.Text)) Process.Start("explorer.exe", "\"" + txtDst.Text + "\""); else Msg("아직 결과 폴더가 없습니다."); });
            foreach (var b in new[] { btnPreview, btnRun, btnStop, btnUndo, btnOpen }) { b.Height = 40; b.MinimumSize = new Size(130, 40); flowBtn.Controls.Add(b); }

            // ── 표 ──
            list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false };
            list.Columns.Add("원래 파일", 230); list.Columns.Add("날짜", 140); list.Columns.Add("날짜 찾은 곳", 100); list.Columns.Add("종류", 80); list.Columns.Add("새 위치 (넣을 폴더 기준)", 420);
            list.DoubleClick += (s, e) => { if (list.SelectedItems.Count > 0 && list.SelectedItems[0].Tag is string p && File.Exists(p)) Process.Start("explorer.exe", "/select,\"" + p + "\""); };

            // ── 아래 상태 ──
            var foot = new Panel { Dock = DockStyle.Bottom, Height = 78, Padding = new Padding(14, 6, 14, 6) };
            bar = new ProgressBar { Dock = DockStyle.Top, Height = 16 };
            status = new Label { Dock = DockStyle.Fill, Text = "① 정리할 폴더를 고르고 [미리 보기]를 누르세요. 미리 보기는 파일을 건드리지 않습니다.", ForeColor = Color.FromArgb(0x33, 0x41, 0x55), Padding = new Padding(0, 6, 0, 0) };
            foot.Controls.Add(status); foot.Controls.Add(bar);

            Controls.Add(list);
            Controls.Add(foot);
            Controls.Add(flowBtn);
            Controls.Add(tbl);
            Controls.Add(head);
        }

        public void Demo(string src, string site = null, string rule = null)
        {
            autoDst = true; SetSrc(src);
            if (site != null) txtSite.Text = site;
            if (rule != null) txtRule.Text = rule;
            if (site != null || rule != null) cboLayout.SelectedIndex = FolderRule.LayoutIndex;
            Preview();
        }

        Label Hint(string text) => new Label { Text = text, AutoSize = true, ForeColor = Gray, Margin = new Padding(4, 10, 0, 0) };

        Button SmallBtn(string text, EventHandler click)
        {
            var b = Btn(text, click);
            b.Font = F; b.Padding = new Padding(6, 0, 6, 0); b.Margin = new Padding(2, 5, 4, 5);
            return b;
        }

        // ── 폴더 이름 규칙 ──

        /// 현장명·규칙 칸을 고치면 ③을 '내 규칙대로'로 바꿔 줌
        void UseRule() { if (cboLayout.SelectedIndex != FolderRule.LayoutIndex) cboLayout.SelectedIndex = FolderRule.LayoutIndex; }

        void UpdateExample()
        {
            if (lblExample == null || txtRule == null || txtSite == null) return;
            string t = FolderRule.Example(txtRule.Text, txtSite.Text, out bool warn);
            bool on = cboLayout.SelectedIndex == FolderRule.LayoutIndex;
            if (!on) t += "      (지금은 안 씀 — ③에서 ‘내 규칙대로’를 고르면 이 규칙으로 폴더를 만듭니다)";
            lblExample.Text = t;
            lblExample.ForeColor = !on ? Gray : warn ? Orange : Blue;
        }

        void LoadRules()
        {
            try { rules = RuleStore.Load(rulesFile); }
            catch (Exception ex) { rules = RuleStore.Defaults(); Status("저장한 규칙 파일을 읽지 못해 기본 규칙을 보여 줍니다: " + ex.Message); }
            FillRules(null);
        }

        void FillRules(string select)
        {
            cboRules.Items.Clear();
            foreach (var p in rules) cboRules.Items.Add(p);
            int i = select == null ? -1 : rules.FindIndex(p => p.Name == select);
            if (i < 0) i = rules.FindIndex(p => p.Rule == txtRule.Text.Trim());
            if (i < 0 && rules.Count > 0) i = 0;
            cboRules.SelectedIndex = i;
            btnRuleLoad.Enabled = btnRuleDel.Enabled = rules.Count > 0;
        }

        bool WriteRules()
        {
            try { RuleStore.Save(rulesFile, rules); return true; }
            catch (Exception ex)
            {
                Msg("규칙을 저장하지 못했습니다.\n" + ex.Message, MessageBoxIcon.Warning);
                LoadRules();
                return false;
            }
        }

        void LoadRule()
        {
            if (!(cboRules.SelectedItem is RulePreset p)) { Msg("불러올 규칙을 목록에서 골라 주세요."); return; }
            txtRule.Text = p.Rule;
            if (p.Site.Length > 0) txtSite.Text = p.Site;
            UseRule(); UpdateExample();
            Status($"‘{p.Name}’ 규칙을 불러왔습니다. [미리 보기]로 폴더 이름을 확인해 보세요.");
            if (FolderRule.UsesSite(p.Rule) && FolderRule.CleanName(txtSite.Text).Length == 0) txtSite.Focus();
        }

        void SaveRule()
        {
            string rule = txtRule.Text.Trim();
            string err = FolderRule.Check(rule, "현장명"); // 규칙 글자만 검사 (현장명은 비어도 저장 가능)
            if (err != null) { Msg(err, MessageBoxIcon.Warning); txtRule.Focus(); return; }
            string site = txtSite.Text.Trim();
            var r = AskName(rule.Replace("{", "").Replace("}", ""), site);
            if (r == null) return;
            string name = r.Value.name;
            int i = rules.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (i >= 0 && MessageBox.Show(this, $"‘{rules[i].Name}’ 이름이 이미 있습니다.\n지금 규칙으로 바꿔 저장할까요?", "단디 사진정리", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            var np = new RulePreset { Name = name, Rule = rule, Site = r.Value.withSite ? site : "" };
            if (i >= 0) rules[i] = np; else rules.Add(np);
            if (!WriteRules()) return;
            FillRules(name);
            Status($"‘{name}’ 규칙을 저장했습니다. 프로그램을 다시 켜도 [저장한 규칙] 목록에 남아 있습니다.");
        }

        void DeleteRule()
        {
            if (!(cboRules.SelectedItem is RulePreset p)) { Msg("지울 규칙을 목록에서 골라 주세요."); return; }
            if (MessageBox.Show(this, $"저장한 규칙 ‘{p.Name}’ 을(를) 목록에서 지울까요?\n(사진 파일은 건드리지 않습니다)", "단디 사진정리", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            rules.Remove(p);
            if (!WriteRules()) return;
            FillRules(null);
            Status($"‘{p.Name}’ 규칙을 목록에서 지웠습니다.");
        }

        class QuietForm : Form { public bool Quiet; protected override bool ShowWithoutActivation => Quiet; }

        QuietForm NameForm(string def, string site, out TextBox tb, out CheckBox chk)
        {
            var f = new QuietForm { Text = "규칙 저장 — 단디 사진정리", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
                StartPosition = FormStartPosition.CenterParent, Font = F, BackColor = Color.White, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(14) };
            try { f.Icon = Icon; } catch { }
            var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            tb = new TextBox { Text = def, Width = 420, Margin = new Padding(3, 4, 3, 6) };
            string shownSite = site.Length > 40 ? site.Substring(0, 40) + "…" : site;
            chk = new CheckBox { AutoSize = true, Enabled = site.Length > 0, Margin = new Padding(3, 4, 3, 10),
                Text = site.Length > 0 ? $"현장명도 같이 저장   (‘{shownSite}’ — 불러올 때 현장명 칸도 채워 줌)" : "현장명도 같이 저장   (지금 현장명 칸이 비어 있음)" };
            var ok = new Button { Text = "저장", DialogResult = DialogResult.OK, AutoSize = true, Font = FB, BackColor = Navy, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Padding = new Padding(10, 2, 10, 2) };
            var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel, AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(10, 2, 10, 2) };
            var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            btns.Controls.AddRange(new Control[] { ok, cancel });
            p.Controls.AddRange(new Control[] { new Label { Text = "목록에 보일 이름", AutoSize = true, Font = FB, ForeColor = Navy }, tb,
                new Label { Text = "규칙: " + txtRule.Text.Trim(), AutoSize = true, ForeColor = Gray }, chk, btns });
            f.Controls.Add(p);
            f.AcceptButton = ok; f.CancelButton = cancel;
            return f;
        }

        /// 화면 점검용: 저장 창을 화면 밖에 그려 그림으로 저장
        public void ShotDialog(string png)
        {
            using (var f = NameForm(txtRule.Text.Trim().Replace("{", "").Replace("}", ""), txtSite.Text.Trim(), out _, out _))
            {
                f.Quiet = true; f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-5000, -5000);
                f.Show(); Application.DoEvents();
                using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height)); b.Save(png); }
                f.Close();
            }
        }

        /// 저장할 이름 묻기 (+ 현장명도 같이 저장할지)
        (string name, bool withSite)? AskName(string def, string site)
        {
            using (var f = NameForm(def, site, out var tb, out var chk))
            {
                while (true)
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return null;
                    string name = tb.Text.Replace('\t', ' ').Trim();
                    if (name.Length > 0) return (name, chk.Checked);
                    Msg("저장할 이름을 적어 주세요.", MessageBoxIcon.Warning);
                }
            }
        }

        void AddRow(TableLayoutPanel t, string label, Control c, Control right)
        {
            int r = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(new Label { Text = label, AutoSize = true, Font = FB, ForeColor = Navy, Margin = new Padding(0, 10, 10, 0) }, 0, r);
            t.Controls.Add(c, 1, r);
            if (right != null) t.Controls.Add(right, 2, r); else t.SetColumnSpan(c, 2);
        }

        Button Btn(string text, EventHandler click, Color? back = null)
        {
            var b = new Button { Text = text, AutoSize = true, Font = FB, Padding = new Padding(10, 2, 10, 2), Margin = new Padding(4, 4, 6, 4), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = back ?? Color.FromArgb(0xCB, 0xD5, 0xE1);
            if (back.HasValue) { b.BackColor = back.Value; b.ForeColor = Color.White; }
            b.Click += click;
            return b;
        }

        string PickFolder(string desc, string start)
        {
            using (var d = new FolderBrowserDialog { Description = desc, ShowNewFolderButton = true })
            {
                if (Directory.Exists(start)) d.SelectedPath = start;
                return d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : null;
            }
        }

        void SetSrc(string p)
        {
            txtSrc.Text = p;
            if (autoDst && Directory.Exists(p))
            {
                var di = new DirectoryInfo(p);
                txtDst.Text = di.Parent != null ? Path.Combine(di.Parent.FullName, di.Name + "_정리") : Path.Combine(p, "정리");
            }
        }

        void Msg(string t, MessageBoxIcon ic = MessageBoxIcon.Information) => MessageBox.Show(this, t, "단디 사진정리", MessageBoxButtons.OK, ic);

        Options Opts()
        {
            string src = txtSrc.Text.Trim(), dst = txtDst.Text.Trim();
            if (!Directory.Exists(src)) { Msg("① 정리할 폴더를 먼저 골라 주세요.", MessageBoxIcon.Warning); return null; }
            if (dst.Length == 0) { Msg("② 넣을 폴더를 골라 주세요.", MessageBoxIcon.Warning); return null; }
            try { dst = Path.GetFullPath(dst); src = Path.GetFullPath(src); } catch { Msg("폴더 주소가 올바르지 않습니다.", MessageBoxIcon.Warning); return null; }
            if (string.Equals(src.TrimEnd('\\'), dst.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { Msg("정리할 폴더와 넣을 폴더는 달라야 합니다.", MessageBoxIcon.Warning); return null; }
            if (cboLayout.SelectedIndex == FolderRule.LayoutIndex)
            {
                string err = FolderRule.Check(txtRule.Text, txtSite.Text);
                if (err != null)
                {
                    Msg(err, MessageBoxIcon.Warning);
                    if (FolderRule.UsesSite(txtRule.Text) && FolderRule.CleanName(txtSite.Text).Length == 0) txtSite.Focus(); else txtRule.Focus();
                    return null;
                }
            }
            return new Options { Src = src, Dst = dst, Sub = chkSub.Checked, Layout = cboLayout.SelectedIndex, Naming = cboName.SelectedIndex, Prefix = txtPrefix.Text, Move = rbMove.Checked, SkipDup = chkDup.Checked,
                                 Rule = txtRule.Text.Trim(), Site = txtSite.Text.Trim() };
        }

        void Busy(bool on)
        {
            foreach (Control c in new Control[] { btnPreview, btnRun, btnUndo, btnOpen, txtSrc, txtDst, cboLayout, cboName, chkSub, chkDup, rbCopy, rbMove, txtSite, txtRule, cboRules, btnRuleSave }) c.Enabled = !on;
            btnRuleLoad.Enabled = btnRuleDel.Enabled = !on && rules.Count > 0;
            txtPrefix.Enabled = !on && cboName.SelectedIndex == 2;
            btnStop.Enabled = on;
            UseWaitCursor = on;
        }

        void Status(string t) { if (InvokeRequired) BeginInvoke(new Action(() => status.Text = t)); else status.Text = t; }

        async Task<List<Item>> MakePlan(Options o)
        {
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            bar.Style = ProgressBarStyle.Marquee;
            try { return await Task.Run(() => Organizer.Plan(o, Status, ct)); }
            finally { bar.Style = ProgressBarStyle.Blocks; bar.Value = 0; }
        }

        void Show(Options o, List<Item> items)
        {
            list.BeginUpdate(); list.Items.Clear();
            foreach (var it in items.Take(2000))
            {
                var row = new ListViewItem(new[] { Path.GetFileName(it.Src), it.Date.ToString("yyyy-MM-dd HH:mm"), it.DateFrom, it.Kind, it.Skip ? it.Note : it.Dst.Substring(o.Dst.Length).TrimStart('\\') }) { Tag = it.Src };
                if (it.Skip) row.ForeColor = Color.Gray;
                else if (it.DateFrom == "파일 날짜") row.ForeColor = Color.FromArgb(0xB4, 0x53, 0x09);
                list.Items.Add(row);
            }
            list.EndUpdate();
        }

        string Summary(List<Item> items)
        {
            int ok = items.Count(i => !i.Skip), dup = items.Count(i => i.Skip);
            var by = items.Where(i => !i.Skip).GroupBy(i => i.DateFrom).Select(g => g.Key + " " + g.Count()).ToArray();
            var kinds = items.Where(i => !i.Skip).GroupBy(i => i.Kind).Select(g => g.Key + " " + g.Count()).ToArray();
            int folders = items.Where(i => !i.Skip && i.Dst != null).Select(i => Path.GetDirectoryName(i.Dst)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            return $"사진·동영상 {items.Count}개 → 정리할 것 {ok}개 (폴더 {folders}개)" + (dup > 0 ? $" · 같은 사진 {dup}개 건너뜀" : "") +
                   (kinds.Length > 0 ? "   |   " + string.Join(", ", kinds) : "") + (by.Length > 0 ? "   |   날짜: " + string.Join(", ", by) : "") +
                   (items.Count > 2000 ? "   (표에는 앞 2,000개만 보임)" : "");
        }

        async void Preview()
        {
            var o = Opts(); if (o == null) return;
            Busy(true);
            try
            {
                var items = await MakePlan(o);
                Show(o, items);
                Status(items.Count == 0 ? "이 폴더에서 사진·동영상을 찾지 못했습니다." : "미리 보기 — " + Summary(items) + "   ※ 주황 글씨 = 찍은 날짜를 못 찾아 파일 날짜로 정함");
            }
            catch (OperationCanceledException) { Status("멈췄습니다."); }
            catch (Exception ex) { Msg("미리 보기 중 문제: " + ex.Message, MessageBoxIcon.Error); }
            finally { Busy(false); }
        }

        async void RunAll()
        {
            var o = Opts(); if (o == null) return;
            Busy(true);
            try
            {
                var items = await MakePlan(o);
                Show(o, items);
                int n = items.Count(i => !i.Skip);
                if (n == 0) { Status("정리할 사진이 없습니다."); return; }
                string how = o.Move ? "이동" : "복사";
                if (MessageBox.Show(this, $"{n}개를 아래 폴더로 {how}합니다.\n\n{o.Dst}\n\n" + (o.Move ? "원본 자리에서 옮겨집니다. (되돌리기로 원래 자리로 돌릴 수 있음)\n다른 드라이브로 옮길 때는 먼저 복사하고, 내용이 똑같은지 확인한 뒤에만 원본을 지웁니다." : "원본은 그대로 남습니다.") + "\n\n시작할까요?",
                    "단디 사진정리", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) { Status("취소했습니다. 파일은 그대로입니다."); return; }
                cts = new CancellationTokenSource();
                var ct = cts.Token;
                bar.Value = 0;
                var r = await Task.Run(() => Organizer.Run(o, items, (i, total) => BeginInvoke(new Action(() => { bar.Maximum = Math.Max(1, total); bar.Value = Math.Min(i, total); status.Text = $"{how} 중… {i} / {total}"; })), ct));
                bar.Value = bar.Maximum;
                string err = r.errors.Count == 0 ? "" : $"\n\n문제 {r.errors.Count}건:\n" + string.Join("\n", r.errors.Take(10)) + (r.errors.Count > 10 ? "\n…" : "");
                Status($"끝 — {how} {r.done}개 · 건너뜀 {r.skipped}개 · 문제 {r.errors.Count}건.  되돌리려면 [되돌리기]");
                Msg($"정리를 마쳤습니다.\n\n{how}: {r.done}개\n건너뜀(같은 사진): {r.skipped}개{err}\n\n결과 폴더: {o.Dst}", r.errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
            catch (OperationCanceledException) { Status("멈췄습니다."); }
            catch (Exception ex) { Msg("정리 중 문제: " + ex.Message, MessageBoxIcon.Error); }
            finally { Busy(false); }
        }

        async void UndoLast()
        {
            string dst = txtDst.Text.Trim();
            string log = Organizer.LastLog(dst);
            if (log == null) { Msg("② 넣을 폴더에 되돌릴 정리 기록이 없습니다."); return; }
            int cnt = Math.Max(0, File.ReadAllLines(log).Length - 1);
            if (MessageBox.Show(this, $"마지막 정리({Path.GetFileNameWithoutExtension(log).Replace("기록_", "")}, {cnt}개)를 되돌립니다.\n\n· 이동한 파일 → 원래 자리로\n· 복사한 파일 → 휴지통으로 (원본은 그대로)\n\n되돌릴까요?",
                "단디 사진정리", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            Busy(true); bar.Style = ProgressBarStyle.Marquee; Status("되돌리는 중…");
            try
            {
                var r = await Task.Run(() => Organizer.Undo(log, dst));
                list.Items.Clear();
                Status($"되돌리기 끝 — {r.ok}개 · 문제 {r.errors.Count}건");
                Msg($"되돌렸습니다: {r.ok}개" + (r.errors.Count > 0 ? $"\n\n문제 {r.errors.Count}건:\n" + string.Join("\n", r.errors.Take(10)) : ""), r.errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
            catch (Exception ex) { Msg("되돌리기 중 문제: " + ex.Message, MessageBoxIcon.Error); }
            finally { bar.Style = ProgressBarStyle.Blocks; bar.Value = 0; Busy(false); }
        }

        void LoadSettings()
        {
            try
            {
                if (!File.Exists(settingsFile)) return;
                var d = File.ReadAllLines(settingsFile, Encoding.UTF8).Select(l => l.Split(new[] { '=' }, 2)).Where(a => a.Length == 2).ToDictionary(a => a[0], a => a[1]);
                string v;
                if (d.TryGetValue("src", out v) && Directory.Exists(v)) txtSrc.Text = v;
                if (d.TryGetValue("dst", out v) && v.Length > 0) { txtDst.Text = v; autoDst = d.TryGetValue("autodst", out var a) && a == "1"; }
                if (d.TryGetValue("sub", out v)) chkSub.Checked = v == "1";
                if (d.TryGetValue("dup", out v)) chkDup.Checked = v == "1";
                if (d.TryGetValue("move", out v)) rbMove.Checked = v == "1";
                if (d.TryGetValue("layout", out v) && int.TryParse(v, out int l) && l >= 0 && l < cboLayout.Items.Count) cboLayout.SelectedIndex = l;
                if (d.TryGetValue("naming", out v) && int.TryParse(v, out int n) && n >= 0 && n < cboName.Items.Count) cboName.SelectedIndex = n;
                if (d.TryGetValue("prefix", out v)) txtPrefix.Text = v;
                if (d.TryGetValue("site", out v)) txtSite.Text = v;
                if (d.TryGetValue("rule", out v) && v.Trim().Length > 0) txtRule.Text = v;
                rbCopy.Checked = !rbMove.Checked;
            }
            catch { }
        }

        void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
                File.WriteAllLines(settingsFile, new[] {
                    "src=" + txtSrc.Text, "dst=" + txtDst.Text, "autodst=" + (autoDst ? "1" : "0"), "sub=" + (chkSub.Checked ? "1" : "0"), "dup=" + (chkDup.Checked ? "1" : "0"),
                    "move=" + (rbMove.Checked ? "1" : "0"), "layout=" + cboLayout.SelectedIndex, "naming=" + cboName.SelectedIndex, "prefix=" + txtPrefix.Text,
                    "site=" + txtSite.Text, "rule=" + txtRule.Text }, Encoding.UTF8);
            }
            catch { }
        }
    }
}
