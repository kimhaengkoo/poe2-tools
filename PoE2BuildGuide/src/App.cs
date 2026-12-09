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

namespace PoE2BuildGuide
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool created;
            using (Mutex m = new Mutex(true, "PoE2BuildGuide_SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show("PoE2 빌드 가이드가 이미 실행 중입니다. (트레이 아이콘 확인)", "PoE2 빌드 가이드");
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

    // 트레이 아이콘 + Alt+(단축키) 키보드 훅 + 서버/리그 선택
    internal class TrayApp : ApplicationContext
    {
        private readonly Settings settings;
        private readonly TradeApi api;
        private readonly PriceService prices;
        private readonly GuideForm guide;
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem miKakao, miGgg, miLeague;
        private readonly Native.LowLevelKeyboardProc hookProc; // GC 방지용 참조
        private IntPtr hookId = IntPtr.Zero;
        private IntPtr guideHandle;          // 훅 스레드에서 쓰는 창 핸들 (컨트롤 직접 접근 안 함)
        private uint hookThreadId;
        private readonly uint hotkeyVk;
        private string league;
        private List<KeyValuePair<string, string>> leagues = new List<KeyValuePair<string, string>>();
        private DateTime leaguesLoadedAt = DateTime.MinValue, leaguesTriedAt = DateTime.MinValue;
        private DateTime lastTrigger = DateTime.MinValue;

        public TrayApp()
        {
            settings = Settings.Load();
            api = new TradeApi(settings);
            prices = new PriceService(settings, api);
            league = settings.League;
            hotkeyVk = (uint)char.ToUpperInvariant(settings.Hotkey[0]); // A~Z, 0~9는 문자 코드 = 가상 키 코드
            guide = new GuideForm(settings, api, prices, delegate { return league; });
            guideHandle = guide.Handle; // BeginInvoke용 핸들 생성

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem("빌드 창 열기/닫기 (Alt+" + settings.Hotkey + ")", null, delegate { guide.Toggle(); }));
            menu.Items.Add(new ToolStripMenuItem("창 위치 초기화 (화면 오른쪽 위로)", null, delegate { guide.ResetWindowPosition(); }));
            menu.Items.Add(new ToolStripMenuItem("PoB 코드로 빌드 추가", null, delegate { guide.OpenImport(); }));
            ToolStripMenuItem miOverlay = new ToolStripMenuItem("게임 위 액트 오버레이");
            ToolStripMenuItem miOvOn = new ToolStripMenuItem("켜기", null, delegate { guide.ToggleActOverlay(); });
            miOverlay.DropDownItems.Add(miOvOn);
            miOverlay.DropDownItems.Add(new ToolStripMenuItem("위치·크기 조정 (다시 누르면 고정)", null, delegate { guide.UnlockActOverlay(); }));
            ToolStripMenuItem miOpacity = new ToolStripMenuItem("투명도");
            foreach (int pct in new[] { 50, 65, 80, 90, 100 })
            {
                int v = pct;
                miOpacity.DropDownItems.Add(new ToolStripMenuItem(v + "%", null, delegate { guide.SetActOverlayOpacity(v); }));
            }
            miOverlay.DropDownItems.Add(miOpacity);
            miOverlay.DropDownItems.Add(new ToolStripMenuItem("게임 로그 위치 지정... (KakaoClient.txt / Client.txt)", null, delegate { guide.ChooseLogFile(); }));
            miOverlay.DropDownOpening += delegate
            {
                miOvOn.Checked = guide.ActOverlayOn;
                foreach (ToolStripItem it in miOpacity.DropDownItems)
                {
                    ToolStripMenuItem mi = it as ToolStripMenuItem;
                    if (mi != null) mi.Checked = mi.Text == settings.ActOverlayOpacity + "%";
                }
            };
            menu.Items.Add(miOverlay);
            menu.Items.Add(new ToolStripMenuItem("빌드 파일 다시 읽기", null, delegate { LoadBuilds(); }));
            menu.Items.Add(new ToolStripMenuItem("게임 데이터 업데이트 확인", null, delegate { guide.UpdateData(true); }));
            menu.Items.Add(new ToolStripSeparator());
            miKakao = new ToolStripMenuItem("서버: 카카오", null, delegate { SetServer("kakao"); });
            miGgg = new ToolStripMenuItem("서버: GGG (국제)", null, delegate { SetServer("ggg"); });
            miLeague = new ToolStripMenuItem("리그");
            menu.Items.Add(miKakao);
            menu.Items.Add(miGgg);
            menu.Items.Add(miLeague);
            menu.Items.Add(new ToolStripMenuItem("리그 목록 새로고침", null, delegate { LoadLeagues(false); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("builds 폴더 열기", null, delegate
            {
                try { System.IO.Directory.CreateDirectory(BuildGuide.Dir); Process.Start(BuildGuide.Dir); } catch { }
            }));
            menu.Items.Add(new ToolStripMenuItem("설정 파일 열기 (settings.ini)", null, delegate
            {
                try { Process.Start("notepad.exe", "\"" + Settings.FilePath + "\""); } catch { }
            }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("종료", null, delegate { ExitThread(); }));

            tray = new NotifyIcon();
            tray.Icon = MakeIcon();
            tray.Text = "PoE2 빌드 가이드 (Alt+" + settings.Hotkey + ")";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { guide.Toggle(); };
            // 창을 열 때 리그 목록이 30분 넘게 묵었으면 조용히 다시 받기
            // (새 리그 시작·1.0 출시처럼 프로그램을 켜 둔 채 리그가 바뀌는 경우)
            guide.VisibleChanged += delegate
            {
                if (!guide.Visible) return;
                if ((DateTime.Now - leaguesLoadedAt).TotalMinutes < 30) return;
                if ((DateTime.Now - leaguesTriedAt).TotalMinutes < 5) return;
                LoadLeagues(true);
            };
            UpdateServerMenu();
            guide.Notify = delegate(string msg) { tray.ShowBalloonTip(4000, "PoE2 빌드 가이드", msg, ToolTipIcon.Info); };

            hookProc = HookCallback;
            int hookErr = StartHookThread();
            if (hookId == IntPtr.Zero)
                MessageBox.Show("키보드 훅 설치 실패 (오류 " + hookErr + ")", "PoE2 빌드 가이드");

            LoadBuilds();
            LoadLeagues(false);
            guide.ShowGuide();
            tray.ShowBalloonTip(2500, "PoE2 빌드 가이드", "게임 중 Alt+" + settings.Hotkey + " 로 열고 닫기", ToolTipIcon.Info);
        }

        protected override void ExitThreadCore()
        {
            if (hookThreadId != 0) Native.PostThreadMessage(hookThreadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            if (guide.Visible) guide.HideGuide();
            tray.Visible = false;
            tray.Dispose();
            guide.Dispose();
            base.ExitThreadCore();
        }

        private void LoadBuilds()
        {
            guide.ReloadBuilds(null);
        }

        private static Icon MakeIcon()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (Brush b = new SolidBrush(Color.FromArgb(90, 140, 220))) g.FillEllipse(b, 1, 1, 30, 30);
                using (Font f = new Font("Arial", 15f, FontStyle.Bold))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("B", f, Brushes.White, new RectangleF(0, 1, 32, 32), sf);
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
            prices.ClearCache(); // 서버가 바뀌면 시세도 다름
            UpdateServerMenu();
            LoadLeagues(false);
        }

        private void UpdateServerMenu()
        {
            miKakao.Checked = settings.Server != "ggg";
            miGgg.Checked = settings.Server == "ggg";
        }

        private async void LoadLeagues(bool quiet)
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
                {
                    prices.ClearCache(); // 리그가 바뀌면 예전 리그 시세는 버림
                    tray.ShowBalloonTip(4000, "PoE2 빌드 가이드", "거래소 리그: " + pick, ToolTipIcon.Info);
                }
                league = pick;
                leaguesLoadedAt = DateTime.Now;
                RebuildLeagueMenu();
            }
            catch (Exception ex)
            {
                if (quiet) return; // 창 열 때 하는 조용한 새로고침은 실패해도 알리지 않음
                if (!string.IsNullOrEmpty(settings.League)) league = settings.League;
                miLeague.DropDownItems.Clear();
                miLeague.DropDownItems.Add(new ToolStripMenuItem("불러오기 실패: " + ex.Message) { Enabled = false });
                if (league != null) miLeague.DropDownItems.Add(new ToolStripMenuItem(league) { Checked = true });
                tray.ShowBalloonTip(4000, "PoE2 빌드 가이드", "리그 목록을 못 불러왔습니다: " + ex.Message, ToolTipIcon.Warning);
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
                    if (league != id) prices.ClearCache();
                    league = id;
                    settings.League = id;
                    settings.Save();
                    RebuildLeagueMenu();
                };
                miLeague.DropDownItems.Add(mi);
            }
            miLeague.Text = "리그: " + (league ?? "없음");
        }

        // ---------------- Alt+단축키 ----------------

        // 키보드 훅은 전용 스레드에서 돌림.
        // 화면 스레드가 트리 그리기·데이터 읽기로 바쁘면 Windows가 훅 응답이 늦다고 몰래 끊어 버리기 때문
        private int StartHookThread()
        {
            int err = 0;
            System.Threading.ManualResetEvent ready = new System.Threading.ManualResetEvent(false);
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                hookThreadId = Native.GetCurrentThreadId();
                using (Process cur = Process.GetCurrentProcess())
                using (ProcessModule mod = cur.MainModule)
                {
                    hookId = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, hookProc, Native.GetModuleHandle(mod.ModuleName), 0);
                }
                if (hookId == IntPtr.Zero) err = Marshal.GetLastWin32Error();
                ready.Set();
                if (hookId == IntPtr.Zero) return;
                Application.Run(); // 이 스레드의 메시지 루프 (훅 호출을 받는 곳)
                Native.UnhookWindowsHookEx(hookId);
            });
            t.IsBackground = true;
            t.Name = "KeyboardHook";
            t.Start();
            ready.WaitOne(5000);
            return err;
        }

        private bool GuideIsForeground()
        {
            return Native.GetForegroundWindow() == guideHandle;
        }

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
                    if (k.vkCode == hotkeyVk && alt && !injected && !Native.IsKeyDown(Native.VK_CONTROL)
                        && (settings.AnyWindow || Native.IsPoeForeground() || GuideIsForeground()))
                    {
                        if ((DateTime.Now - lastTrigger).TotalMilliseconds > 300)
                        {
                            lastTrigger = DateTime.Now;
                            guide.BeginInvoke(new MethodInvoker(guide.Toggle));
                        }
                        return (IntPtr)1; // 게임에는 전달 안 함
                    }
                }
            }
            return Native.CallNextHookEx(hookId, nCode, wParam, lParam);
        }
    }
}
