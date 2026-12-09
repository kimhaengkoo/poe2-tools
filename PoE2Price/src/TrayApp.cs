using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PoE2Price
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool created;
            using (Mutex m = new Mutex(true, "PoE2PriceOverlay_SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show("PoE2 시세 오버레이가 이미 실행 중입니다. (트레이 아이콘 확인)", "PoE2 시세");
                    return;
                }
                try { Native.SetProcessDPIAware(); } catch { }
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768; // TLS 1.2 / 1.1
                ServicePointManager.Expect100Continue = false;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
            }
        }
    }

    // 트레이 아이콘 + Alt+D 키보드 훅 + 클립보드 캡처
    internal class TrayApp : ApplicationContext
    {
        private readonly Settings settings;
        private readonly TradeApi api;
        private readonly OverlayForm overlay;
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem miKakao, miGgg, miLeague;
        private readonly Native.LowLevelKeyboardProc hookProc; // GC 방지용 참조
        private IntPtr hookId = IntPtr.Zero;
        private string league;
        private List<KeyValuePair<string, string>> leagues = new List<KeyValuePair<string, string>>();
        private DateTime leaguesLoadedAt = DateTime.MinValue, leaguesTriedAt = DateTime.MinValue;
        private bool updatingData;
        private DateTime lastTrigger = DateTime.MinValue;
        private bool busy;

        public TrayApp()
        {
            settings = Settings.Load();
            api = new TradeApi(settings);
            league = settings.League;
            overlay = new OverlayForm(settings, api, delegate { return league; });
            IntPtr force = overlay.Handle; // BeginInvoke용 핸들 생성

            ContextMenuStrip menu = new ContextMenuStrip();
            miKakao = new ToolStripMenuItem("서버: 카카오", null, delegate { SetServer("kakao"); });
            miGgg = new ToolStripMenuItem("서버: GGG (국제)", null, delegate { SetServer("ggg"); });
            miLeague = new ToolStripMenuItem("리그");
            menu.Items.Add(miKakao);
            menu.Items.Add(miGgg);
            menu.Items.Add(miLeague);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("클립보드의 아이템으로 검색", null, delegate { SearchFromClipboard(); }));
            menu.Items.Add(new ToolStripMenuItem("리그 목록 새로고침", null, delegate { LoadLeagues(); }));
            menu.Items.Add(new ToolStripMenuItem("게임 데이터 업데이트 확인", null, delegate { UpdateData(); }));
            menu.Items.Add(new ToolStripMenuItem("설정 파일 열기 (settings.ini)", null, delegate
            {
                try { Process.Start("notepad.exe", "\"" + Settings.FilePath + "\""); } catch { }
            }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("종료", null, delegate { ExitThread(); }));

            tray = new NotifyIcon();
            tray.Icon = MakeIcon();
            tray.Text = "PoE2 시세 (Alt+D)";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { SearchFromClipboard(); };
            UpdateServerMenu();

            hookProc = HookCallback;
            using (Process cur = Process.GetCurrentProcess())
            using (ProcessModule mod = cur.MainModule)
            {
                hookId = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, hookProc, Native.GetModuleHandle(mod.ModuleName), 0);
            }
            if (hookId == IntPtr.Zero)
                MessageBox.Show("키보드 훅 설치 실패 (오류 " + Marshal.GetLastWin32Error() + ")", "PoE2 시세");

            // 데이터 미리 읽기(첫 Alt+D 지연 방지) + 리그 목록
            Task.Run(delegate { try { LangData.Get("ko"); LangData.Get("en"); } catch { } });
            LoadLeagues();
            tray.ShowBalloonTip(2500, "PoE2 시세", "게임에서 아이템에 마우스를 올리고 Alt+D", ToolTipIcon.Info);
        }

        protected override void ExitThreadCore()
        {
            if (hookId != IntPtr.Zero) Native.UnhookWindowsHookEx(hookId);
            tray.Visible = false;
            tray.Dispose();
            overlay.Dispose();
            base.ExitThreadCore();
        }

        private static Icon MakeIcon()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (Brush b = new SolidBrush(Color.FromArgb(200, 150, 60))) g.FillEllipse(b, 1, 1, 30, 30);
                using (Font f = new Font("Arial", 15f, FontStyle.Bold))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("₩", f, Brushes.Black, new RectangleF(0, 1, 32, 32), sf);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        // ---------------- 서버 / 리그 ----------------

        private void SetServer(string server)
        {
            if (settings.Server == server) return;
            settings.Server = server;
            settings.League = "";
            league = null;
            settings.Save();
            UpdateServerMenu();
            LoadLeagues();
        }

        private void UpdateServerMenu()
        {
            miKakao.Checked = settings.Server != "ggg";
            miGgg.Checked = settings.Server == "ggg";
        }

        private async void LoadLeagues()
        {
            await LoadLeaguesTask(false);
        }

        // 리그 목록이 30분 넘게 묵었으면 true (새 리그 시작·1.0 출시처럼 켜 둔 채 리그가 바뀌는 경우 대비)
        private bool LeaguesStale()
        {
            return (DateTime.Now - leaguesLoadedAt).TotalMinutes >= 30
                && (DateTime.Now - leaguesTriedAt).TotalMinutes >= 5;
        }

        private async Task LoadLeaguesTask(bool quiet)
        {
            leaguesTriedAt = DateTime.Now;
            if (!quiet)
            {
                miLeague.DropDownItems.Clear();
                miLeague.DropDownItems.Add(new ToolStripMenuItem("불러오는 중...") { Enabled = false });
            }
            try
            {
                List<KeyValuePair<string, string>> list = await Task.Run(() => api.Leagues());
                leagues = list;
                string pick = null;
                foreach (KeyValuePair<string, string> l in list) if (l.Key == settings.League) pick = l.Key;
                if (pick == null)
                {
                    foreach (KeyValuePair<string, string> l in list)
                    {
                        string id = l.Key;
                        if (id.Contains("Standard") || id.Contains("Hardcore") || id.StartsWith("HC") || id.Contains("SSF")) continue;
                        pick = id;
                        break;
                    }
                }
                if (pick == null && list.Count > 0) pick = list[0].Key;
                if (!string.IsNullOrEmpty(league) && pick != null && league != pick)
                    tray.ShowBalloonTip(3000, "PoE2 시세", "거래소 리그: " + pick, ToolTipIcon.Info);
                league = pick;
                leaguesLoadedAt = DateTime.Now;
                RebuildLeagueMenu();
            }
            catch (Exception ex)
            {
                if (quiet) return; // 검색 전에 하는 조용한 새로고침은 실패해도 알리지 않음
                if (!string.IsNullOrEmpty(settings.League)) league = settings.League;
                miLeague.DropDownItems.Clear();
                miLeague.DropDownItems.Add(new ToolStripMenuItem("불러오기 실패: " + ex.Message) { Enabled = false });
                if (league != null) miLeague.DropDownItems.Add(new ToolStripMenuItem(league) { Checked = true });
                tray.ShowBalloonTip(4000, "PoE2 시세", "리그 목록을 못 불러왔습니다: " + ex.Message, ToolTipIcon.Warning);
            }
        }

        private void RebuildLeagueMenu()
        {
            miLeague.DropDownItems.Clear();
            foreach (KeyValuePair<string, string> l in leagues)
            {
                string id = l.Key;
                ToolStripMenuItem mi = new ToolStripMenuItem(l.Value);
                mi.Checked = id == league;
                mi.Click += delegate
                {
                    league = id;
                    settings.League = id;
                    settings.Save();
                    RebuildLeagueMenu();
                };
                miLeague.DropDownItems.Add(mi);
            }
            miLeague.Text = "리그: " + (league ?? "없음");
        }

        // ---------------- Alt+D ----------------

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == Native.WM_SYSKEYDOWN || msg == Native.WM_KEYDOWN)
                {
                    Native.KBDLLHOOKSTRUCT k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                    bool alt = (k.flags & Native.LLKHF_ALTDOWN) != 0;
                    bool injected = (k.flags & Native.LLKHF_INJECTED) != 0;
                    if (k.vkCode == Native.VK_D && alt && !injected && !Native.IsKeyDown(Native.VK_CONTROL)
                        && (settings.AnyWindow || Native.IsPoeForeground()))
                    {
                        if ((DateTime.Now - lastTrigger).TotalMilliseconds > 400)
                        {
                            lastTrigger = DateTime.Now;
                            overlay.BeginInvoke(new MethodInvoker(OnHotkey));
                        }
                        return (IntPtr)1; // 게임에 Alt+D 전달 안 함
                    }
                }
            }
            return Native.CallNextHookEx(hookId, nCode, wParam, lParam);
        }

        private static string SafeGetText()
        {
            for (int i = 0; i < 5; i++)
            {
                try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
                catch (ExternalException) { Thread.Sleep(15); }
            }
            return "";
        }

        private static void SafeSetText(string s)
        {
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    if (string.IsNullOrEmpty(s)) Clipboard.Clear();
                    else Clipboard.SetText(s);
                    return;
                }
                catch (ExternalException) { Thread.Sleep(15); }
            }
        }

        private async void OnHotkey()
        {
            if (busy) return;
            busy = true;
            try
            {
                string before = SafeGetText();
                SafeSetText("");
                Native.SendCtrlC();

                string text = "";
                for (int waited = 0; waited < 800; waited += 40)
                {
                    await Task.Delay(40);
                    text = SafeGetText();
                    if (ItemParser.LooksLikeItem(text)) break;
                }
                if (settings.RestoreClipboard && !ItemParser.LooksLikeItem(before)) SafeSetText(before);

                if (!ItemParser.LooksLikeItem(text))
                {
                    tray.ShowBalloonTip(1500, "PoE2 시세", "아이템 정보를 복사하지 못했습니다. 아이템 위에 마우스를 올리고 다시 시도하세요.", ToolTipIcon.Warning);
                    return;
                }
                if (LeaguesStale()) await LoadLeaguesTask(true);
                ShowParsed(text);
            }
            finally
            {
                busy = false;
            }
        }

        private async void SearchFromClipboard()
        {
            string text = SafeGetText();
            if (!ItemParser.LooksLikeItem(text))
            {
                tray.ShowBalloonTip(2000, "PoE2 시세", "클립보드에 PoE2 아이템 정보가 없습니다. 게임에서 아이템 위 Ctrl+C 후 다시 시도하세요.", ToolTipIcon.Info);
                return;
            }
            if (LeaguesStale()) await LoadLeaguesTask(true);
            ShowParsed(text);
        }

        // ---------------- 게임 데이터 (Exiled Exchange 2의 한글/영문 옵션·아이템 이름) ----------------
        // 새 리그·1.0처럼 옵션·아이템이 바뀌면 EE2가 갱신된 뒤 눌러서 data 폴더를 새로 받음

        private static void WarmUpData()
        {
            Task.Run(delegate { try { LangData.Get("ko"); LangData.Get("en"); } catch { } });
        }

        private async void UpdateData()
        {
            if (updatingData) return;
            updatingData = true;
            tray.ShowBalloonTip(2000, "PoE2 시세", "게임 데이터 새 버전 확인 중...", ToolTipIcon.Info);
            try
            {
                DataUpdateResult r = await Task.Run(() => DataUpdater.CheckAndUpdate(true, delegate(string s) { }));
                if (r.Error != null)
                    tray.ShowBalloonTip(5000, "PoE2 시세", "데이터 업데이트 실패: " + r.Error, ToolTipIcon.Warning);
                else if (r.Updated)
                {
                    WarmUpData(); // 새 데이터 미리 읽기 (기다리지 않음)
                    tray.ShowBalloonTip(4000, "PoE2 시세", "게임 데이터를 새 버전으로 바꿨습니다 (" + r.Date + " 기준)", ToolTipIcon.Info);
                }
                else
                    tray.ShowBalloonTip(3000, "PoE2 시세", "이미 최신 데이터입니다 (" + DataUpdater.CurrentDate + " 기준)", ToolTipIcon.Info);
            }
            finally
            {
                updatingData = false;
            }
        }

        private void ShowParsed(string text)
        {
            ParsedItem it;
            try
            {
                it = ItemParser.Parse(text);
            }
            catch (Exception ex)
            {
                tray.ShowBalloonTip(3000, "PoE2 시세", "아이템 분석 실패: " + ex.Message, ToolTipIcon.Error);
                return;
            }
            overlay.ShowItem(it, Cursor.Position);
        }
    }
}
