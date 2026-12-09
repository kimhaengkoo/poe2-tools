using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PoE2Price
{
    // 시세 오버레이 창: 옵션 체크 → 검색 → 최저가 목록
    internal class OverlayForm : Form
    {
        private static readonly Color BgColor = Color.FromArgb(24, 24, 28);
        private static readonly Color PanelColor = Color.FromArgb(34, 34, 40);
        private static readonly Color TextColor = Color.FromArgb(220, 220, 220);
        private static readonly Color DimColor = Color.FromArgb(130, 130, 140);

        private readonly Settings settings;
        private readonly TradeApi api;
        private Func<string> getLeague;

        private Label lblTitle, lblSub, lblStatus, lblSummary;
        private Button btnClose, btnSearch, btnWeb, btnMore;
        private Panel modPanel;
        private CheckBox chkIlvl, chkCorrupted, chkGemLevel;
        private TextBox txtIlvl, txtGemLevel;
        private ComboBox cboStatus;
        private ListView lvResults;

        private ParsedItem item;
        private readonly List<ModRow> rows = new List<ModRow>();
        private SearchResult lastResult;
        private int fetchedCount;
        private int searchSeq;
        private bool activatedOnce;
        private Point dragStart;

        private class ModRow
        {
            public ParsedMod Mod;
            public CheckBox Check;
            public TextBox Min, Max;
        }

        private static readonly string[][] StatusOptions = new string[][]
        {
            new[] { "available", "즉시구매+온라인" },
            new[] { "securable", "즉시구매만" },
            new[] { "online", "온라인(직거래)" },
            new[] { "any", "오프라인 포함" }
        };

        public OverlayForm(Settings s, TradeApi api, Func<string> getLeague)
        {
            settings = s;
            this.api = api;
            this.getLeague = getLeague;
            BuildUi();
        }

        protected override bool ShowWithoutActivation { get { return false; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW: 작업 표시줄/Alt+Tab에 안 보이게
                return cp;
            }
        }

        private void BuildUi()
        {
            Text = "PoE2 시세";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = BgColor;
            ForeColor = TextColor;
            Font = new Font("Malgun Gothic", 9f);
            Size = new Size(520, 640);
            Padding = new Padding(1);

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 58;
            header.BackColor = PanelColor;
            header.MouseDown += Header_MouseDown;
            header.MouseMove += Header_MouseMove;

            lblTitle = new Label();
            lblTitle.AutoSize = false;
            lblTitle.Location = new Point(10, 3);
            lblTitle.Size = new Size(468, 28);
            lblTitle.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold);
            lblTitle.MouseDown += Header_MouseDown;
            lblTitle.MouseMove += Header_MouseMove;

            lblSub = new Label();
            lblSub.AutoSize = false;
            lblSub.Location = new Point(10, 33);
            lblSub.Size = new Size(468, 22);
            lblSub.ForeColor = DimColor;
            lblSub.MouseDown += Header_MouseDown;
            lblSub.MouseMove += Header_MouseMove;

            btnClose = FlatButton("✕");
            btnClose.Size = new Size(32, 28);
            btnClose.Location = new Point(482, 4);
            btnClose.Click += delegate { Hide(); };

            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSub);
            header.Controls.Add(btnClose);

            modPanel = new Panel();
            modPanel.Dock = DockStyle.Top;
            modPanel.Height = 230;
            modPanel.AutoScroll = true;
            modPanel.BackColor = BgColor;

            Panel opts = new Panel();
            opts.Dock = DockStyle.Top;
            opts.Height = 64;
            opts.BackColor = PanelColor;

            chkIlvl = DarkCheck("아이템 레벨 ≥");
            chkIlvl.Location = new Point(10, 6);
            chkIlvl.Width = 110;
            txtIlvl = DarkText();
            txtIlvl.Location = new Point(122, 5);
            txtIlvl.Width = 40;

            chkGemLevel = DarkCheck("젬 레벨 ≥");
            chkGemLevel.Location = new Point(176, 6);
            chkGemLevel.Width = 86;
            txtGemLevel = DarkText();
            txtGemLevel.Location = new Point(264, 5);
            txtGemLevel.Width = 40;

            chkCorrupted = DarkCheck("타락 여부 일치");
            chkCorrupted.Location = new Point(320, 6);
            chkCorrupted.Width = 130;

            cboStatus = new ComboBox();
            cboStatus.DropDownStyle = ComboBoxStyle.DropDownList;
            cboStatus.Location = new Point(10, 34);
            cboStatus.Width = 150;
            cboStatus.FlatStyle = FlatStyle.Flat;
            cboStatus.BackColor = BgColor;
            cboStatus.ForeColor = TextColor;
            foreach (string[] so in StatusOptions) cboStatus.Items.Add(so[1]);

            btnSearch = FlatButton("검색");
            btnSearch.Location = new Point(170, 32);
            btnSearch.Size = new Size(80, 26);
            btnSearch.BackColor = Color.FromArgb(60, 90, 140);
            btnSearch.Click += delegate { RunSearch(); };

            btnWeb = FlatButton("웹에서 열기");
            btnWeb.Location = new Point(256, 32);
            btnWeb.Size = new Size(96, 26);
            btnWeb.Click += BtnWeb_Click;

            opts.Controls.AddRange(new Control[] { chkIlvl, txtIlvl, chkGemLevel, txtGemLevel, chkCorrupted, cboStatus, btnSearch, btnWeb });

            Panel statusBar = new Panel();
            statusBar.Dock = DockStyle.Top;
            statusBar.Height = 48;
            statusBar.BackColor = BgColor;

            lblSummary = new Label();
            lblSummary.AutoSize = false;
            lblSummary.Location = new Point(10, 2);
            lblSummary.Size = new Size(500, 24);
            lblSummary.Font = new Font(Font.FontFamily, 10f, FontStyle.Bold);
            lblSummary.ForeColor = Color.FromArgb(240, 200, 110);

            lblStatus = new Label();
            lblStatus.AutoSize = false;
            lblStatus.Location = new Point(10, 26);
            lblStatus.Size = new Size(500, 20);
            lblStatus.ForeColor = DimColor;

            statusBar.Controls.Add(lblSummary);
            statusBar.Controls.Add(lblStatus);

            lvResults = new ListView();
            lvResults.Dock = DockStyle.Fill;
            lvResults.View = View.Details;
            lvResults.FullRowSelect = true;
            lvResults.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lvResults.BackColor = BgColor;
            lvResults.ForeColor = TextColor;
            lvResults.BorderStyle = BorderStyle.None;
            lvResults.Columns.Add("가격", 130);
            lvResults.Columns.Add("판매자", 230);
            lvResults.Columns.Add("등록", 120);
            lvResults.OwnerDraw = true;
            lvResults.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(PanelColor)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Font, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height),
                    DimColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            };
            lvResults.DrawItem += delegate(object sender, DrawListViewItemEventArgs e) { e.DrawDefault = true; };
            lvResults.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e) { e.DrawDefault = true; };

            btnMore = FlatButton("다음 10개");
            btnMore.Dock = DockStyle.Bottom;
            btnMore.Height = 28;
            btnMore.Click += delegate { FetchMore(); };

            // Dock 순서: 마지막에 추가한 Top이 위로 가지 않도록 역순 추가
            Controls.Add(lvResults);
            Controls.Add(btnMore);
            Controls.Add(statusBar);
            Controls.Add(opts);
            Controls.Add(modPanel);
            Controls.Add(header);

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { Hide(); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { RunSearch(); e.Handled = true; e.SuppressKeyPress = true; }
            };
            Activated += delegate { activatedOnce = true; };
            Deactivate += delegate
            {
                if (settings.HideOnFocusLoss && activatedOnce && Visible) Hide();
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Color.FromArgb(70, 70, 80)))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        private void Header_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) dragStart = Cursor.Position;
        }

        private void Header_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Point now = Cursor.Position;
            Location = new Point(Location.X + now.X - dragStart.X, Location.Y + now.Y - dragStart.Y);
            dragStart = now;
        }

        private Button FlatButton(string text)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 80);
            b.BackColor = Color.FromArgb(48, 48, 56);
            b.ForeColor = TextColor;
            b.Cursor = Cursors.Hand;
            return b;
        }

        private CheckBox DarkCheck(string text)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.ForeColor = TextColor;
            c.BackColor = Color.Transparent;
            c.AutoSize = false;
            c.Height = 22;
            return c;
        }

        private TextBox DarkText()
        {
            TextBox t = new TextBox();
            t.BackColor = Color.FromArgb(44, 44, 52);
            t.ForeColor = TextColor;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.TextAlign = HorizontalAlignment.Center;
            return t;
        }

        private static Color RarityColor(string r)
        {
            switch (r)
            {
                case "magic": return Color.FromArgb(136, 136, 255);
                case "rare": return Color.FromArgb(255, 255, 119);
                case "unique": return Color.FromArgb(175, 96, 37);
                case "gem": return Color.FromArgb(27, 162, 155);
                case "currency": return Color.FromArgb(170, 158, 130);
                default: return Color.FromArgb(200, 200, 200);
            }
        }

        // ---------------- 아이템 표시 ----------------

        public void ShowItem(ParsedItem it, Point near)
        {
            item = it;
            lastResult = null;
            fetchedCount = 0;
            searchSeq++;

            lblTitle.Text = it.Title;
            lblTitle.ForeColor = RarityColor(it.Rarity);
            string sub = it.ItemClass;
            if (it.Name.Length > 0 && it.BaseLine.Length > 0) sub = it.BaseLine + " · " + sub;
            if (it.ItemLevel > 0) sub += " · iLvl " + it.ItemLevel;
            if (it.Corrupted) sub += " · 타락";
            sub += "   [" + settings.ServerLabel + " / " + (getLeague() ?? "리그 미선택") + "]";
            lblSub.Text = sub;

            BuildModRows();

            chkIlvl.Checked = false;
            txtIlvl.Text = it.ItemLevel > 0 ? it.ItemLevel.ToString() : "";
            chkIlvl.Enabled = txtIlvl.Enabled = it.ItemLevel > 0;
            chkGemLevel.Checked = it.Rarity == "gem" && it.GemLevel > 0;
            txtGemLevel.Text = it.GemLevel > 0 ? it.GemLevel.ToString() : "";
            chkGemLevel.Enabled = txtGemLevel.Enabled = it.Rarity == "gem";
            chkCorrupted.Checked = false;

            int si = 0;
            for (int i = 0; i < StatusOptions.Length; i++) if (StatusOptions[i][0] == settings.Status) si = i;
            cboStatus.SelectedIndex = si;

            lvResults.Items.Clear();
            lblSummary.Text = "";
            lblStatus.Text = "";
            btnMore.Enabled = false;

            PlaceNear(near);
            activatedOnce = false;
            Show();
            Activate();
            try { Native.SetForegroundWindow(Handle); } catch { }

            RunSearch();
        }

        private void PlaceNear(Point p)
        {
            Rectangle wa = Screen.FromPoint(p).WorkingArea;
            int x = p.X + 24;
            int y = p.Y - 80;
            if (x + Width > wa.Right) x = p.X - Width - 24;
            if (x < wa.Left) x = wa.Left;
            if (y + Height > wa.Bottom) y = wa.Bottom - Height;
            if (y < wa.Top) y = wa.Top;
            Location = new Point(x, y);
        }

        private void BuildModRows()
        {
            modPanel.SuspendLayout();
            modPanel.Controls.Clear();
            rows.Clear();
            int y = 4;

            if (item.Mods.Count == 0)
            {
                Label l = new Label();
                l.Text = item.Rarity == "unique" ? "고유 아이템: 이름과 베이스로 검색합니다." : "검색할 옵션이 없습니다. 베이스 유형으로 검색합니다.";
                l.ForeColor = DimColor;
                l.AutoSize = true;
                l.Location = new Point(10, 8);
                modPanel.Controls.Add(l);
            }

            foreach (ParsedMod m in item.Mods)
            {
                ModRow r = new ModRow();
                r.Mod = m;
                r.Check = DarkCheck((m.TypeLabel.Length > 0 ? "[" + m.TypeLabel + "] " : "") + m.Line);
                r.Check.Location = new Point(8, y);
                r.Check.Width = 370;
                r.Check.AutoEllipsis = true;
                r.Min = DarkText();
                r.Min.Location = new Point(382, y);
                r.Min.Width = 54;
                r.Max = DarkText();
                r.Max.Location = new Point(440, y);
                r.Max.Width = 54;

                if (m.Match == null)
                {
                    r.Check.Enabled = false;
                    r.Check.ForeColor = DimColor;
                    r.Min.Visible = r.Max.Visible = false;
                }
                else
                {
                    ModFilter f = QueryBuilder.DefaultFilter(item, m, settings.MinPercent);
                    r.Check.Checked = f.Enabled;
                    if (m.OptionValue != int.MinValue || !m.HasValue) r.Min.Visible = r.Max.Visible = false;
                    if (f.HasMin) r.Min.Text = Fmt(f.Min);
                    if (f.HasMax) r.Max.Text = Fmt(f.Max);
                }
                ToolTip tt = new ToolTip();
                tt.SetToolTip(r.Check, m.Line + (m.Match == null ? "\n(거래소 스탯과 매칭 안 됨)" : "\n" + string.Join(", ", m.TradeIds)));

                modPanel.Controls.Add(r.Check);
                modPanel.Controls.Add(r.Min);
                modPanel.Controls.Add(r.Max);
                rows.Add(r);
                y += 26;
            }
            modPanel.ResumeLayout();
        }

        private static string Fmt(double v)
        {
            return v.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static bool TryNum(string s, out double v)
        {
            return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        // ---------------- 검색 쿼리 ----------------

        private Dictionary<string, object> BuildQuery()
        {
            QueryOptions o = new QueryOptions();
            int si = cboStatus.SelectedIndex < 0 ? 0 : cboStatus.SelectedIndex;
            o.Status = StatusOptions[si][0];
            foreach (ModRow r in rows)
            {
                ModFilter f = new ModFilter();
                f.Mod = r.Mod;
                f.Enabled = r.Check.Checked;
                f.HasMin = TryNum(r.Min.Text, out f.Min);
                f.HasMax = TryNum(r.Max.Text, out f.Max);
                o.Mods.Add(f);
            }
            o.UseIlvl = chkIlvl.Checked && TryNum(txtIlvl.Text, out o.Ilvl);
            o.UseGemLevel = chkGemLevel.Checked && TryNum(txtGemLevel.Text, out o.GemLevel);
            o.MatchCorrupted = chkCorrupted.Checked;
            return QueryBuilder.Build(item, settings.Server, o);
        }

        // ---------------- 검색 실행 ----------------

        private async void RunSearch()
        {
            if (item == null) return;
            string league = getLeague();
            if (string.IsNullOrEmpty(league))
            {
                lblStatus.Text = "리그를 불러오지 못했습니다. 트레이 아이콘 → 리그 선택을 확인하세요.";
                return;
            }
            int seq = ++searchSeq;
            Dictionary<string, object> query = BuildQuery();
            lastResult = null;
            fetchedCount = 0;
            lvResults.Items.Clear();
            lblSummary.Text = "";
            lblStatus.Text = "검색 중...";
            btnSearch.Enabled = false;
            btnMore.Enabled = false;
            try
            {
                SearchResult sr = await Task.Run(() => api.Search(league, query));
                if (seq != searchSeq) return;
                lastResult = sr;
                if (sr.Result.Count == 0)
                {
                    lblSummary.Text = "검색된 매물이 없습니다";
                    lblStatus.Text = "조건을 줄이거나 최솟값을 낮춰 보세요.";
                    return;
                }
                await FetchNext(seq);
            }
            catch (Exception ex)
            {
                if (seq == searchSeq) lblStatus.Text = ex.Message;
            }
            finally
            {
                if (seq == searchSeq) btnSearch.Enabled = true;
            }
        }

        private async void FetchMore()
        {
            int seq = searchSeq;
            btnMore.Enabled = false;
            try { await FetchNext(seq); }
            catch (Exception ex) { if (seq == searchSeq) lblStatus.Text = ex.Message; }
        }

        private async Task FetchNext(int seq)
        {
            SearchResult sr = lastResult;
            if (sr == null) return;
            int take = Math.Min(10, sr.Result.Count - fetchedCount);
            if (take <= 0) return;
            List<string> ids = sr.Result.GetRange(fetchedCount, take);
            lblStatus.Text = "매물 불러오는 중...";
            List<TradeListing> list = await Task.Run(() => api.Fetch(sr.Id, ids));
            if (seq != searchSeq) return;
            fetchedCount += take;
            foreach (TradeListing t in list)
            {
                ListViewItem li = new ListViewItem(Fmt(t.Amount) + " " + Currency.Label(t.Currency));
                li.SubItems.Add((t.Afk ? "[자리비움] " : "") + t.Character + (t.Account.Length > 0 ? " (" + t.Account + ")" : ""));
                li.SubItems.Add(Ago(t.Indexed));
                li.ForeColor = t.Afk ? DimColor : TextColor;
                lvResults.Items.Add(li);
            }
            UpdateSummary();
            btnMore.Enabled = fetchedCount < sr.Result.Count;
        }

        private void UpdateSummary()
        {
            if (lastResult == null) return;
            string first = lvResults.Items.Count > 0 ? lvResults.Items[0].Text : "-";
            lblSummary.Text = "최저 " + first + "   (총 " + lastResult.Total + "건)";
            lblStatus.Text = lvResults.Items.Count + "개 표시 · 가격 낮은 순";
        }

        private static string Ago(DateTime utc)
        {
            if (utc == DateTime.MinValue) return "";
            TimeSpan d = DateTime.UtcNow - utc;
            if (d.TotalMinutes < 1) return "방금";
            if (d.TotalHours < 1) return (int)d.TotalMinutes + "분 전";
            if (d.TotalDays < 1) return (int)d.TotalHours + "시간 전";
            return (int)d.TotalDays + "일 전";
        }

        private void BtnWeb_Click(object sender, EventArgs e)
        {
            string league = getLeague();
            if (string.IsNullOrEmpty(league) || item == null) return;
            string url;
            if (lastResult != null && !string.IsNullOrEmpty(lastResult.Id))
                url = api.WebUrl(league, lastResult.Id);
            else
                url = "https://" + api.Host + "/trade2/search/poe2/" + Uri.EscapeDataString(league)
                    + "?q=" + Uri.EscapeDataString(api.SerializeForUrl(BuildQuery()));
            try { Process.Start(url); }
            catch (Exception ex) { lblStatus.Text = "브라우저 열기 실패: " + ex.Message; }
        }
    }
}
