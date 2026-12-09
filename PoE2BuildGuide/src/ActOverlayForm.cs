using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PoE2BuildGuide
{
    // 오버레이에 그릴 한 줄
    internal class OvLine
    {
        public string Text;
        public Color Color;
        public bool Bold;
        public bool Small;
        public string MapId;   // 있으면 이 자리에 길찾기 도식
        public OvLine(string text, Color color, bool bold) { Text = text; Color = color; Bold = bold; }
    }

    // 게임 위 작은 반투명 창: 지금 지역의 할 일·보상·길찾기 힌트
    //  - 평소: 클릭이 게임으로 통과, 포커스 안 뺏음, PoE 창이 앞에 있을 때만 보임
    //  - 위치 조정 모드: 드래그로 이동, 오른쪽 아래 모서리로 크기, 우클릭(또는 메뉴)으로 다시 고정
    internal class ActOverlayForm : Form
    {
        private readonly GuideForm guide;
        private readonly Settings settings;
        private readonly ZoneLog log;
        private readonly Timer timer;
        private bool locked = true;
        private int lastCount = -1;
        private List<OvLine> lines = new List<OvLine>();
        private Font fontNormal, fontBold, fontSmall;

        private static readonly Color Back = Color.FromArgb(16, 16, 22);

        public ActOverlayForm(GuideForm guide, Settings settings)
        {
            this.guide = guide;
            this.settings = settings;
            log = new ZoneLog(settings);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Back;
            DoubleBuffered = true;
            Text = "액트 오버레이";
            fontNormal = new Font("Malgun Gothic", 9.5f);
            fontBold = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);
            fontSmall = new Font("Malgun Gothic", 8.5f);
            ApplyOpacity();
            Bounds = LoadBounds();

            timer = new Timer();
            timer.Interval = 250;
            timer.Tick += delegate { OnTick(); };
        }

        public ZoneLog Log { get { return log; } }
        public bool Locked { get { return locked; } }

        public void Begin()
        {
            log.Start();
            timer.Start();
            Refresh2();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED | Native.WS_EX_TOPMOST;
                if (locked) cp.ExStyle |= Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public void ApplyOpacity()
        {
            int o = settings.ActOverlayOpacity;
            if (o < 30 || o > 100) o = 80;
            Opacity = o / 100.0;
        }

        private Rectangle LoadBounds()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Rectangle def = new Rectangle(wa.Right - 420, wa.Top + 200, 400, 560);
            string[] p = (settings.ActOverlayBounds ?? "").Split(',');
            int x, y, w, h;
            if (p.Length == 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h)
                && w >= 200 && h >= 120)
            {
                Rectangle r = new Rectangle(x, y, w, h);
                foreach (Screen s in Screen.AllScreens)
                    if (s.WorkingArea.IntersectsWith(r)) return r;
            }
            return def;
        }

        // ---------------- 고정 / 위치 조정 ----------------

        public void SetLocked(bool value)
        {
            if (locked == value) return;
            locked = value;
            if (IsHandleCreated)
            {
                try
                {
                    int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
                    if (locked) ex |= Native.WS_EX_TRANSPARENT; else ex &= ~Native.WS_EX_TRANSPARENT;
                    Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex);
                }
                catch { RecreateHandle(); } // CreateParams로 다시 만들기
            }
            if (locked)
            {
                settings.ActOverlayBounds = Left + "," + Top + "," + Width + "," + Height;
                settings.Save();
            }
            UpdateVisibility();
            Invalidate();
        }

        private const int WM_NCHITTEST = 0x84, WM_NCRBUTTONUP = 0xA5, HTCAPTION = 2, HTBOTTOMRIGHT = 17;

        protected override void WndProc(ref Message m)
        {
            if (!locked && m.Msg == WM_NCHITTEST)
            {
                Point p = PointToClient(new Point(unchecked((short)(long)m.LParam), unchecked((short)((long)m.LParam >> 16))));
                m.Result = (IntPtr)(p.X >= ClientSize.Width - 18 && p.Y >= ClientSize.Height - 18 ? HTBOTTOMRIGHT : HTCAPTION);
                return;
            }
            if (!locked && m.Msg == WM_NCRBUTTONUP)
            {
                SetLocked(true);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        // ---------------- 갱신 ----------------

        private void OnTick()
        {
            string id, scene, stat, file;
            int level, count;
            log.Read(out id, out level, out scene, out count, out stat, out file);
            if (count != lastCount)
            {
                lastCount = count;
                if (id.Length > 0) guide.ZoneEntered(id, level, scene);
                Refresh2();
            }
            guide.SetLogStatus(stat, id, scene);
            UpdateVisibility();
        }

        // 내용 다시 만들기 (가이드 쪽 진행 상황이 바뀌었을 때도 호출)
        public void Refresh2()
        {
            lines = guide.OverlayContent();
            Invalidate();
        }

        private DateTime lastWanted = DateTime.MinValue;

        // 보이기/숨기기. 깜박임 방지:
        //  - 보일 때 TopMost를 다시 설정하지 않음 (설정하면 창이 활성화되며 게임·빌드 창이 뒤로 가서 숨김↔보임 반복)
        //  - 오버레이 자신이 앞에 있어도 "보임"으로 침
        //  - 포커스가 잠깐 다른 곳에 가도 바로 숨기지 않고 0.7초 기다림
        private void UpdateVisibility()
        {
            bool fg = false;
            if (settings.ActOverlayOn)
            {
                try
                {
                    fg = !locked || settings.AnyWindow || Native.IsPoeForeground() || guide.IsForegroundGuide()
                        || (IsHandleCreated && Native.GetForegroundWindow() == Handle);
                }
                catch { fg = true; }
            }
            if (fg) lastWanted = DateTime.Now;
            if (fg)
            {
                if (!Visible) Show(); // ShowWithoutActivation + WS_EX_NOACTIVATE → 활성화 안 됨
            }
            else if (Visible && (!settings.ActOverlayOn || (DateTime.Now - lastWanted).TotalMilliseconds > 700))
            {
                Hide();
            }
        }

        // ---------------- 그리기 ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Back);
            int pad = 10, y = 8, w = ClientSize.Width - pad * 2;
            TextFormatFlags f = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left;
            foreach (OvLine l in lines)
            {
                if (l.MapId != null)
                {
                    MapDef m = MiniMaps.Get(l.MapId);
                    if (m == null) continue;
                    int mh = Math.Max(120, Math.Min((int)(w * 0.66), ClientSize.Height - y - 60));
                    y += MiniMaps.Draw(g, m, new Rectangle(pad, y + 2, w, mh), fontSmall, fontSmall) + 8;
                    continue;
                }
                Font font = l.Bold ? fontBold : l.Small ? fontSmall : fontNormal;
                if (string.IsNullOrEmpty(l.Text)) { y += 5; continue; }
                Size sz = TextRenderer.MeasureText(g, l.Text, font, new Size(w, int.MaxValue), f);
                if (y > ClientSize.Height - 6) break;
                TextRenderer.DrawText(g, l.Text, font, new Rectangle(pad, y, w, sz.Height), l.Color, f);
                y += sz.Height + 2;
            }
            if (!locked)
            {
                using (Pen p = new Pen(Color.FromArgb(230, 190, 90), 2))
                    g.DrawRectangle(p, 1, 1, ClientSize.Width - 3, ClientSize.Height - 3);
                string hint = "드래그 = 이동 · 오른쪽 아래 = 크기 · 우클릭 = 고정";
                Size hs = TextRenderer.MeasureText(hint, fontSmall);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(60, 50, 20)))
                    g.FillRectangle(b, 2, ClientSize.Height - hs.Height - 6, ClientSize.Width - 4, hs.Height + 4);
                TextRenderer.DrawText(g, hint, fontSmall, new Point(pad, ClientSize.Height - hs.Height - 4), Color.FromArgb(240, 210, 120));
                // 크기 조절 표시
                using (Pen p = new Pen(Color.FromArgb(240, 210, 120), 2))
                {
                    int r = ClientSize.Width - 4, bt = ClientSize.Height - 4;
                    g.DrawLine(p, r - 12, bt, r, bt - 12);
                    g.DrawLine(p, r - 6, bt, r, bt - 6);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                log.Dispose();
                fontNormal.Dispose();
                fontBold.Dispose();
                fontSmall.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
