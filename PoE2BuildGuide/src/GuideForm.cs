using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PoE2BuildGuide
{
    // 빌드 가이드 창: 개요 / 스킬 젬 / 패시브·전직 / 장비·시세 / 운영 / 레벨링 + 검색
    internal class GuideForm : Form
    {
        private static readonly Color BgColor = Color.FromArgb(22, 22, 26);
        private static readonly Color PanelColor = Color.FromArgb(34, 34, 40);
        private static readonly Color TextColor = Color.FromArgb(222, 222, 222);
        private static readonly Color DimColor = Color.FromArgb(135, 135, 145);
        private static readonly Color AccentColor = Color.FromArgb(240, 200, 110);
        private static readonly Color HeadColor = Color.FromArgb(130, 180, 255);
        private static readonly Color HighlightColor = Color.FromArgb(120, 95, 20);

        private readonly Settings settings;
        private readonly TradeApi api;
        private readonly PriceService prices;
        private readonly Func<string> getLeague;
        private List<BuildGuide> builds = new List<BuildGuide>();
        private BuildGuide cur;

        private Label lblTitle, lblSub, lblSearch;
        private ComboBox cboBuild;
        private TextBox txtSearch;
        private Button btnClose, btnData, btnImport, btnSendGame;
        private bool updatingData;
        private ToolTip tips = new ToolTip();
        public Action<string> Notify;   // 트레이 알림 (App에서 연결)
        private FlowLayoutPanel tabBar;
        private Panel content;
        private readonly List<Button> tabButtons = new List<Button>();
        private readonly List<Control> pages = new List<Control>();
        private int curTab;

        private RichTextBox rtbOverview, rtbPassive, rtbRotation, rtbLeveling, rtbOptimize, rtbCampaign;
        // 액트 진행 (단계별)
        private CampaignGuide campaign;
        private ComboBox cboAct;
        private ListBox lstSteps;
        private Label lblProgress;
        private int viewStep = -1;   // 오른쪽에 보이는 단계
        private RichTextBox rtbEndgame;
        private DataGridView gridSkills, gridGear;
        private TreeCanvas treeCanvas;
        private Button btnTreeView, btnTreeList, btnTreeWeb, btnTreeLoad;
        private Label lblTreeInfo;
        private bool treeMode = true;
        private bool treeLoading;
        private Label lblTotal, lblRates, lblStatus;
        private Button btnPrice, btnCheckAll, btnCheckNone;
        private ContextMenuStrip gearMenu;
        private bool pricing;
        private Point dragStart;

        private static readonly string[] TabNames = { "개요", "스킬 젬", "패시브·전직", "장비·시세", "운영", "레벨링", "액트 진행", "엔드게임", "최적화" };

        public GuideForm(Settings s, TradeApi api, PriceService prices, Func<string> getLeague)
        {
            settings = s;
            this.api = api;
            this.prices = prices;
            this.getLeague = getLeague;
            BuildUi();
            StartCampaign();
            if (settings.ActOverlayOn) StartActOverlay();
        }


        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        // 테두리 없는 창 크기 조절
        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84;
            base.WndProc(ref m);
            if (m.Msg == WM_NCHITTEST && (int)m.Result == 1)
            {
                Point p = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, (short)(m.LParam.ToInt32() >> 16)));
                const int g = 7;
                bool l = p.X < g, r = p.X >= ClientSize.Width - g, t = p.Y < g, b = p.Y >= ClientSize.Height - g;
                if (t && l) m.Result = (IntPtr)13;
                else if (t && r) m.Result = (IntPtr)14;
                else if (b && l) m.Result = (IntPtr)16;
                else if (b && r) m.Result = (IntPtr)17;
                else if (l) m.Result = (IntPtr)10;
                else if (r) m.Result = (IntPtr)11;
                else if (t) m.Result = (IntPtr)12;
                else if (b) m.Result = (IntPtr)15;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Color.FromArgb(70, 70, 82)))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        // ---------------- UI 구성 ----------------

        private void BuildUi()
        {
            Text = "PoE2 빌드 가이드";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = BgColor;
            ForeColor = TextColor;
            Font = new Font("Malgun Gothic", 9.5f);
            Padding = new Padding(3);
            MinimumSize = new Size(560, 420);
            Size = new Size(820, 720);
            Opacity = settings.Opacity / 100.0;
            RestoreWindowBounds();

            // 머리: 제목 + 빌드 선택 + 검색 + 닫기
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 80;
            header.BackColor = PanelColor;
            header.MouseDown += Drag_MouseDown;
            header.MouseMove += Drag_MouseMove;

            lblTitle = new Label();
            lblTitle.AutoSize = false;
            lblTitle.Location = new Point(10, 4);
            lblTitle.Size = new Size(560, 28);
            lblTitle.Font = new Font(Font.FontFamily, 12f, FontStyle.Bold);
            lblTitle.ForeColor = AccentColor;
            lblTitle.MouseDown += Drag_MouseDown;
            lblTitle.MouseMove += Drag_MouseMove;

            lblSub = new Label();
            lblSub.AutoSize = false;
            lblSub.Location = new Point(10, 30);
            lblSub.Size = new Size(560, 21);
            lblSub.ForeColor = DimColor;
            lblSub.MouseDown += Drag_MouseDown;
            lblSub.MouseMove += Drag_MouseMove;

            cboBuild = new ComboBox();
            cboBuild.DropDownStyle = ComboBoxStyle.DropDownList;
            cboBuild.FlatStyle = FlatStyle.Flat;
            cboBuild.BackColor = BgColor;
            cboBuild.ForeColor = TextColor;
            cboBuild.Location = new Point(10, 53);
            cboBuild.Width = 300;
            cboBuild.Height = 22;
            cboBuild.SelectedIndexChanged += delegate
            {
                if (cboBuild.SelectedIndex >= 0 && cboBuild.SelectedIndex < builds.Count) ShowBuild(builds[cboBuild.SelectedIndex]);
            };

            lblSearch = new Label();
            lblSearch.Text = "조회";
            lblSearch.AutoSize = true;
            lblSearch.ForeColor = DimColor;
            lblSearch.Location = new Point(324, 56);

            txtSearch = new TextBox();
            txtSearch.BackColor = Color.FromArgb(44, 44, 52);
            txtSearch.ForeColor = TextColor;
            txtSearch.BorderStyle = BorderStyle.FixedSingle;
            txtSearch.Location = new Point(360, 53);
            txtSearch.Width = 200;
            txtSearch.TextChanged += delegate { ApplySearch(); };

            btnClose = FlatButton("✕");
            btnClose.Size = new Size(32, 28);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Location = new Point(header.Width - 36, 4);
            btnClose.Click += delegate { HideGuide(); };

            btnData = FlatButton("데이터 갱신");
            btnData.Size = new Size(96, 24);
            btnData.Location = new Point(header.Width - 104, 52);
            btnData.Click += delegate { UpdateData(true); };

            btnImport = FlatButton("PoB 가져오기");
            btnImport.Size = new Size(104, 24);
            btnImport.Location = new Point(header.Width - 212, 52);
            btnImport.Click += delegate { OpenImport(); };
            tips.SetToolTip(btnImport, "Path of Building 코드나 링크로 새 빌드 만들기");

            btnSendGame = FlatButton("게임에 보내기");
            btnSendGame.Size = new Size(104, 24);
            btnSendGame.Location = new Point(header.Width - 320, 52);
            btnSendGame.Click += delegate { SendToGame(); };
            tips.SetToolTip(btnSendGame, "이 빌드를 게임 안 빌드 플래너(.build 파일)로 내보내기\n게임: 패시브 트리(P) → 왼쪽 위 파란 빌드 플래너 아이콘");
            UpdateDataTip();

            header.Controls.AddRange(new Control[] { lblTitle, lblSub, cboBuild, lblSearch, txtSearch, btnClose, btnData, btnImport, btnSendGame });
            header.Resize += delegate
            {
                btnClose.Left = header.Width - 36;
                btnData.Left = header.Width - 104;
                btnImport.Left = header.Width - 212;
                btnSendGame.Left = header.Width - 320;
                lblTitle.Width = Math.Max(100, header.Width - 60);
                lblSub.Width = Math.Max(100, header.Width - 60);
            };

            // 탭 버튼 줄
            tabBar = new FlowLayoutPanel();
            tabBar.Dock = DockStyle.Top;
            tabBar.Height = 34;
            tabBar.BackColor = BgColor;
            tabBar.Padding = new Padding(6, 4, 0, 0);
            for (int i = 0; i < TabNames.Length; i++)
            {
                int idx = i;
                Button b = FlatButton(TabNames[i]);
                b.AutoSize = true;
                b.Height = 26;
                b.Margin = new Padding(0, 0, 4, 0);
                b.Click += delegate { SelectTab(idx); };
                tabButtons.Add(b);
                tabBar.Controls.Add(b);
            }

            content = new Panel();
            content.Dock = DockStyle.Fill;
            content.BackColor = BgColor;
            content.Padding = new Padding(6, 4, 6, 6);

            rtbOverview = MakeRich();
            gridSkills = MakeGrid();
            gridSkills.Columns.Add("set", "세트");
            gridSkills.Columns.Add("skill", "스킬");
            gridSkills.Columns.Add("lvl", "레벨");
            gridSkills.Columns.Add("sup", "보조 젬 (단계 · 필요 미가공 보조 젬 레벨)");
            gridSkills.Columns.Add("note", "메모");
            gridSkills.Columns[0].FillWeight = 10;
            gridSkills.Columns[1].FillWeight = 28;
            gridSkills.Columns[2].FillWeight = 26;
            gridSkills.Columns[3].FillWeight = 52;
            gridSkills.Columns[4].FillWeight = 38;
            rtbPassive = MakeRich();
            Control passivePage = BuildPassivePage();
            Control gearPage = BuildGearPage();
            rtbRotation = MakeRich();
            rtbLeveling = MakeRich();
            Control rotationPage = BuildEditPage(rtbRotation, false);
            Control levelingPage = BuildEditPage(rtbLeveling, true);
            rtbOptimize = MakeRich();
            Control campaignPage = BuildCampaignPage();
            rtbEndgame = MakeRich();

            pages.AddRange(new Control[] { rtbOverview, gridSkills, passivePage, gearPage, rotationPage, levelingPage, campaignPage, rtbEndgame, rtbOptimize });
            foreach (Control c in pages)
            {
                c.Dock = DockStyle.Fill;
                c.Visible = false;
                content.Controls.Add(c);
            }

            Controls.Add(content);
            Controls.Add(tabBar);
            Controls.Add(header);
            BuildBannerBar();
            Controls.Add(bannerBar); // 마지막에 넣어야 맨 위

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { HideGuide(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.F) { txtSearch.Focus(); txtSearch.SelectAll(); e.Handled = true; }
                else if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9) { SelectTab(e.KeyCode - Keys.D1); e.Handled = true; }
            };
            Deactivate += delegate { if (settings.HideOnFocusLoss && Visible) HideGuide(); };

            SelectTab(0);
        }

        // ---------------- [액트 진행] 탭: 막 선택 → 단계별로 순서대로 ----------------

        // ---------------- 맨 위 배너 (Banner.cs, 링크가드와 같은 ads.json) ----------------

        private FlowLayoutPanel bannerBar;
        private DateTime bannerLoaded = DateTime.MinValue;
        private bool bannerLoading;
        private const int BannerHeight = 64;

        private void BuildBannerBar()
        {
            bannerBar = new FlowLayoutPanel();
            bannerBar.Dock = DockStyle.Top;
            bannerBar.Height = BannerHeight + 6;
            bannerBar.BackColor = BgColor;
            bannerBar.Padding = new Padding(4, 3, 4, 3);
            bannerBar.WrapContents = false;
            bannerBar.Visible = false;
            bannerBar.MouseDown += Drag_MouseDown;
            bannerBar.MouseMove += Drag_MouseMove;
            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add("배너 새로고침", null, delegate { LoadBanners(true); });
            m.Items.Add("배너 숨기기 (settings.ini ShowBanner=true 로 다시 켜기)", null, delegate
            {
                settings.ShowBanner = false;
                settings.Save();
                bannerBar.Visible = false;
            });
            bannerBar.ContextMenuStrip = m;
            bannerBar.Resize += delegate { LayoutBanners(); };
            VisibleChanged += delegate { if (Visible) LoadBanners(false); };
            LoadBanners(false);
        }

        // 처음 열 때 + 1시간마다 (창을 열 때 확인)
        private async void LoadBanners(bool force)
        {
            if (bannerLoading || !settings.ShowBanner) return;
            if (!force && (DateTime.Now - bannerLoaded).TotalMinutes < 60) return;
            bannerLoading = true;
            try
            {
                List<BannerItem> items = await System.Threading.Tasks.Task.Run(() => Banners.Load(settings));
                bannerLoaded = DateTime.Now;
                ShowBanners(items);
            }
            catch { }
            finally { bannerLoading = false; }
        }

        private List<BannerItem> bannerItems = new List<BannerItem>();
        private string bannerLayoutKey = "";

        private void ShowBanners(List<BannerItem> items)
        {
            bannerItems = items ?? new List<BannerItem>();
            bannerLayoutKey = "";
            LayoutBanners();
        }

        private static double BannerAspect(BannerItem b)
        {
            if (b.Type == "image" && b.Image != null) return Math.Max(0.5, (double)b.Image.Width / Math.Max(1, b.Image.Height));
            return 300.0 / BannerHeight;
        }

        // 배너를 되풀이해 창 너비를 빈칸 없이 채움. 그림 비율은 그대로 두고 높이를 조금(48~84) 맞춤
        private void LayoutBanners()
        {
            if (bannerBar == null) return;
            List<BannerItem> items = bannerItems;
            const int gap = 6, adW = 34;
            int avail = bannerBar.ClientSize.Width - bannerBar.Padding.Horizontal - adW;
            if (items.Count == 0 || avail < 100)
            {
                if (items.Count == 0) { ClearBannerControls(); bannerBar.Visible = false; }
                return;
            }
            int bestN = items.Count; double bestH = 0, bestScore = double.MaxValue;
            for (int n = 1; n <= 12; n++)
            {
                double sum = 0;
                for (int i = 0; i < n; i++) sum += BannerAspect(items[i % items.Count]);
                double h = (avail - gap * (n - 1)) / sum;
                if (h < 40) break;
                if (h > 84 && n < 12) { if (bestH == 0) { bestN = n; bestH = h; } continue; }
                double score = Math.Abs(h - BannerHeight) + (n < items.Count ? 1000 : 0);
                if (score < bestScore) { bestScore = score; bestN = n; bestH = h; }
            }
            int hh = (int)Math.Max(40, Math.Min(84, Math.Round(bestH)));
            string key = bestN + "x" + hh + "x" + avail;
            if (key == bannerLayoutKey) return;
            bannerLayoutKey = key;

            bannerBar.SuspendLayout();
            ClearBannerControls();
            int[] widths = new int[bestN];
            int left = avail;
            for (int i = 0; i < bestN; i++) { widths[i] = (int)Math.Round(hh * BannerAspect(items[i % items.Count])); left -= widths[i]; }
            if (left > avail) left = avail;
            for (int i = 0; i < bestN; i++)
            {
                BannerItem b = items[i % items.Count];
                int w = widths[i];
                int space = bestN > 1 ? Math.Max(2, left / (bestN - 1) + (i < left % (bestN - 1) ? 1 : 0)) : 0; // 남는 폭은 칸 사이에 고르게
                Control c;
                if (b.Type == "image" && b.Image != null)
                {
                    PictureBox pb = new PictureBox();
                    pb.Size = new Size(w, hh);
                    pb.SizeMode = PictureBoxSizeMode.Zoom;
                    pb.Image = b.Image; // 같은 그림을 여러 칸이 함께 씀 (Dispose 하지 않음)
                    c = pb;
                }
                else
                {
                    Label l = new Label();
                    l.AutoSize = false;
                    l.Size = new Size(w, hh);
                    l.BackColor = PanelColor;
                    l.ForeColor = TextColor;
                    l.Padding = new Padding(8, 6, 8, 6);
                    l.Text = (b.Title.Length > 0 ? b.Title + "\n" : "") + b.Text;
                    c = l;
                }
                c.Margin = new Padding(0, 0, i == bestN - 1 ? 4 : space, 0);
                string link = b.Link;
                if (Banners.IsSafeLink(link))
                {
                    c.Cursor = Cursors.Hand;
                    c.Click += delegate { try { Process.Start(link); } catch { } };
                }
                tips.SetToolTip(c, "광고" + (b.Advertiser.Length > 0 ? " · " + b.Advertiser : "") + (link.Length > 0 ? "\n" + link : ""));
                c.ContextMenuStrip = bannerBar.ContextMenuStrip;
                bannerBar.Controls.Add(c);
            }
            Label ad = new Label();
            ad.AutoSize = true;
            ad.Text = "광고";
            ad.ForeColor = DimColor;
            ad.Margin = new Padding(0, 2, 0, 0);
            bannerBar.Controls.Add(ad);
            bannerBar.Height = hh + bannerBar.Padding.Vertical;
            bannerBar.ResumeLayout();
            bannerBar.Visible = settings.ShowBanner;
        }

        private void ClearBannerControls()
        {
            // 그림(Image)은 bannerItems가 갖고 있으므로 PictureBox만 정리
            foreach (Control c in bannerBar.Controls)
            {
                PictureBox pb = c as PictureBox;
                if (pb != null) pb.Image = null;
            }
            while (bannerBar.Controls.Count > 0) bannerBar.Controls[0].Dispose();
        }

        // ---------------- 게임 위 액트 오버레이 (ActOverlayForm + ZoneLog) ----------------

        private ActOverlayForm overlay;
        private Label lblLog;
        private int ovAct = -1, ovStep = -1;     // 오버레이에 보여 줄 단계
        private bool ovBacktrack;                // 지나온 단계를 다시 들른 경우
        private string ovZoneId = "", ovScene = "";
        private int ovZoneLevel;
        private bool ovUnknown;                  // 가이드에 없는 지역
        private string logStatus = "";

        public void StartActOverlay()
        {
            if (overlay != null) return;
            overlay = new ActOverlayForm(this, settings);
            overlay.Begin();
        }

        public bool ActOverlayOn { get { return settings.ActOverlayOn; } }

        public void ToggleActOverlay()
        {
            settings.ActOverlayOn = !settings.ActOverlayOn;
            settings.Save();
            StartActOverlay();
            if (settings.ActOverlayOn && overlay != null) overlay.Refresh2();
            UpdateOverlayButton();
        }

        public void UnlockActOverlay()
        {
            if (!settings.ActOverlayOn) { settings.ActOverlayOn = true; settings.Save(); UpdateOverlayButton(); }
            StartActOverlay();
            overlay.SetLocked(!overlay.Locked);
        }

        public void SetActOverlayOpacity(int percent)
        {
            settings.ActOverlayOpacity = percent;
            settings.Save();
            if (overlay != null) overlay.ApplyOpacity();
        }

        public void ChooseLogFile()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "게임 로그 선택 (카카오: KakaoClient.txt / 스팀·GGG: Client.txt)";
                d.Filter = "PoE2 로그|KakaoClient.txt;Client.txt|텍스트 파일|*.txt";
                string cur = ZoneLog.FindLog(settings.ActLogPath);
                if (!string.IsNullOrEmpty(cur)) d.InitialDirectory = System.IO.Path.GetDirectoryName(cur);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                settings.ActLogPath = d.FileName;
                settings.Save();
            }
            StartActOverlay();
            overlay.Log.Reset();
        }

        public bool IsForegroundGuide()
        {
            return IsHandleCreated && Native.GetForegroundWindow() == Handle;
        }

        private Button btnOverlayToggle;

        private void UpdateOverlayButton()
        {
            if (btnOverlayToggle == null) return;
            btnOverlayToggle.Text = settings.ActOverlayOn ? "게임 위 오버레이 끄기" : "게임 위 오버레이 켜기";
            btnOverlayToggle.BackColor = settings.ActOverlayOn ? Color.FromArgb(90, 70, 50) : Color.FromArgb(60, 90, 70);
        }

        // 로그 상태 표시 (오버레이 타이머에서 호출)
        public void SetLogStatus(string status, string zoneId, string scene)
        {
            if (lblLog == null) return;
            string t = "게임 로그: " + status;
            if (!string.IsNullOrEmpty(zoneId)) t += "  ·  지금 지역: " + (string.IsNullOrEmpty(scene) ? zoneId : scene + " (" + zoneId + ")");
            if (t != logStatus)
            {
                logStatus = t;
                lblLog.Text = t;
            }
        }

        private static bool StepMatches(CampaignStep s, string id)
        {
            foreach (string part in (s.Id ?? "").Split(','))
                if (string.Equals(part.Trim(), id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // 게임에서 지역을 옮겼을 때 (로그). 진행 중인 단계 근처에서 찾으면 거기까지 완료 처리
        public void ZoneEntered(string id, int level, string scene)
        {
            if (campaign == null || campaign.Acts.Count == 0) return;
            ovZoneId = id; ovZoneLevel = level; ovScene = scene ?? "";
            if (id.StartsWith("Hideout", StringComparison.OrdinalIgnoreCase)) return; // 은신처는 그대로

            int ai = Math.Max(0, Math.Min(settings.CampaignAct, campaign.Acts.Count - 1));
            CampaignAct act = campaign.Acts[ai];
            int cur = Math.Min(GetProgress(ai), act.Steps.Count);

            // 1) 지금 막에서 진행 위치부터 앞으로 8단계 안
            for (int i = cur; i < act.Steps.Count && i < cur + 8; i++)
                if (StepMatches(act.Steps[i], id)) { GoStep(ai, i, true); return; }
            // 2) 다음 막들에서 아직 안 한 단계
            for (int a = ai + 1; a < campaign.Acts.Count; a++)
            {
                CampaignAct x = campaign.Acts[a];
                for (int i = Math.Min(GetProgress(a), x.Steps.Count); i < x.Steps.Count; i++)
                    if (StepMatches(x.Steps[i], id)) { GoStep(a, i, true); return; }
            }
            // 3) 지금 막의 나머지(조금 멀리 앞)
            for (int i = cur + 8; i < act.Steps.Count; i++)
                if (StepMatches(act.Steps[i], id)) { GoStep(ai, i, true); return; }
            // 4) 지나온 단계 (진행은 그대로, 보기만)
            for (int i = Math.Min(cur, act.Steps.Count - 1); i >= 0; i--)
                if (StepMatches(act.Steps[i], id)) { GoStep(ai, i, false); return; }
            for (int a = 0; a < campaign.Acts.Count; a++)
                for (int i = 0; i < campaign.Acts[a].Steps.Count; i++)
                    if (StepMatches(campaign.Acts[a].Steps[i], id)) { GoStep(a, i, false); return; }
            // 5) 가이드에 없는 지역
            ovUnknown = true;
            if (overlay != null) overlay.Refresh2();
        }

        private void GoStep(int a, int i, bool advance)
        {
            ovUnknown = false;
            if (advance)
            {
                if (cboAct.SelectedIndex != a)
                {
                    settings.CampaignAct = a;
                    loadingActs = true;
                    cboAct.SelectedIndex = a;
                    loadingActs = false;
                }
                SetProgress(a, i);
                FillSteps();
            }
            ovAct = a;
            ovStep = i;
            ovBacktrack = !advance;
            if (overlay != null) overlay.Refresh2();
        }

        private static readonly Color OvText = Color.FromArgb(225, 225, 230), OvDim = Color.FromArgb(150, 150, 160),
            OvGold = Color.FromArgb(240, 200, 90), OvHint = Color.FromArgb(120, 210, 235), OvWarn = Color.FromArgb(255, 150, 110),
            OvHead = Color.FromArgb(160, 190, 255);

        // 오버레이에 그릴 줄들
        public List<OvLine> OverlayContent()
        {
            List<OvLine> l = new List<OvLine>();
            if (campaign == null || campaign.Acts.Count == 0)
            {
                l.Add(new OvLine("액트 진행 데이터가 없습니다 (guides\\campaign.txt)", OvDim, false));
                return l;
            }
            if (ovUnknown)
            {
                string name = ovScene.Length > 0 ? ovScene : ovZoneId;
                l.Add(new OvLine("지금 지역 (가이드에 없음)", OvDim, false) { Small = true });
                l.Add(new OvLine(name + (ovZoneLevel > 0 ? "  Lv" + ovZoneLevel : ""), OvGold, true));
                if (MiniMaps.Get(ovZoneId) != null) l.Add(new OvLine("", OvText, false) { MapId = ovZoneId });
                AutoZone z;
                if (campaign.AutoData != null && campaign.AutoData.Zones.TryGetValue(ovZoneId, out z) && z.Bosses.Count > 0)
                    l.Add(new OvLine("보스: " + string.Join(", ", z.Bosses.ToArray()), OvWarn, false));
                l.Add(new OvLine("", OvText, false));
                l.Add(new OvLine("마을·지도·은신처 같은 곳이거나 가이드에 아직 없는 지역입니다.", OvDim, false) { Small = true });
                return l;
            }
            int a = ovAct, i = ovStep;
            if (a < 0 || a >= campaign.Acts.Count)
            {
                a = Math.Max(0, Math.Min(settings.CampaignAct, campaign.Acts.Count - 1));
                i = GetProgress(a);
            }
            CampaignAct act = campaign.Acts[a];
            if (act.Steps.Count == 0) { l.Add(new OvLine(act.Name, OvDim, false)); return l; }
            if (i >= act.Steps.Count)
            {
                l.Add(new OvLine(act.Name + "  ·  완료", OvDim, false) { Small = true });
                if (a + 1 < campaign.Acts.Count) l.Add(new OvLine("다음 막 → " + campaign.Acts[a + 1].Name, OvHead, true));
                return l;
            }
            CampaignStep s = act.Steps[i];
            l.Add(new OvLine(act.Name + "  ·  " + (i + 1) + "/" + act.Steps.Count + (ovBacktrack ? "  ·  지나온 단계" : ""), OvDim, false) { Small = true });
            l.Add(new OvLine(s.Ko + (s.Level > 0 ? "  Lv" + s.Level : "") + (s.Waypoint ? "  ◆" : ""), OvGold, true));
            if (MiniMaps.Get(s.Id) != null) l.Add(new OvLine("", OvText, false) { MapId = s.Id });
            foreach (CampaignLine cl in s.Lines)
                if (cl.Kind == '?') l.Add(new OvLine("➜ " + cl.Text, OvHint, false));
            foreach (CampaignLine cl in s.Lines)
            {
                switch (cl.Kind)
                {
                    case '?': break;
                    case '*': l.Add(new OvLine("★ " + cl.Text, OvGold, false)); break;
                    case '+': l.Add(new OvLine("◇ " + cl.Text, OvDim, false)); break;
                    case '!': l.Add(new OvLine("! " + cl.Text, OvWarn, false)); break;
                    default: l.Add(new OvLine("• " + cl.Text, OvText, false)); break;
                }
            }
            foreach (string r in campaign.RewardsFor(s)) l.Add(new OvLine("★ " + r, OvGold, false) { Small = true });
            if (i + 1 < act.Steps.Count)
            {
                CampaignStep n = act.Steps[i + 1];
                l.Add(new OvLine("", OvText, false));
                l.Add(new OvLine("다음 → " + n.Ko + (n.Level > 0 ? "  Lv" + n.Level : ""), OvHead, false));
            }
            else if (a + 1 < campaign.Acts.Count)
            {
                l.Add(new OvLine("", OvText, false));
                l.Add(new OvLine("다음 막 → " + campaign.Acts[a + 1].Name, OvHead, false));
            }
            return l;
        }

        // ---------------- 게임 빌드 플래너로 보내기 ----------------

        private async void SendToGame()
        {
            if (cur == null) return;
            BuildGuide b = cur;
            btnSendGame.Enabled = false;
            string old = btnSendGame.Text;
            btnSendGame.Text = "보내는 중...";
            try
            {
                BuildExportResult r = await System.Threading.Tasks.Task.Run(() => BuildExport.Export(b));
                StringBuilder sb = new StringBuilder();
                sb.Append("게임 빌드 플래너에 저장했습니다.\n").Append(r.Path).Append("\n\n");
                sb.Append("패시브 ").Append(r.Passives).Append("개");
                if (r.WeaponSetPassives > 0) sb.Append(" (무기 세트 ").Append(r.WeaponSetPassives).Append("개 포함)");
                if (!string.IsNullOrEmpty(r.Ascendancy)) sb.Append(", 전직 ").Append(r.Ascendancy);
                sb.Append("\n스킬 ").Append(r.Skills).Append("개, 보조 젬 ").Append(r.Supports).Append("개, 장비 ").Append(r.Items).Append("칸\n");
                foreach (string n in r.Notes) sb.Append("\n• ").Append(n);
                if (r.Missing.Count > 0)
                {
                    sb.Append("\n\n게임 ID를 못 찾아 빠진 것:");
                    foreach (string m in r.Missing) sb.Append("\n  - ").Append(m);
                }
                sb.Append("\n\n게임에서: 패시브 트리(P) → 왼쪽 위 파란 빌드 플래너 아이콘 → \"").Append(b.Name).Append("\" 선택");
                MessageBox.Show(this, sb.ToString(), "게임에 보내기", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "게임에 보내기 실패: " + ex.Message, "게임에 보내기", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                btnSendGame.Text = old;
                btnSendGame.Enabled = true;
            }
        }

        // ---------------- 운영 / 레벨링 직접 편집 ----------------
        // [편집] → 글상자에서 고치고 [저장] → 지금 빌드의 json 파일(builds\*.json)에 저장

        private class EditPage
        {
            public bool Leveling;
            public RichTextBox View;
            public TextBox Editor;
            public Button BtnEdit, BtnSave, BtnCancel;
            public Label Info;
        }

        private readonly List<EditPage> editPages = new List<EditPage>();

        private Control BuildEditPage(RichTextBox view, bool leveling)
        {
            EditPage ep = new EditPage();
            ep.Leveling = leveling;
            ep.View = view;

            Panel page = new Panel();
            page.BackColor = BgColor;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 34;
            bar.BackColor = BgColor;
            bar.Padding = new Padding(0, 2, 0, 0);
            bar.WrapContents = false;

            ep.BtnEdit = FlatButton(leveling ? "레벨링 편집" : "운영 편집");
            ep.BtnSave = FlatButton("저장");
            ep.BtnCancel = FlatButton("취소");
            foreach (Button b in new[] { ep.BtnEdit, ep.BtnSave, ep.BtnCancel })
            {
                b.AutoSize = true;
                b.Height = 26;
                b.Margin = new Padding(0, 0, 6, 0);
            }
            ep.BtnSave.BackColor = Color.FromArgb(60, 100, 70);
            ep.BtnSave.Visible = ep.BtnCancel.Visible = false;
            tips.SetToolTip(ep.BtnEdit, "이 빌드의 " + (leveling ? "레벨링" : "운영") + " 내용을 직접 고쳐서 빌드 파일에 저장");

            ep.Info = new Label();
            ep.Info.AutoSize = true;
            ep.Info.ForeColor = DimColor;
            ep.Info.Margin = new Padding(6, 6, 0, 0);

            bar.Controls.AddRange(new Control[] { ep.BtnEdit, ep.BtnSave, ep.BtnCancel, ep.Info });

            ep.Editor = new TextBox();
            ep.Editor.Multiline = true;
            ep.Editor.AcceptsReturn = true;
            ep.Editor.AcceptsTab = false;
            ep.Editor.WordWrap = true;
            ep.Editor.ScrollBars = ScrollBars.Vertical;
            ep.Editor.BorderStyle = BorderStyle.FixedSingle;
            ep.Editor.BackColor = Color.FromArgb(30, 30, 36);
            ep.Editor.ForeColor = TextColor;
            ep.Editor.Font = Font;
            ep.Editor.Dock = DockStyle.Fill;
            ep.Editor.Visible = false;
            ep.Editor.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.S) { SaveEdit(ep); e.Handled = e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.A) { ep.Editor.SelectAll(); e.Handled = e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { CancelEdit(ep); e.Handled = e.SuppressKeyPress = true; }
            };

            view.Dock = DockStyle.Fill;
            page.Controls.Add(view);
            page.Controls.Add(ep.Editor);
            page.Controls.Add(bar);

            ep.BtnEdit.Click += delegate { StartEdit(ep); };
            ep.BtnSave.Click += delegate { SaveEdit(ep); };
            ep.BtnCancel.Click += delegate { CancelEdit(ep); };

            editPages.Add(ep);
            return page;
        }

        private bool IsEditing(EditPage ep) { return ep.Editor.Visible; }

        private void StartEdit(EditPage ep)
        {
            if (cur == null) return;
            ep.Editor.Text = EditText(ep.Leveling).Replace("\n", "\r\n");
            ep.Editor.Visible = true;
            ep.View.Visible = false;
            ep.BtnEdit.Visible = false;
            ep.BtnSave.Visible = ep.BtnCancel.Visible = true;
            ep.Info.Text = ep.Leveling
                ? "줄 하나 = 항목 하나 · 빈 줄 무시 · Ctrl+S 저장 · Esc 취소"
                : "# 사냥 / # 보스 아래에 줄 하나 = 한 단계 · 빈 줄 무시 · Ctrl+S 저장 · Esc 취소";
            Activate(); // 글을 입력할 수 있게 창 활성화
            ep.Editor.Focus();
            ep.Editor.SelectionStart = ep.Editor.TextLength;
            ep.Editor.SelectionLength = 0;
        }

        private void EndEdit(EditPage ep)
        {
            ep.Editor.Visible = false;
            ep.View.Visible = true;
            ep.BtnEdit.Visible = true;
            ep.BtnSave.Visible = ep.BtnCancel.Visible = false;
            ep.Info.Text = cur != null && !string.IsNullOrEmpty(cur.FileName) ? "저장 위치: builds\\" + System.IO.Path.GetFileName(cur.FileName) : "";
        }

        private void CancelEdit(EditPage ep)
        {
            if (!IsEditing(ep)) return;
            EndEdit(ep);
        }

        // 편집 글 만들기
        private string EditText(bool leveling)
        {
            StringBuilder sb = new StringBuilder();
            if (leveling)
            {
                foreach (string s in cur.Leveling) sb.Append(s).Append('\n');
                return sb.ToString();
            }
            sb.Append("# 사냥(클리어)\n");
            foreach (string s in cur.RotationClear) sb.Append(s).Append('\n');
            sb.Append("\n# 보스\n");
            foreach (string s in cur.RotationBoss) sb.Append(s).Append('\n');
            return sb.ToString();
        }

        private static List<string> CleanLine(List<string> list, string line)
        {
            string t = line.Trim();
            // 화면에 보이는 번호·기호를 그대로 붙여 넣어도 되게 앞의 "1." "•" "-" 제거
            t = Regex.Replace(t, @"^(\d+[.)]\s+|[•\-\*·]\s*)", "");
            if (t.Length > 0) list.Add(t);
            return list;
        }

        private void SaveEdit(EditPage ep)
        {
            if (!IsEditing(ep) || cur == null) return;
            string[] lines = ep.Editor.Text.Replace("\r\n", "\n").Split('\n');
            if (ep.Leveling)
            {
                List<string> lv = new List<string>();
                foreach (string l in lines) CleanLine(lv, l);
                cur.Leveling = lv;
            }
            else
            {
                List<string> clear = new List<string>(), boss = new List<string>();
                List<string> target = clear;
                foreach (string l in lines)
                {
                    string t = l.Trim();
                    if (t.StartsWith("#"))
                    {
                        target = t.IndexOf("보스") >= 0 || t.ToLowerInvariant().IndexOf("boss") >= 0 ? boss : clear;
                        continue;
                    }
                    CleanLine(target, t);
                }
                cur.RotationClear = clear;
                cur.RotationBoss = boss;
            }
            if (string.IsNullOrEmpty(cur.FileName))
            {
                MessageBox.Show(this, "이 빌드의 파일 위치를 몰라 저장하지 못했습니다.", "PoE2 빌드 가이드", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                PobImporter.SaveTo(cur, cur.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "저장 실패: " + ex.Message, "PoE2 빌드 가이드", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            EndEdit(ep);
            if (ep.Leveling) RenderLeveling(); else RenderRotation();
            ApplySearch();
            ep.Info.Text = "저장했습니다 → builds\\" + System.IO.Path.GetFileName(cur.FileName);
        }

        private Control BuildCampaignPage()
        {
            Panel page = new Panel();
            page.BackColor = BgColor;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 36;
            bar.BackColor = BgColor;
            bar.Padding = new Padding(0, 4, 0, 0);
            bar.WrapContents = false;

            cboAct = new ComboBox();
            cboAct.DropDownStyle = ComboBoxStyle.DropDownList;
            cboAct.FlatStyle = FlatStyle.Flat;
            cboAct.BackColor = PanelColor;
            cboAct.ForeColor = TextColor;
            cboAct.Width = 270;
            cboAct.Margin = new Padding(0, 1, 8, 0);
            cboAct.SelectedIndexChanged += delegate
            {
                if (loadingActs) return;
                settings.CampaignAct = cboAct.SelectedIndex;
                settings.Save();
                FillSteps();
            };
            bar.Controls.Add(cboAct);

            Button btnPrev = FlatButton("◀ 이전 단계");
            Button btnNext = FlatButton("완료, 다음 ▶");
            Button btnReset = FlatButton("이 막 처음부터");
            Button btnEdit = FlatButton("내용 편집");
            Button btnReload = FlatButton("다시 읽기");
            Button btnOverlay = FlatButton("게임 위 오버레이 켜기");
            btnOverlayToggle = btnOverlay;
            foreach (Button b in new[] { btnPrev, btnNext, btnReset, btnEdit, btnReload, btnOverlay })
            {
                b.AutoSize = true;
                b.Height = 26;
                b.Margin = new Padding(0, 0, 6, 0);
            }
            btnNext.BackColor = Color.FromArgb(70, 80, 110);
            tips.SetToolTip(btnNext, "지금 단계를 완료로 표시하고 다음 단계로 (막의 끝이면 다음 막으로)");
            tips.SetToolTip(btnPrev, "한 단계 되돌리기");
            tips.SetToolTip(btnEdit, "guides\\campaign.txt 를 메모장으로 열기 (저장 후 [다시 읽기])");
            btnPrev.Click += delegate { MoveProgress(-1); };
            btnNext.Click += delegate { MoveProgress(+1); };
            btnReset.Click += delegate { SetProgress(cboAct.SelectedIndex, 0); FillSteps(); };
            btnEdit.Click += delegate
            {
                try { System.Diagnostics.Process.Start("notepad.exe", "\"" + CampaignGuide.FilePath + "\""); } catch { }
            };
            btnReload.Click += delegate { LoadCampaign(); };
            tips.SetToolTip(btnOverlay, "게임 위에 작은 반투명 창으로 지금 지역의 할 일·보상·길찾기 힌트 표시\n게임 로그(KakaoClient.txt / Client.txt)로 지역을 옮기면 자동으로 다음 단계\n위치·크기 조정: 트레이 메뉴");
            btnOverlay.Click += delegate { ToggleActOverlay(); };
            UpdateOverlayButton();
            bar.Controls.Add(btnPrev);
            bar.Controls.Add(btnNext);
            bar.Controls.Add(btnReset);
            bar.Controls.Add(btnEdit);
            bar.Controls.Add(btnReload);
            bar.Controls.Add(btnOverlay);

            lblLog = new Label();
            lblLog.AutoSize = false;
            lblLog.Dock = DockStyle.Bottom;
            lblLog.Height = 20;
            lblLog.ForeColor = DimColor;
            lblLog.Text = "게임 로그: 오버레이를 켜면 지역 자동 인식";

            lblProgress = new Label();
            lblProgress.AutoSize = true;
            lblProgress.ForeColor = DimColor;
            lblProgress.Margin = new Padding(6, 6, 0, 0);
            bar.Controls.Add(lblProgress);

            // 왼쪽: 단계 목록 (✔ 완료 / ▶ 지금 / 남은 단계)
            lstSteps = new ListBox();
            lstSteps.Dock = DockStyle.Left;
            lstSteps.Width = 290;
            lstSteps.BorderStyle = BorderStyle.None;
            lstSteps.BackColor = PanelColor;
            lstSteps.ForeColor = TextColor;
            lstSteps.DrawMode = DrawMode.OwnerDrawFixed;
            lstSteps.ItemHeight = 24;
            lstSteps.IntegralHeight = false;
            lstSteps.DrawItem += DrawStepItem;
            lstSteps.SelectedIndexChanged += delegate
            {
                if (loadingActs || lstSteps.SelectedIndex < 0) return;
                viewStep = lstSteps.SelectedIndex;
                RenderCampaignStep();
            };
            lstSteps.DoubleClick += delegate
            {
                if (lstSteps.SelectedIndex < 0) return;
                SetProgress(cboAct.SelectedIndex, lstSteps.SelectedIndex);
                lstSteps.Invalidate();
                RenderCampaignStep();
            };
            tips.SetToolTip(lstSteps, "클릭 = 내용 보기, 더블클릭 = 여기를 지금 진행 단계로");

            Panel gap = new Panel();
            gap.Dock = DockStyle.Left;
            gap.Width = 10;
            gap.BackColor = BgColor;

            rtbCampaign = MakeRich();
            rtbCampaign.Dock = DockStyle.Fill;

            page.Controls.Add(rtbCampaign);
            page.Controls.Add(gap);
            page.Controls.Add(lstSteps);
            page.Controls.Add(lblLog);
            page.Controls.Add(bar);
            return page;
        }

        private bool loadingActs;

        private void LoadCampaign()
        {
            campaign = CampaignGuide.Load();
            loadingActs = true;
            cboAct.Items.Clear();
            foreach (CampaignAct a in campaign.Acts) cboAct.Items.Add(a.Name);
            int ai = Math.Max(0, Math.Min(settings.CampaignAct, cboAct.Items.Count - 1));
            if (cboAct.Items.Count > 0) cboAct.SelectedIndex = ai;
            loadingActs = false;
            FillSteps();
        }

        private void StartCampaign()
        {
            LoadCampaign();
        }

        private CampaignAct CurAct
        {
            get
            {
                int ai = cboAct.SelectedIndex;
                return campaign != null && ai >= 0 && ai < campaign.Acts.Count ? campaign.Acts[ai] : null;
            }
        }

        // 진행 상황: settings.CampaignProgress = "막번호:단계번호,..." (단계번호 = 지금 할 단계, 그 앞은 완료)
        private int GetProgress(int act)
        {
            foreach (string part in (settings.CampaignProgress ?? "").Split(','))
            {
                string[] kv = part.Split(':');
                int a, s;
                if (kv.Length == 2 && int.TryParse(kv[0], out a) && int.TryParse(kv[1], out s) && a == act) return s;
            }
            return 0;
        }

        private void SetProgress(int act, int step)
        {
            Dictionary<int, int> d = new Dictionary<int, int>();
            foreach (string part in (settings.CampaignProgress ?? "").Split(','))
            {
                string[] kv = part.Split(':');
                int a, s;
                if (kv.Length == 2 && int.TryParse(kv[0], out a) && int.TryParse(kv[1], out s)) d[a] = s;
            }
            d[act] = Math.Max(0, step);
            List<string> parts = new List<string>();
            foreach (KeyValuePair<int, int> kv in d) parts.Add(kv.Key + ":" + kv.Value);
            settings.CampaignProgress = string.Join(",", parts.ToArray());
            settings.Save();
            UpdateProgressLabel();
            CampaignAct pa = campaign != null && act >= 0 && act < campaign.Acts.Count ? campaign.Acts[act] : null;
            ovAct = act;
            ovStep = pa != null ? Math.Min(Math.Max(0, step), pa.Steps.Count) : step;
            ovBacktrack = false;
            ovUnknown = false;
            if (overlay != null) overlay.Refresh2();
        }

        private void FillSteps()
        {
            CampaignAct act = CurAct;
            loadingActs = true;
            lstSteps.Items.Clear();
            if (act != null)
                for (int i = 0; i < act.Steps.Count; i++) lstSteps.Items.Add(i);
            loadingActs = false;
            int cur = act != null ? Math.Min(GetProgress(cboAct.SelectedIndex), act.Steps.Count) : 0;
            viewStep = act != null && act.Steps.Count > 0 ? Math.Min(cur, act.Steps.Count - 1) : -1;
            if (viewStep >= 0)
            {
                loadingActs = true;
                lstSteps.SelectedIndex = viewStep;
                lstSteps.TopIndex = Math.Max(0, viewStep - 6); // 앞 단계도 몇 개 보이게
                loadingActs = false;
            }
            UpdateProgressLabel();
            RenderCampaignStep();
        }

        private void UpdateProgressLabel()
        {
            CampaignAct act = CurAct;
            if (act == null || lblProgress == null) return;
            int cur = Math.Min(GetProgress(cboAct.SelectedIndex), act.Steps.Count);
            lblProgress.Text = cur >= act.Steps.Count ? "이 막 완료 (" + act.Steps.Count + "단계)" : "진행 " + cur + " / " + act.Steps.Count + " 완료";
        }

        // 완료 → 다음 (막 끝이면 다음 막으로)
        private void MoveProgress(int delta)
        {
            CampaignAct act = CurAct;
            if (act == null) return;
            int ai = cboAct.SelectedIndex;
            int cur = Math.Min(GetProgress(ai), act.Steps.Count) + delta;
            if (cur < 0) cur = 0;
            if (cur >= act.Steps.Count)
            {
                SetProgress(ai, act.Steps.Count);
                if (delta > 0 && ai + 1 < campaign.Acts.Count)
                {
                    cboAct.SelectedIndex = ai + 1; // 다음 막으로 (FillSteps 호출됨)
                    return;
                }
                cur = act.Steps.Count;
            }
            SetProgress(ai, cur);
            viewStep = Math.Min(cur, act.Steps.Count - 1);
            loadingActs = true;
            lstSteps.SelectedIndex = viewStep;
            loadingActs = false;
            lstSteps.Invalidate();
            RenderCampaignStep();
        }

        private void DrawStepItem(object sender, DrawItemEventArgs e)
        {
            CampaignAct act = CurAct;
            if (e.Index < 0 || act == null || e.Index >= act.Steps.Count) return;
            CampaignStep s = act.Steps[e.Index];
            int cur = GetProgress(cboAct.SelectedIndex);
            bool done = e.Index < cur, now = e.Index == cur, sel = (e.State & DrawItemState.Selected) != 0;
            Color back = now ? Color.FromArgb(58, 66, 98) : sel ? Color.FromArgb(48, 48, 58) : PanelColor;
            using (SolidBrush b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.Bounds);
            bool hasReward = false;
            foreach (CampaignLine l in s.Lines) if (l.Kind == '*') { hasReward = true; break; }
            string mark = done ? "✔" : now ? "▶" : "  ";
            string text = mark + " " + (e.Index + 1) + ". " + s.Ko + (hasReward ? "  ★" : "");
            Color fore = done ? DimColor : now ? AccentColor : TextColor;
            TextRenderer.DrawText(e.Graphics, text, now ? new Font(Font, FontStyle.Bold) : Font,
                new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height), fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        private void RenderCampaignStep()
        {
            if (rtbCampaign == null || campaign == null) return;
            Writer w = new Writer(rtbCampaign, Font);
            if (campaign.Error != null) { w.Para(campaign.Error); }
            CampaignAct act = CurAct;
            if (act == null || act.Steps.Count == 0) { w.Dim("액트 진행 데이터가 없습니다."); w.End(); return; }
            int cur = Math.Min(GetProgress(cboAct.SelectedIndex), act.Steps.Count);
            int i = viewStep < 0 ? 0 : Math.Min(viewStep, act.Steps.Count - 1);
            CampaignStep s = act.Steps[i];

            w.Dim(act.Name + "  ·  단계 " + (i + 1) + " / " + act.Steps.Count + (i < cur ? "  ·  ✔ 완료함" : i == cur ? "  ·  ▶ 지금 진행할 단계" : ""));
            w.Head(s.Ko + (s.En.Length > 0 && s.En != s.Ko ? "  (" + s.En + ")" : ""));
            w.Dim("지역 레벨 " + s.Level + (s.Waypoint ? "  ·  웨이포인트 있음" : "  ·  웨이포인트 없음"));
            w.Line("", TextColor, BgColor, false);
            foreach (CampaignLine l in s.Lines)
            {
                switch (l.Kind)
                {
                    case '*': w.Line("  ★ " + l.Text, AccentColor, BgColor, true); break;
                    case '?': w.Line("  ➜ " + l.Text, Color.FromArgb(120, 210, 235), BgColor, false); break;
                    case '+': w.Line("  ◇ " + l.Text, DimColor, BgColor, false); break;
                    case '!': w.Line("  ! " + l.Text, Color.FromArgb(255, 150, 110), BgColor, false); break;
                    default: w.Line("  • " + l.Text, TextColor, BgColor, false); break;
                }
            }
            // 자동 데이터(PoB): 이 지역에서 받는 영구 보상 / 설명 없는 지역의 보스
            List<string> rewards = campaign.RewardsFor(s);
            if (s.Auto || rewards.Count > 0)
            {
                w.Line("", TextColor, BgColor, false);
                w.Dim("자동 데이터 (Path of Building" + (campaign.AutoData != null && campaign.AutoData.Date.Length > 0 ? " " + campaign.AutoData.Date : "") + ", [데이터 갱신]으로 최신화) 이 지역의 영구 보상:");
                foreach (string r in rewards) w.Line("    " + r, DimColor, BgColor, false);
                if (s.Auto) w.Line("  진행 설명이 아직 없는 지역입니다. guides\\campaign.txt 에 추가하면 여기에 나옵니다.", DimColor, BgColor, false);
            }
            if (i + 1 < act.Steps.Count)
            {
                CampaignStep n = act.Steps[i + 1];
                w.Line("", TextColor, BgColor, false);
                w.Line("다음 단계 → " + (i + 2) + ". " + n.Ko + "  (Lv " + n.Level + ")", HeadColor, BgColor, true);
            }
            else if (cboAct.SelectedIndex + 1 < campaign.Acts.Count)
            {
                w.Line("", TextColor, BgColor, false);
                w.Line("다음 막 → " + campaign.Acts[cboAct.SelectedIndex + 1].Name, HeadColor, BgColor, true);
            }
            w.Line("", TextColor, BgColor, false);
            w.Dim("[완료, 다음 ▶] = 이 단계를 끝냈을 때   ·   목록 더블클릭 = 그 단계부터 다시 진행   ·   ★ = 영구 보상");
            w.End();
        }

        // [패시브·전직] 탭: 위쪽 버튼줄 + 트리 그림 / 목록
        private Control BuildPassivePage()
        {
            Panel page = new Panel();
            page.BackColor = BgColor;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 36;
            bar.BackColor = BgColor;
            bar.Padding = new Padding(0, 4, 0, 0);
            bar.WrapContents = false;

            btnTreeView = FlatButton("트리 그림");
            btnTreeList = FlatButton("목록");
            btnTreeWeb = FlatButton("웹에서 트리 보기");
            btnTreeLoad = FlatButton("PoB 링크에서 트리 불러오기");
            foreach (Button b in new[] { btnTreeView, btnTreeList, btnTreeWeb, btnTreeLoad })
            {
                b.AutoSize = true;
                b.Height = 26;
                b.Margin = new Padding(0, 0, 6, 0);
                bar.Controls.Add(b);
            }
            btnTreeView.Click += delegate { SetTreeMode(true); };
            btnTreeList.Click += delegate { SetTreeMode(false); };
            btnTreeWeb.Click += delegate { OpenTreeWeb(); };
            btnTreeLoad.Click += delegate { LoadTreeFromLink(); };

            lblTreeInfo = new Label();
            lblTreeInfo.AutoSize = true;
            lblTreeInfo.ForeColor = DimColor;
            lblTreeInfo.Margin = new Padding(6, 6, 0, 0);
            bar.Controls.Add(lblTreeInfo);

            treeCanvas = new TreeCanvas();
            treeCanvas.Dock = DockStyle.Fill;
            treeCanvas.Font = Font;
            rtbPassive.Dock = DockStyle.Fill;

            page.Controls.Add(treeCanvas);
            page.Controls.Add(rtbPassive);
            page.Controls.Add(bar);
            return page;
        }

        private void SetTreeMode(bool tree)
        {
            treeMode = tree;
            treeCanvas.Visible = tree;
            rtbPassive.Visible = !tree;
            btnTreeView.BackColor = tree ? Color.FromArgb(70, 80, 110) : Color.FromArgb(46, 46, 54);
            btnTreeList.BackColor = !tree ? Color.FromArgb(70, 80, 110) : Color.FromArgb(46, 46, 54);
            if (tree) treeCanvas.Focus();
        }

        // 빌드에 있는 PoB 링크 (poe.ninja / pobb.in) 중 첫 번째
        private string FindPobLink()
        {
            if (cur == null) return null;
            List<string> urls = new List<string>();
            if (!string.IsNullOrEmpty(cur.Passives.TreeSource)) urls.Add(cur.Passives.TreeSource);
            foreach (LinkInfo l in cur.Passives.Links) urls.Add(l.Url);
            foreach (LinkInfo l in cur.Sources) urls.Add(l.Url);
            foreach (string u in urls)
            {
                if (string.IsNullOrEmpty(u)) continue;
                if (System.Text.RegularExpressions.Regex.IsMatch(u, @"poe2?\.ninja/.*pob/|pobb\.in/", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    return u.Trim();
            }
            return null;
        }

        private void OpenTreeWeb()
        {
            string link = FindPobLink();
            if (link == null) return;
            string url = link;
            int hash = url.IndexOf('#');
            if (hash >= 0) url = url.Substring(0, hash);
            if (url.IndexOf("ninja", StringComparison.OrdinalIgnoreCase) >= 0) url = url.Replace("/pob/raw/", "/pob/") + "#tree";
            OpenUrl(url);
        }

        // 트리 그림 갱신 (트리 데이터가 없으면 받아오므로 백그라운드)
        private async void UpdateTreeView()
        {
            if (cur == null) return;
            BuildGuide b = cur;
            string link = FindPobLink();
            btnTreeWeb.Enabled = link != null;
            tips.SetToolTip(btnTreeWeb, link != null ? "브라우저로 열기: " + link : "이 빌드에는 PoB 링크(poe.ninja / pobb.in)가 없습니다");
            btnTreeLoad.Visible = link != null;
            tips.SetToolTip(btnTreeLoad, link != null ? link + " 에서 찍은 노드를 받아 이 빌드에 저장" : "");
            if (b.Passives.Nodes.Count == 0)
            {
                lblTreeInfo.Text = "";
                treeCanvas.SetMessage("이 빌드에는 트리 정보가 없습니다.\n" +
                    (link != null ? "위 [PoB 링크에서 트리 불러오기]를 누르면 그림으로 볼 수 있어요." : "PoB 코드로 가져온 빌드에서 트리 그림을 볼 수 있어요."));
                btnTreeLoad.Text = "PoB 링크에서 트리 불러오기";
                SetTreeMode(false);
                return;
            }
            btnTreeLoad.Text = "트리 다시 불러오기";
            string ver = string.IsNullOrEmpty(b.Passives.TreeVersion) ? "0_5" : b.Passives.TreeVersion;
            treeCanvas.SetMessage("트리 그림 데이터 준비 중...");
            TreeGeo geo = await Task.Run(() => TreeGeo.Get(ver, null));
            if (cur != b) return;
            if (geo == null)
            {
                treeCanvas.SetMessage("트리 그림 데이터(" + ver + ")를 받지 못했습니다. 인터넷 연결 후 다시 열어 주세요.");
                return;
            }
            treeCanvas.SetTree(geo, b.Passives.Nodes, b.Passives.WeaponSet1, b.Passives.WeaponSet2, b.Passives.AscendClass, b.Passives.Jewels);
            lblTreeInfo.Text = "찍은 노드 " + b.Passives.Nodes.Count + "개" + (b.Passives.Jewels.Count > 0 ? " · 주얼 " + b.Passives.Jewels.Count + "개" : "") + " · 트리 " + ver.Replace('_', '.') + " · 더블클릭 = 맞춤";
            SetTreeMode(treeMode);
        }

        private async void LoadTreeFromLink()
        {
            if (cur == null || treeLoading) return;
            string link = FindPobLink();
            if (link == null) return;
            BuildGuide b = cur;
            treeLoading = true;
            btnTreeLoad.Enabled = false;
            try
            {
                await Task.Run(() => PobImporter.FillTreeFromLink(b, link, delegate(string s)
                {
                    BeginInvoke(new Action(delegate { lblTreeInfo.Text = s; }));
                }));
                PobImporter.SaveTo(b, b.FileName); // 다음에 켜도 남도록 빌드 파일에 저장
                treeMode = true;
                UpdateTreeView();
                if (Notify != null) Notify("트리를 불러와 빌드 파일에 저장했습니다.");
            }
            catch (Exception ex)
            {
                lblTreeInfo.Text = "트리 불러오기 실패: " + ex.Message;
            }
            finally
            {
                treeLoading = false;
                btnTreeLoad.Enabled = true;
            }
        }

        private Control BuildGearPage()
        {
            Panel page = new Panel();
            page.BackColor = BgColor;

            gridGear = MakeGrid();
            DataGridViewCheckBoxColumn chk = new DataGridViewCheckBoxColumn();
            chk.Name = "use";
            chk.HeaderText = "포함";
            chk.FillWeight = 8;
            gridGear.Columns.Add(chk);
            gridGear.Columns.Add("tier", "등급");
            gridGear.Columns.Add("slot", "부위");
            gridGear.Columns.Add("item", "아이템");
            gridGear.Columns.Add("note", "옵션 · 메모");
            gridGear.Columns.Add("min", "최저");
            gridGear.Columns.Add("typ", "시세");
            gridGear.Columns.Add("cnt", "매물");
            DataGridViewLinkColumn link = new DataGridViewLinkColumn();
            link.Name = "web";
            link.HeaderText = "";
            link.FillWeight = 9;
            gridGear.Columns.Add(link);
            link.LinkColor = HeadColor;
            link.ActiveLinkColor = AccentColor;
            link.VisitedLinkColor = HeadColor;
            gridGear.Columns["tier"].FillWeight = 9;
            gridGear.Columns["slot"].FillWeight = 17;
            gridGear.Columns["item"].FillWeight = 26;
            gridGear.Columns["note"].FillWeight = 46;
            gridGear.Columns["min"].FillWeight = 14;
            gridGear.Columns["typ"].FillWeight = 14;
            gridGear.Columns["cnt"].FillWeight = 8;
            foreach (string c in new[] { "min", "typ", "cnt" })
                gridGear.Columns[c].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            for (int i = 1; i < gridGear.Columns.Count; i++) gridGear.Columns[i].ReadOnly = true;
            gridGear.ReadOnly = false;
            gridGear.Dock = DockStyle.Fill;
            gridGear.CurrentCellDirtyStateChanged += delegate
            {
                if (gridGear.IsCurrentCellDirty) gridGear.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            gridGear.CellValueChanged += delegate(object sender, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 0) UpdateTotal();
            };
            gridGear.CellContentClick += GridGear_CellContentClick;
            gridGear.CellPainting += delegate(object sender, DataGridViewCellPaintingEventArgs e)
            {
                if (e.RowIndex < 0 || e.ColumnIndex != 0) return;
                GearEntry g = gridGear.Rows[e.RowIndex].Tag as GearEntry;
                if (g == null || g.IsUnique) return;
                e.PaintBackground(e.CellBounds, false);
                e.Handled = true;
            };
            gridGear.CellMouseDown += delegate(object sender, DataGridViewCellMouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
                    gridGear.CurrentCell = gridGear.Rows[e.RowIndex].Cells[Math.Max(1, e.ColumnIndex)];
            };

            gearMenu = new ContextMenuStrip();
            gearMenu.Items.Add("이 아이템 시세 다시 조회", null, delegate { RepriceCurrent(); });
            gearMenu.Items.Add("거래소에서 열기", null, delegate
            {
                if (gridGear.CurrentRow != null) OpenTrade(gridGear.CurrentRow.Tag as GearEntry);
            });
            gearMenu.Items.Add(new ToolStripSeparator());
            gearMenu.Items.Add("핵심 + 추천만 포함", null, delegate { CheckTiers(new[] { "핵심", "추천" }); });
            gearMenu.Items.Add("핵심 + 추천 + 후반 포함", null, delegate { CheckTiers(new[] { "핵심", "추천", "후반" }); });
            gearMenu.Items.Add("고유 아이템 전부 포함", null, delegate { CheckTiers(null); });
            gearMenu.Items.Add("전부 해제", null, delegate { CheckTiers(new string[0]); });
            gridGear.ContextMenuStrip = gearMenu;

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 84;
            bottom.BackColor = PanelColor;

            btnPrice = FlatButton("시세 조회");
            btnPrice.BackColor = Color.FromArgb(60, 90, 140);
            btnPrice.Location = new Point(10, 10);
            btnPrice.Size = new Size(100, 30);
            btnPrice.Click += delegate { RunPricing(false); };

            btnCheckAll = FlatButton("전체 체크");
            btnCheckAll.Location = new Point(116, 10);
            btnCheckAll.Size = new Size(80, 30);
            btnCheckAll.Click += delegate { CheckTiers(null); };

            btnCheckNone = FlatButton("전체 해제");
            btnCheckNone.Location = new Point(200, 10);
            btnCheckNone.Size = new Size(80, 30);
            btnCheckNone.Click += delegate { CheckTiers(new string[0]); };

            lblTotal = new Label();
            lblTotal.AutoSize = false;
            lblTotal.Location = new Point(292, 6);
            lblTotal.Size = new Size(470, 28);
            lblTotal.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold);
            lblTotal.ForeColor = AccentColor;
            lblTotal.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            lblRates = new Label();
            lblRates.AutoSize = false;
            lblRates.Location = new Point(292, 34);
            lblRates.Size = new Size(470, 22);
            lblRates.ForeColor = DimColor;
            lblRates.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            lblStatus = new Label();
            lblStatus.AutoSize = false;
            lblStatus.Location = new Point(10, 58);
            lblStatus.Size = new Size(750, 22);
            lblStatus.ForeColor = DimColor;
            lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            bottom.Controls.AddRange(new Control[] { btnPrice, btnCheckAll, btnCheckNone, lblTotal, lblRates, lblStatus });

            page.Controls.Add(gridGear);
            page.Controls.Add(bottom);
            return page;
        }

        private RichTextBox MakeRich()
        {
            RichTextBox r = new RichTextBox();
            r.ReadOnly = true;
            r.BorderStyle = BorderStyle.None;
            r.BackColor = BgColor;
            r.ForeColor = TextColor;
            r.DetectUrls = false; // 자동 링크는 어두운 파랑이라 안 보임 → 직접 색칠 + 클릭 처리
            r.WordWrap = true;
            r.ScrollBars = RichTextBoxScrollBars.Vertical;
            r.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                r.Cursor = UrlAt(r, e.Location) != null ? Cursors.Hand : Cursors.IBeam;
            };
            r.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                string url = UrlAt(r, e.Location);
                if (url != null) OpenUrl(url);
            };
            return r;
        }

        // 클릭한 줄이 URL 줄이면 그 주소
        private static string UrlAt(RichTextBox r, Point p)
        {
            try
            {
                int ci = r.GetCharIndexFromPosition(p);
                int line = r.GetLineFromCharIndex(ci);
                string[] lines = r.Lines;
                if (line < 0 || line >= lines.Length) return null;
                string t = lines[line].Trim();
                if (t.StartsWith("http://") || t.StartsWith("https://")) return t;
            }
            catch { }
            return null;
        }

        private DataGridView MakeGrid()
        {
            DataGridView g = new DataGridView();
            g.BackgroundColor = BgColor;
            g.BorderStyle = BorderStyle.None;
            g.GridColor = Color.FromArgb(55, 55, 64);
            g.EnableHeadersVisualStyles = false;
            g.RowHeadersVisible = false;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.ReadOnly = true;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = false;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.ColumnHeadersDefaultCellStyle.BackColor = PanelColor;
            g.ColumnHeadersDefaultCellStyle.ForeColor = DimColor;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = PanelColor;
            g.DefaultCellStyle.BackColor = BgColor;
            g.DefaultCellStyle.ForeColor = TextColor;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(48, 58, 78);
            g.DefaultCellStyle.SelectionForeColor = TextColor;
            g.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            g.DefaultCellStyle.Padding = new Padding(2, 1, 2, 1);
            g.RowTemplate.Height = 30;
            g.ColumnHeadersHeight = 28;
            g.ShowCellToolTips = true;
            return g;
        }

        private Button FlatButton(string text)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 82);
            b.BackColor = Color.FromArgb(46, 46, 54);
            b.ForeColor = TextColor;
            b.Cursor = Cursors.Hand;
            return b;
        }

        private void Drag_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) dragStart = Cursor.Position;
        }

        private void Drag_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Point now = Cursor.Position;
            Location = new Point(Location.X + now.X - dragStart.X, Location.Y + now.Y - dragStart.Y);
            dragStart = now;
        }

        private void SelectTab(int idx)
        {
            if (idx < 0 || idx >= pages.Count) return;
            curTab = idx;
            for (int i = 0; i < pages.Count; i++)
            {
                pages[i].Visible = i == idx;
                if (i == idx && pages[i] == gridSkills) FitSkillRows();
                tabButtons[i].BackColor = i == idx ? Color.FromArgb(70, 80, 110) : Color.FromArgb(46, 46, 54);
            }
            if (rtbCampaign != null && rtbCampaign.Parent == pages[idx]) RenderCampaignStep(); // 보이는 상태에서 다시 그려야 색이 유지됨
        }

        // ---------------- 창 표시/위치 ----------------

        private void RestoreWindowBounds()
        {
            string[] p = (settings.WindowBounds ?? "").Split(',');
            int x, y, w, h;
            if (p.Length == 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y)
                && int.TryParse(p[2], out w) && int.TryParse(p[3], out h))
            {
                Rectangle r = new Rectangle(x, y, Math.Max(w, 560), Math.Max(h, 420));
                foreach (Screen s in Screen.AllScreens)
                {
                    if (s.WorkingArea.IntersectsWith(r)) { Bounds = r; KeepOnScreen(); return; }
                }
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 20, wa.Top + 60);
            KeepOnScreen();
        }

        // 창이 화면 밖으로 나가 있으면 가장 가까운 모니터 안으로 끌어옴
        private void KeepOnScreen()
        {
            Rectangle wa = Screen.FromRectangle(Bounds).WorkingArea;
            int w = Math.Min(Width, wa.Width), h = Math.Min(Height, wa.Height);
            int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - w));
            int y = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - h));
            if (x != Left || y != Top || w != Width || h != Height) Bounds = new Rectangle(x, y, w, h);
        }

        public void ResetWindowPosition()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Bounds = new Rectangle(wa.Right - 990, wa.Top + 60, Math.Min(970, wa.Width), Math.Min(720, wa.Height - 80));
            KeepOnScreen();
            settings.WindowBounds = Left + "," + Top + "," + Width + "," + Height;
            settings.Save();
            ShowGuide();
        }

        public void ShowGuide()
        {
            Opacity = settings.Opacity / 100.0;
            KeepOnScreen();
            Show();
            TopMost = true;
            BringToFront();
        }

        public void HideGuide()
        {
            settings.WindowBounds = Left + "," + Top + "," + Width + "," + Height;
            settings.Save();
            Hide();
        }

        public void Toggle()
        {
            if (Visible) HideGuide();
            else ShowGuide();
        }

        // ---------------- 빌드 표시 ----------------

        // builds 폴더 다시 읽기. selectPath가 있으면 그 빌드를 선택, 없으면 지금 보던 빌드 유지
        public void ReloadBuilds(string selectPath)
        {
            if (selectPath == null && cur != null) selectPath = cur.FileName;
            List<string> errors = new List<string>();
            SetBuilds(BuildGuide.LoadAll(errors), errors, selectPath);
        }

        public void OpenImport()
        {
            if (!Visible) ShowGuide();
            using (ImportForm f = new ImportForm())
            {
                if (f.ShowDialog(this) == DialogResult.OK && f.SavedPath != null)
                {
                    ReloadBuilds(f.SavedPath);
                    if (Notify != null) Notify("새 빌드를 추가했습니다: " + System.IO.Path.GetFileName(f.SavedPath));
                }
            }
        }

        public void SetBuilds(List<BuildGuide> list, List<string> errors)
        {
            SetBuilds(list, errors, null);
        }

        public void SetBuilds(List<BuildGuide> list, List<string> errors, string selectPath)
        {
            builds = list;
            cboBuild.Items.Clear();
            foreach (BuildGuide b in builds) cboBuild.Items.Add(b.Title);
            int sel = 0;
            for (int i = 0; i < builds.Count; i++)
                if (selectPath != null && string.Equals(builds[i].FileName, selectPath, StringComparison.OrdinalIgnoreCase)) sel = i;
            if (builds.Count > 0) cboBuild.SelectedIndex = sel;
            else
            {
                lblTitle.Text = "빌드 파일이 없습니다";
                lblSub.Text = "builds 폴더에 *.json 파일을 넣으세요";
            }
            if (errors.Count > 0)
                MessageBox.Show("읽지 못한 빌드 파일:\n" + string.Join("\n", errors.ToArray()), "PoE2 빌드 가이드");
        }

        private void ShowBuild(BuildGuide b)
        {
            cur = b;
            lblTitle.Text = b.Name + (b.NameEn != null ? "  ·  " + b.NameEn : "");
            lblSub.Text = b.ClassName + "   |   " + b.Version + "   |   " + (b.Updated ?? "");
            RenderAll();
            FillSkills();
            FillGear();
            treeMode = cur.Passives.Nodes.Count > 0;
            UpdateTreeView();
            ApplySearch();
        }

        private void RenderAll()
        {
            foreach (EditPage ep in editPages) EndEdit(ep); // 빌드가 바뀌면 편집 취소
            RenderOverview();
            RenderPassive();
            RenderRotation();
            RenderLeveling();
            RenderOptimize();
            RenderEndgame();
        }

        // RichTextBox에 서식 있는 글 쓰기
        private class Writer
        {
            private readonly RichTextBox box;
            private readonly Font regular, bold, head;

            public Writer(RichTextBox box, Font baseFont)
            {
                this.box = box;
                regular = baseFont;
                bold = new Font(baseFont, FontStyle.Bold);
                head = new Font(baseFont.FontFamily, baseFont.Size + 2f, FontStyle.Bold);
                box.Clear();
            }

            private void Put(string text, Font f, Color c)
            {
                box.SelectionStart = box.TextLength;
                box.SelectionLength = 0;
                box.SelectionFont = f;
                box.SelectionColor = c;
                box.SelectionBackColor = BgColor;
                box.AppendText(text);
            }

            public void Head(string t)
            {
                if (box.TextLength > 0) Put("\n", regular, TextColor);
                Put(t + "\n", head, HeadColor);
            }

            public void Para(string t) { Put(t + "\n", regular, TextColor); }
            public void Dim(string t) { Put(t + "\n", regular, DimColor); }

            public void Bullet(string t) { Put("  •  " + t + "\n", regular, TextColor); }

            public void Numbered(int n, string t) { Put("  " + n + ".  " + t + "\n", regular, TextColor); }

            public void KeyLine(string key, string value, Color keyColor)
            {
                Put("  " + key, bold, keyColor);
                if (!string.IsNullOrEmpty(value)) Put("  —  " + value, regular, TextColor);
                Put("\n", regular, TextColor);
            }

            public void Url(string url) { Put("  " + url + "\n", regular, HeadColor); }

            public void Link(string title, string url)
            {
                Put("  " + title + "\n", regular, TextColor);
                Put("    " + url + "\n", regular, HeadColor);
            }

            // 배경색을 넣어 쓰기 (액트 진행의 현재 지역 강조용)
            public void Line(string text, Color c, Color back, bool isBold)
            {
                box.SelectionStart = box.TextLength;
                box.SelectionLength = 0;
                box.SelectionFont = isBold ? bold : regular;
                box.SelectionColor = c;
                box.SelectionBackColor = back;
                box.AppendText(text + "\n");
            }

            public void HeadLine(string text, Color c, Color back)
            {
                box.SelectionStart = box.TextLength;
                box.SelectionLength = 0;
                box.SelectionFont = head;
                box.SelectionColor = c;
                box.SelectionBackColor = back;
                box.AppendText(text + "\n");
            }

            public int Length { get { return box.TextLength; } }

            public void End()
            {
                box.SelectionStart = 0;
                box.SelectionLength = 0;
                box.ScrollToCaret();
            }
        }

        private void RenderOverview()
        {
            Writer w = new Writer(rtbOverview, Font);
            if (cur == null) return;
            w.Head("요약");
            w.Para(cur.Summary ?? "");
            if (cur.Mechanics.Count > 0)
            {
                w.Head("핵심 메커니즘");
                foreach (string s in cur.Mechanics) w.Bullet(s);
            }
            if (cur.Pros.Count > 0)
            {
                w.Head("장점");
                foreach (string s in cur.Pros) w.Bullet(s);
            }
            if (cur.Cons.Count > 0)
            {
                w.Head("단점");
                foreach (string s in cur.Cons) w.Bullet(s);
            }
            if (cur.Notes.Count > 0)
            {
                w.Head("메모");
                foreach (string s in cur.Notes) w.Para("  " + s);
            }
            if (cur.Sources.Count > 0)
            {
                w.Head("출처 (클릭하면 브라우저로 열림)");
                foreach (LinkInfo l in cur.Sources) w.Link(l.Title, l.Url);
            }
            w.Head("게임 데이터");
            w.Dim("  한글 이름·스탯 데이터 기준일: " + DataUpdater.CurrentDate + "  (오른쪽 위 [데이터 갱신] 버튼으로 새 버전 확인)");
            w.Head("단축키");
            w.Dim("  Alt+" + settings.Hotkey + " 창 열기/닫기 · Esc 닫기 · Ctrl+F 조회 · Ctrl+1~7 탭 이동 · 장비 표 우클릭 메뉴");
            w.End();
        }

        // 예전 json의 영문 노드 이름도 한글로 (한글 이름이 있는 노드만)
        private string PassiveName(string name)
        {
            if (string.IsNullOrEmpty(name) || TreeKo.HasHangul(name)) return name ?? "";
            string ko = TreeKo.NameFromEnglish(name, cur != null ? cur.Passives.TreeVersion : null);
            return TreeKo.Label(ko, name);
        }

        private void RenderPassive()
        {
            Writer w = new Writer(rtbPassive, Font);
            if (cur == null) return;
            if (cur.Ascendancy.Count > 0)
            {
                w.Head("전직(어센던시) 찍는 순서");
                foreach (AscNode a in cur.Ascendancy)
                {
                    string v = TreeKo.EffectText(a.Effect);
                    if (!string.IsNullOrEmpty(a.Note)) v = v.Length > 0 ? v + "  (" + a.Note + ")" : a.Note;
                    w.KeyLine(a.Order + ". " + PassiveName(a.Name), v, AccentColor);
                }
            }
            PassiveInfo p = cur.Passives;
            w.Head("패시브 포인트");
            w.Para("  " + (p.Points ?? "-"));
            if (p.Keys.Count > 0)
            {
                w.Head("주요 키스톤 · 노드");
                foreach (PassiveKey k in p.Keys)
                    w.KeyLine("[" + (k.Type ?? "") + "] " + PassiveName(k.Name), TreeKo.EffectText(k.Note), AccentColor);
            }
            if (p.Jewels.Count > 0)
            {
                w.Head("트리에 꽂은 주얼 (트리 그림의 번호)");
                foreach (SocketJewel j in p.Jewels)
                    w.KeyLine(j.Index + ". " + j.Name + " [" + j.Rarity + "]", string.Join(" / ", j.Mods.ToArray()), AccentColor);
            }
            if (p.Notes.Count > 0)
            {
                w.Head("메모");
                foreach (string s in p.Notes) w.Bullet(s);
            }
            if (p.Links.Count > 0)
            {
                w.Head("트리 전체 보기 (PoB / 플래너)");
                foreach (LinkInfo l in p.Links) w.Link(l.Title, l.Url);
            }
            w.End();
        }

        private void RenderRotation()
        {
            Writer w = new Writer(rtbRotation, Font);
            if (cur == null) return;
            if (cur.RotationClear.Count == 0 && cur.RotationBoss.Count == 0)
            {
                w.Head("운영");
                w.Dim("  이 빌드에는 운영법이 없습니다 (PoB 코드에는 들어 있지 않음).");
                w.Dim("  위의 [운영 편집]을 눌러 직접 적고 [저장]하면 이 빌드 파일에 저장됩니다.");
                w.End();
                return;
            }
            w.Head("사냥(클리어)");
            int n = 1;
            foreach (string s in cur.RotationClear) w.Numbered(n++, s);
            w.Head("보스");
            n = 1;
            foreach (string s in cur.RotationBoss) w.Numbered(n++, s);
            w.End();
        }

        private void RenderLeveling()
        {
            Writer w = new Writer(rtbLeveling, Font);
            if (cur == null) return;
            w.Head("레벨링 / 캠페인");
            if (cur.Leveling.Count == 0)
            {
                w.Dim("  이 빌드에는 레벨링 내용이 없습니다 (PoB 코드에는 들어 있지 않음).");
                w.Dim("  위의 [레벨링 편집]을 눌러 직접 적고 [저장]하면 이 빌드 파일에 저장됩니다.");
            }
            foreach (string s in cur.Leveling) w.Bullet(s);
            w.End();
        }

        // [최적화] 탭: guides\nvidia-optimization.txt (빌드와 상관없는 공용 내용, 메모장으로 수정 가능)
        public static string OptimizeFile
        {
            get { return System.IO.Path.Combine(System.IO.Path.Combine(Settings.BaseDir, "guides"), "nvidia-optimization.txt"); }
        }

        private void RenderOptimize()
        {
            RenderTextGuide(rtbOptimize, OptimizeFile, "최적화 가이드 파일이 없습니다");
        }

        private static string EndgameFile
        {
            get { return System.IO.Path.Combine(System.IO.Path.Combine(Settings.BaseDir, "guides"), "endgame.txt"); }
        }

        private void RenderEndgame()
        {
            RenderTextGuide(rtbEndgame, EndgameFile, "엔드게임 요약 파일이 없습니다");
        }

        // guides 폴더의 글 파일 표시: # 제목 / - 항목 / > 회색 / http 줄 = 링크 / ; 무시
        private void RenderTextGuide(RichTextBox box, string file, string missing)
        {
            Writer w = new Writer(box, Font);
            string[] lines;
            try { lines = System.IO.File.ReadAllLines(file, System.Text.Encoding.UTF8); }
            catch
            {
                w.Head(missing);
                w.Dim("  " + file);
                w.End();
                return;
            }
            foreach (string raw in lines)
            {
                string l = raw.TrimEnd();
                if (l.StartsWith(";")) continue;
                if (l.Trim().Length == 0) continue;
                if (l.StartsWith("# ")) w.Head(l.Substring(2).Trim());
                else if (l.StartsWith("- ")) w.Bullet(l.Substring(2).Trim());
                else if (l.StartsWith("> ")) w.Dim("  " + l.Substring(2).Trim());
                else if (l.StartsWith("http://") || l.StartsWith("https://")) w.Url(l.Trim());
                else w.Para("  " + l.Trim());
            }
            w.End();
        }

        private static readonly Color LevelUpColor = Color.FromArgb(150, 220, 150);

        // 스킬 레벨 칸: "최소 Lv5 ▲ 20까지" / "Lv1 고정"
        private static string SkillLevelText(SkillSetup s, out string tip, out Color color)
        {
            GemInfo g = GemData.Get(s.Skill);
            color = TextColor;
            tip = "";
            string mode = s.LevelMode ?? "";
            if (mode == "고정")
            {
                int lv = s.Level > 0 ? s.Level : (g != null ? Math.Max(1, g.Tier) : 1);
                color = AccentColor;
                tip = "레벨을 올리지 말고 Lv" + lv + "로 유지 (캐릭터 Lv" + GemData.CharLevelFor(lv) + "부터 사용)";
                return "Lv" + lv + " 고정";
            }
            if (g == null || g.Support) return mode == "최대" ? "▲ 최대까지" : "-";
            int min = Math.Max(1, g.Tier);
            string t = "최소 Lv" + min;
            tip = "젬 레벨 " + min + "부터 사용 (캐릭터 Lv" + GemData.CharLevelFor(min) + ")";
            if (mode == "최대")
            {
                color = LevelUpColor;
                t += " ▲레벨업(" + g.MaxLevel + ")";
                tip += "\n최대 Lv" + g.MaxLevel + "까지 레벨업 (캐릭터 Lv" + GemData.CharLevelFor(g.MaxLevel) + " 필요)";
            }
            return t;
        }

        // 보조 젬 한 줄: "원소 병기 II · 미가공 Lv2" / 단계 미지정이면 "격노 · I(1) II(4) III(5) 중 선택"
        private static string SupportText(string name, out string en)
        {
            en = name;
            GemInfo g = GemData.Get(name);
            if (g != null && g.Support)
            {
                if (g.Tier <= 0) return Names.Ko(name) + " · 특수(드랍 전용)";
                string ko = Names.Ko(name);
                string roman = GemData.Roman(name);
                if (roman.Length > 0 && !ko.EndsWith(roman)) ko += " " + roman;
                return ko + " · 미가공 Lv" + g.Tier;
            }
            List<GemInfo> tiers = GemData.Tiers(name);
            if (tiers.Count > 0)
            {
                List<string> p = new List<string>();
                foreach (GemInfo t in tiers) p.Add(GemData.Roman(t.Name) + "(" + t.Tier + ")");
                en = name + " (" + string.Join(", ", p.ToArray()) + ")";
                return Names.Ko(name) + " · " + string.Join(" ", p.ToArray()) + " 중 선택";
            }
            return Names.Ko(name);
        }

        private void FillSkills()
        {
            gridSkills.Rows.Clear();
            if (cur == null) return;
            foreach (SkillSetup s in cur.Skills)
            {
                List<string> sup = new List<string>();
                List<string> supEn = new List<string>();
                foreach (string x in s.Supports)
                {
                    string en;
                    sup.Add(SupportText(x, out en));
                    supEn.Add(en);
                }
                string tip;
                Color lvColor;
                string lvl = SkillLevelText(s, out tip, out lvColor);
                int i = gridSkills.Rows.Add(s.Set ?? "", Names.Both(s.Skill), lvl, string.Join("\n", sup.ToArray()), s.Note ?? "");
                DataGridViewRow row = gridSkills.Rows[i];
                row.Cells["sup"].ToolTipText = string.Join("\n", supEn.ToArray()) + "\n괄호 숫자 = 그 단계를 만드는 데 필요한 미가공 보조 젬 레벨";
                row.Cells["skill"].Style.ForeColor = AccentColor;
                row.Cells["lvl"].Style.ForeColor = lvColor;
                row.Cells["lvl"].ToolTipText = tip;
            }
            FitSkillRows();
        }

        // 여러 줄 보조 젬이 다 보이도록 행 높이 맞춤 (자동 크기 + 보조 젬 줄 수 기준 최소 높이)
        private void FitSkillRows()
        {
            gridSkills.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCells);
            int lineH = gridSkills.DefaultCellStyle.Font != null ? gridSkills.DefaultCellStyle.Font.Height : Font.Height;
            foreach (DataGridViewRow row in gridSkills.Rows)
            {
                string sup = Convert.ToString(row.Cells["sup"].Value);
                int lines = sup.Length == 0 ? 1 : sup.Split('\n').Length;
                int need = lines * (lineH + 5) + 12;
                if (row.Height < need) row.Height = need;
            }
        }

        private static Color TierColor(string tier)
        {
            switch (tier)
            {
                case "핵심": return Color.FromArgb(240, 200, 110);
                case "추천": return Color.FromArgb(150, 220, 150);
                case "후반": return Color.FromArgb(130, 180, 255);
                case "사치": return Color.FromArgb(200, 150, 255);
                case "레어": return Color.FromArgb(255, 255, 140);
                case "장착": return Color.FromArgb(150, 220, 150);
                case "마법": return Color.FromArgb(136, 136, 255);
                default: return DimColor;
            }
        }

        private void FillGear()
        {
            gridGear.Rows.Clear();
            if (cur == null) return;
            foreach (GearEntry g in cur.Gear)
            {
                bool use = false; // 처음에는 전부 미체크
                string item = g.IsUnique ? Names.Both(g.Unique) : "레어";
                string note = g.Stats ?? "";
                if (!string.IsNullOrEmpty(g.Note)) note = note.Length > 0 ? note + "\n" + g.Note : g.Note;
                int i = gridGear.Rows.Add(use, g.Tier ?? "", g.Slot ?? "", item, note, "", "", "", g.IsUnique ? "거래소" : "");
                DataGridViewRow row = gridGear.Rows[i];
                row.Tag = g;
                row.Cells["tier"].Style.ForeColor = TierColor(g.Tier);
                row.Cells["item"].Style.ForeColor = g.IsUnique ? Color.FromArgb(220, 150, 80) : TierColor("레어");
                if (!g.IsUnique)
                {
                    row.Cells[0].Value = false; // 레어는 체크 칸을 그리지 않음(CellPainting)
                    row.Cells[0].ReadOnly = true;
                    row.Cells["min"].Value = "-";
                    row.Cells["typ"].Value = "-";
                }
                ShowPrice(row);
            }
            UpdateTotal();
        }

        private void CheckTiers(string[] tiers)
        {
            foreach (DataGridViewRow row in gridGear.Rows)
            {
                GearEntry g = row.Tag as GearEntry;
                if (g == null || !g.IsUnique) continue;
                bool on = tiers == null || Array.IndexOf(tiers, g.Tier) >= 0;
                row.Cells[0].Value = on;
            }
            UpdateTotal();
        }

        // ---------------- 게임 데이터 갱신 ----------------

        private void UpdateDataTip()
        {
            tips.SetToolTip(btnData, "게임 데이터(한글 이름·스탯) 새 버전 확인\n현재 기준일: " + DataUpdater.CurrentDate);
        }

        // 버튼/트레이 메뉴로 누를 때만 실행. manual=true면 결과를 항상 알려줌
        public async void UpdateData(bool manual)
        {
            if (updatingData) return;
            updatingData = true;
            btnData.Enabled = false;
            btnData.Text = "확인 중...";
            try
            {
                DataUpdateResult r = await Task.Run(() => DataUpdater.CheckAndUpdate(manual, delegate(string s)
                {
                    BeginInvoke(new Action(delegate { btnData.Text = s.Contains("받는") ? "받는 중..." : "확인 중..."; }));
                }));
                if (r.Updated)
                {
                    if (cur != null) ShowBuild(cur); // 새 데이터로 한글 이름 다시 표시
                    LoadCampaign();                   // 캠페인 지역·레벨·보상 자동 데이터 반영
                    string what = "게임 데이터";
                    if (r.CampaignUpdated) what += " + 캠페인 지역 데이터";
                    if (Notify != null) Notify(what + "를 새 버전" + (r.Date.Length > 0 ? "(" + r.Date + ")" : "") + "으로 업데이트했습니다." + (r.Error != null ? " (일부 실패: " + r.Error + ")" : ""));
                }
                else if (manual)
                {
                    string msg = r.Error != null ? "데이터 확인 실패: " + r.Error : "이미 최신 데이터입니다 (기준일 " + DataUpdater.CurrentDate + ")";
                    if (Notify != null) Notify(msg);
                    else MessageBox.Show(msg, "PoE2 빌드 가이드");
                }
            }
            catch (Exception ex)
            {
                if (manual && Notify != null) Notify("데이터 확인 실패: " + ex.Message);
            }
            finally
            {
                updatingData = false;
                btnData.Enabled = true;
                btnData.Text = "데이터 갱신";
                UpdateDataTip();
            }
        }

        // ---------------- 시세 ----------------

        private void ShowPrice(DataGridViewRow row)
        {
            GearEntry g = row.Tag as GearEntry;
            if (g == null || !g.IsUnique) return;
            PriceResult r = prices.Cached(g.Unique);
            if (r == null)
            {
                row.Cells["min"].Value = "";
                row.Cells["typ"].Value = "";
                row.Cells["cnt"].Value = "";
                return;
            }
            if (r.Ok)
            {
                row.Cells["min"].Value = r.Min.ToString();
                row.Cells["typ"].Value = r.Typical.ToString();
                row.Cells["cnt"].Value = r.Total.ToString();
                List<string> list = new List<string>();
                foreach (Price p in r.Cheapest) list.Add(p.ToString());
                string tip = "싼 매물 " + r.Cheapest.Count + "개 (가격순):\n" + string.Join(", ", list.ToArray())
                    + "\n시세 = 싼 매물 " + Math.Min(5, r.Cheapest.Count) + "개 중 가운데"
                    + "\n조회: " + r.At.ToString("HH:mm");
                row.Cells["min"].ToolTipText = tip;
                row.Cells["typ"].ToolTipText = tip;
                row.Cells["typ"].Style.ForeColor = AccentColor;
            }
            else
            {
                row.Cells["min"].Value = "";
                bool noListing = r.Error == "매물 없음" || r.Error == "가격이 적힌 매물 없음";
                row.Cells["typ"].Value = noListing ? "매물 없음" : "실패";
                row.Cells["typ"].ToolTipText = r.Error;
                row.Cells["typ"].Style.ForeColor = noListing ? DimColor : Color.FromArgb(230, 120, 110);
                row.Cells["cnt"].Value = r.Total > 0 ? r.Total.ToString() : "0";
            }
        }

        // 화폐별로 따로 더함 (환산 안 함): 예) 12 디바인 + 340 엑잘
        private void UpdateTotal()
        {
            Dictionary<string, double> sums = new Dictionary<string, double>();
            List<string> order = new List<string>();
            int missing = 0;
            foreach (DataGridViewRow row in gridGear.Rows)
            {
                GearEntry g = row.Tag as GearEntry;
                if (g == null || !g.IsUnique) continue;
                object v = row.Cells[0].Value;
                if (!(v is bool) || !(bool)v) continue;
                PriceResult r = prices.Cached(g.Unique);
                if (r != null && r.Ok)
                {
                    string c = r.Typical.Currency;
                    if (!sums.ContainsKey(c)) { sums[c] = 0; order.Add(c); }
                    sums[c] += r.Typical.Amount;
                }
                else missing++;
            }
            // 비싼 화폐 먼저
            string[] rank = { "mirror", "divine", "exalted", "chaos" };
            order.Sort(delegate(string a, string b)
            {
                int ia = Array.IndexOf(rank, a), ib = Array.IndexOf(rank, b);
                if (ia < 0) ia = 99;
                if (ib < 0) ib = 99;
                return ia.CompareTo(ib);
            });
            List<string> parts = new List<string>();
            foreach (string c in order) parts.Add(new Price(sums[c], c).ToString());
            string t = "선택한 고유 아이템 합계: " + (parts.Count > 0 ? string.Join(" + ", parts.ToArray()) : "-");
            if (missing > 0) t += "   · 미조회 " + missing + "개";
            lblTotal.Text = t;
            lblRates.Text = "거래소 등록 가격 그대로 (화폐 환산 안 함)   [" + settings.ServerLabel + " / " + (getLeague() ?? "리그 미선택") + "]";
        }

        private void SetStatus(string s)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(SetStatus), s); return; }
            lblStatus.Text = s;
        }

        private async void RunPricing(bool force)
        {
            if (pricing || cur == null) return;
            string league = getLeague();
            if (string.IsNullOrEmpty(league))
            {
                SetStatus("리그를 불러오지 못했습니다. 트레이 아이콘 → 리그를 확인하세요.");
                return;
            }
            pricing = true;
            btnPrice.Enabled = false;
            try
            {
                List<DataGridViewRow> targets = new List<DataGridViewRow>();
                foreach (DataGridViewRow row in gridGear.Rows)
                {
                    GearEntry g = row.Tag as GearEntry;
                    object v = row.Cells[0].Value;
                    if (g != null && g.IsUnique && v is bool && (bool)v) targets.Add(row);
                }
                if (targets.Count == 0)
                {
                    SetStatus("'포함'에 체크한 고유 아이템이 없습니다.");
                    return;
                }
                int n = 0, failed = 0;
                foreach (DataGridViewRow row in targets)
                {
                    n++;
                    GearEntry g = (GearEntry)row.Tag;
                    DateTime started = DateTime.Now;
                    PriceResult r = await prices.PriceUnique(league, g.Unique, force, delegate(string s) { SetStatus("(" + n + "/" + targets.Count + ") " + s); });
                    ShowPrice(row);
                    UpdateTotal();
                    if (!r.Ok) failed++;
                    if (r.Error != null && r.Error.Contains("요청 제한"))
                    {
                        SetStatus(r.Error + "  (조회된 것까지만 합계에 반영)");
                        return;
                    }
                    if (r.At >= started) await Task.Delay(1200); // 실제로 요청했으면 간격 두기
                }
                SetStatus("시세 조회 완료 " + DateTime.Now.ToString("HH:mm") + (failed > 0 ? " · 실패 " + failed + "개 (칸에 마우스 올리면 이유)" : "")
                    + " · " + settings.CacheMinutes + "분 안에 다시 누르면 저장된 값 사용");
            }
            catch (Exception ex)
            {
                SetStatus("시세 조회 오류: " + ex.Message);
            }
            finally
            {
                pricing = false;
                btnPrice.Enabled = true;
            }
        }

        private async void RepriceCurrent()
        {
            if (pricing || gridGear.CurrentRow == null) return;
            GearEntry g = gridGear.CurrentRow.Tag as GearEntry;
            if (g == null || !g.IsUnique) return;
            string league = getLeague();
            if (string.IsNullOrEmpty(league)) return;
            DataGridViewRow row = gridGear.CurrentRow;
            pricing = true;
            btnPrice.Enabled = false;
            try
            {
                PriceResult r = await prices.PriceUnique(league, g.Unique, true, SetStatus);
                ShowPrice(row);
                UpdateTotal();
                SetStatus(Names.Ko(g.Unique) + (r.Ok ? " 조회 완료" : " 조회 실패: " + r.Error));
            }
            finally
            {
                pricing = false;
                btnPrice.Enabled = true;
            }
        }

        private void GridGear_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || gridGear.Columns[e.ColumnIndex].Name != "web") return;
            OpenTrade(gridGear.Rows[e.RowIndex].Tag as GearEntry);
        }

        private void OpenTrade(GearEntry g)
        {
            if (g == null || !g.IsUnique) return;
            string league = getLeague();
            if (string.IsNullOrEmpty(league)) return;
            PriceResult r = prices.Cached(g.Unique);
            string url;
            if (r != null && !string.IsNullOrEmpty(r.QueryId)) url = api.WebUrl(league, r.QueryId);
            else
                url = "https://" + api.Host + "/trade2/search/poe2/" + Uri.EscapeDataString(league)
                    + "?q=" + Uri.EscapeDataString(api.SerializeForUrl(prices.UniqueQuery(g.Unique)));
            OpenUrl(url);
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(url); }
            catch (Exception ex) { SetStatus("브라우저 열기 실패: " + ex.Message); }
        }

        // ---------------- 조회(검색) ----------------

        private void ApplySearch()
        {
            string q = txtSearch.Text.Trim();
            int[] counts = new int[TabNames.Length];

            // 글 탭: 다시 그린 뒤 강조
            RenderAll();
            counts[0] = Highlight(rtbOverview, q);
            counts[2] = Highlight(rtbPassive, q);
            if (q.Length > 0 && counts[2] > 0 && treeMode) SetTreeMode(false); // 찾은 글자는 목록에서 보이도록
            counts[4] = Highlight(rtbRotation, q);
            counts[5] = Highlight(rtbLeveling, q);
            RenderCampaignStep();
            counts[6] = Highlight(rtbCampaign, q);
            counts[7] = Highlight(rtbEndgame, q);
            counts[8] = Highlight(rtbOptimize, q);

            // 표 탭: 맞는 줄만 보이기
            counts[1] = FilterGrid(gridSkills, q);
            counts[3] = FilterGrid(gridGear, q);

            for (int i = 0; i < TabNames.Length; i++)
                tabButtons[i].Text = q.Length > 0 && counts[i] > 0 ? TabNames[i] + " (" + counts[i] + ")" : TabNames[i];

            // 지금 탭에 결과가 없으면 결과 있는 첫 탭으로
            if (q.Length > 0 && counts[curTab] == 0)
            {
                for (int i = 0; i < counts.Length; i++)
                {
                    if (counts[i] > 0) { SelectTab(i); break; }
                }
            }
        }

        private static int Highlight(RichTextBox box, string q)
        {
            if (q.Length == 0) return 0;
            string text = box.Text;
            int count = 0, start = 0, first = -1;
            while (true)
            {
                int i = text.IndexOf(q, start, StringComparison.OrdinalIgnoreCase);
                if (i < 0) break;
                box.Select(i, q.Length);
                box.SelectionBackColor = HighlightColor;
                if (first < 0) first = i;
                count++;
                start = i + q.Length;
            }
            if (first >= 0)
            {
                box.Select(first, 0);
                box.ScrollToCaret();
            }
            return count;
        }

        private static int FilterGrid(DataGridView g, string q)
        {
            int count = 0;
            g.CurrentCell = null;
            foreach (DataGridViewRow row in g.Rows)
            {
                bool match = q.Length == 0;
                if (!match)
                {
                    foreach (DataGridViewCell c in row.Cells)
                    {
                        string s = Convert.ToString(c.Value) + " " + c.ToolTipText;
                        if (s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) { match = true; break; }
                    }
                }
                row.Visible = match;
                if (match && q.Length > 0) count++;
            }
            return count;
        }
    }
}
