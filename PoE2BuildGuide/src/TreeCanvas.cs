using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PoE2BuildGuide
{
    // 패시브 트리 그림: 휠 확대/축소, 드래그 이동, 더블클릭 맞춤, 마우스 올리면 노드 정보
    internal class TreeCanvas : Control
    {
        private static readonly Color Bg = Color.FromArgb(16, 16, 20);
        private static readonly Color EdgeOff = Color.FromArgb(52, 52, 62);
        private static readonly Color NodeOff = Color.FromArgb(78, 78, 90);
        private static readonly Color Main = Color.FromArgb(240, 200, 110);
        private static readonly Color Set1 = Color.FromArgb(110, 175, 255);
        private static readonly Color Set2 = Color.FromArgb(255, 130, 110);
        private static readonly Color AscOn = Color.FromArgb(200, 150, 255);
        private static readonly Color TextC = Color.FromArgb(225, 225, 225);

        private TreeGeo geo;
        private HashSet<int> alloc = new HashSet<int>(), ws1 = new HashSet<int>(), ws2 = new HashSet<int>();
        private string asc = "";
        private Dictionary<int, SocketJewel> jewels = new Dictionary<int, SocketJewel>();
        private string message = "";

        private float scale = 0.02f;       // 화면 픽셀 / 트리 좌표
        private PointF offset;             // 화면 중앙에 오는 트리 좌표
        private Point dragFrom;
        private bool dragging, dragged;
        private GeoNode hover;
        private Point mouse;
        private bool needFit;   // 크기가 정해진 뒤(탭이 보일 때) 맞춤

        public TreeCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Bg;
            Cursor = Cursors.Hand;
        }

        public bool HasTree { get { return geo != null && alloc.Count > 0; } }

        public void SetMessage(string msg)
        {
            geo = null;
            alloc.Clear();
            message = msg ?? "";
            Invalidate();
        }

        public void SetTree(TreeGeo g, IEnumerable<int> nodes, IEnumerable<int> set1, IEnumerable<int> set2, string ascendancy, IEnumerable<SocketJewel> socketJewels)
        {
            jewels = new Dictionary<int, SocketJewel>();
            if (socketJewels != null) foreach (SocketJewel j in socketJewels) jewels[j.Node] = j;
            geo = g;
            alloc = new HashSet<int>(nodes ?? new int[0]);
            ws1 = new HashSet<int>(set1 ?? new int[0]);
            ws2 = new HashSet<int>(set2 ?? new int[0]);
            asc = ascendancy ?? "";
            message = "";
            hover = null;
            needFit = true;
            if (ClientSize.Width > 200 && ClientSize.Height > 200) FitToBuild();
            Invalidate();
        }

        // 찍은 노드가 다 보이게 맞춤 (없으면 전체)
        public void FitToBuild()
        {
            if (geo == null) { Invalidate(); return; }
            if (ClientSize.Width < 200 || ClientSize.Height < 200) { needFit = true; return; }
            needFit = false;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            bool any = false;
            foreach (GeoNode n in geo.Nodes.Values)
            {
                if (alloc.Count > 0 && !alloc.Contains(n.Id)) continue;
                if (!Shown(n)) continue;
                any = true;
                if (n.X < minX) minX = n.X;
                if (n.Y < minY) minY = n.Y;
                if (n.X > maxX) maxX = n.X;
                if (n.Y > maxY) maxY = n.Y;
            }
            if (!any) { minX = -24000; maxX = 24000; minY = -24000; maxY = 24000; }
            float w = Math.Max(2000, maxX - minX), h = Math.Max(2000, maxY - minY);
            offset = new PointF((minX + maxX) / 2, (minY + maxY) / 2);
            float cw = Math.Max(100, ClientSize.Width - 40), ch = Math.Max(100, ClientSize.Height - 40);
            scale = Math.Min(cw / w, ch / h);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (needFit) FitToBuild();
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && needFit) FitToBuild();
        }

        // 다른 전직의 노드는 그리지 않음
        private bool Shown(GeoNode n)
        {
            return n.Asc.Length == 0 || n.Asc == asc;
        }

        private PointF ToScreen(float x, float y)
        {
            return new PointF((x - offset.X) * scale + ClientSize.Width / 2f, (y - offset.Y) * scale + ClientSize.Height / 2f);
        }

        private PointF ToTree(Point p)
        {
            return new PointF((p.X - ClientSize.Width / 2f) / scale + offset.X, (p.Y - ClientSize.Height / 2f) / scale + offset.Y);
        }

        private static Color JewelColor(SocketJewel j)
        {
            switch (j.Rarity)
            {
                case "고유": return Color.FromArgb(230, 140, 60);
                case "레어": return Color.FromArgb(255, 240, 110);
                case "마법": return Color.FromArgb(140, 150, 255);
                default: return Color.FromArgb(220, 220, 220);
            }
        }

        private Color NodeColor(GeoNode n)
        {
            if (!alloc.Contains(n.Id)) return NodeOff;
            if (ws1.Contains(n.Id)) return Set1;
            if (ws2.Contains(n.Id)) return Set2;
            if (n.Asc.Length > 0) return AscOn;
            return Main;
        }

        private float Radius(GeoNode n)
        {
            float r;
            switch (n.Type)
            {
                case 'K': r = 110; break;
                case 'N': case 'A': case 'M': case 'O': r = 75; break;
                case 'J': r = 70; break;
                case 'C': case 's': r = 90; break;
                default: r = 42; break;
            }
            return Math.Max(n.Type == 'S' || n.Type == 'a' ? 1.6f : 2.6f, r * scale);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (needFit && geo != null && ClientSize.Width >= 200 && ClientSize.Height >= 200) FitToBuild();
            g.Clear(Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (geo == null)
            {
                TextRenderer.DrawText(g, message, Font, ClientRectangle, Color.FromArgb(150, 150, 160),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }
            RectangleF view = new RectangleF(-60, -60, ClientSize.Width + 120, ClientSize.Height + 120);

            // 연결선: 안 찍은 것 먼저, 찍은 것 위에
            using (Pen off = new Pen(EdgeOff, Math.Max(1f, 14 * scale)))
            {
                foreach (int[] ed in geo.Edges)
                {
                    GeoNode a, b;
                    if (!geo.Nodes.TryGetValue(ed[0], out a) || !geo.Nodes.TryGetValue(ed[1], out b)) continue;
                    if (!Shown(a) || !Shown(b)) continue;
                    if (alloc.Contains(a.Id) && alloc.Contains(b.Id)) continue;
                    PointF pa = ToScreen(a.X, a.Y), pb = ToScreen(b.X, b.Y);
                    if (!view.Contains(pa) && !view.Contains(pb)) continue;
                    g.DrawLine(off, pa, pb);
                }
            }
            float onWidth = Math.Max(2f, 30 * scale);
            foreach (int[] ed in geo.Edges)
            {
                GeoNode a, b;
                if (!geo.Nodes.TryGetValue(ed[0], out a) || !geo.Nodes.TryGetValue(ed[1], out b)) continue;
                if (!alloc.Contains(a.Id) || !alloc.Contains(b.Id) || !Shown(a) || !Shown(b)) continue;
                PointF pa = ToScreen(a.X, a.Y), pb = ToScreen(b.X, b.Y);
                if (!view.Contains(pa) && !view.Contains(pb)) continue;
                Color c = ws1.Contains(a.Id) || ws1.Contains(b.Id) ? Set1 : ws2.Contains(a.Id) || ws2.Contains(b.Id) ? Set2 : a.Asc.Length > 0 ? AscOn : Main;
                using (Pen p = new Pen(Color.FromArgb(200, c), onWidth)) g.DrawLine(p, pa, pb);
            }

            // 노드
            List<GeoNode> labels = new List<GeoNode>();
            List<GeoNode> jewelLabels = new List<GeoNode>();
            foreach (GeoNode n in geo.Nodes.Values)
            {
                if (!Shown(n)) continue;
                PointF p = ToScreen(n.X, n.Y);
                if (!view.Contains(p)) continue;
                float r = Radius(n);
                bool on = alloc.Contains(n.Id);
                using (SolidBrush br = new SolidBrush(NodeColor(n)))
                {
                    if (n.Type == 'K' || n.Type == 'J')
                    {
                        // 키스톤·주얼 홈은 마름모
                        PointF[] dia = { new PointF(p.X, p.Y - r), new PointF(p.X + r, p.Y), new PointF(p.X, p.Y + r), new PointF(p.X - r, p.Y) };
                        g.FillPolygon(br, dia);
                    }
                    else g.FillEllipse(br, p.X - r, p.Y - r, r * 2, r * 2);
                }
                SocketJewel jw;
                if (n.Type == 'J' && jewels.TryGetValue(n.Id, out jw))
                {
                    // 주얼이 꽂힌 홈: 주얼 색 마름모 + 흰 테두리 + 번호
                    float jr = r + 2.5f;
                    PointF[] dia = { new PointF(p.X, p.Y - jr), new PointF(p.X + jr, p.Y), new PointF(p.X, p.Y + jr), new PointF(p.X - jr, p.Y) };
                    using (SolidBrush jb = new SolidBrush(JewelColor(jw))) g.FillPolygon(jb, dia);
                    using (Pen jp = new Pen(Color.White, 1.5f)) g.DrawPolygon(jp, dia);
                    using (Font nf = new Font(Font.FontFamily, 8f, FontStyle.Bold))
                        TextRenderer.DrawText(g, jw.Index.ToString(), nf, new Point((int)(p.X + jr + 2), (int)(p.Y - jr - 10)), JewelColor(jw));
                    jewelLabels.Add(n);
                }
                else if (on && (n.Type == 'N' || n.Type == 'K' || n.Type == 'A' || n.Type == 'O'))
                {
                    using (Pen ring = new Pen(Color.FromArgb(255, 255, 255), 1.2f)) g.DrawEllipse(ring, p.X - r - 1.5f, p.Y - r - 1.5f, r * 2 + 3, r * 2 + 3);
                    labels.Add(n);
                }
            }

            // 찍은 주요 노드 이름 (어느 정도 확대했을 때)
            if (scale > 0.035f)
            {
                using (Font f = new Font(Font.FontFamily, 8.5f))
                {
                    foreach (GeoNode n in labels)
                    {
                        PointF p = ToScreen(n.X, n.Y);
                        float r = Radius(n);
                        TextRenderer.DrawText(g, TreeKo.NameOr(n.Id, n.Name), f, new Point((int)(p.X + r + 4), (int)(p.Y - 8)), TextC);
                    }
                    foreach (GeoNode n in jewelLabels)
                    {
                        PointF p = ToScreen(n.X, n.Y);
                        float r = Radius(n) + 2.5f;
                        SocketJewel jw = jewels[n.Id];
                        TextRenderer.DrawText(g, jw.Name, f, new Point((int)(p.X + r + 4), (int)(p.Y + 2)), JewelColor(jw));
                    }
                }
            }

            DrawLegend(g);
            if (hover != null) DrawTip(g, hover);
        }

        private void DrawLegend(Graphics g)
        {
            string[] names = { "메인 트리", "무기 세트1", "무기 세트2", "전직", "안 찍음", "◆ 주얼(번호)" };
            Color[] cols = { Main, Set1, Set2, AscOn, NodeOff, Color.FromArgb(230, 140, 60) };
            int x = 10, y = 8;
            using (SolidBrush back = new SolidBrush(Color.FromArgb(170, 16, 16, 20))) g.FillRectangle(back, 4, 4, 124, names.Length * 18 + 30);
            for (int i = 0; i < names.Length; i++)
            {
                using (SolidBrush b = new SolidBrush(cols[i])) g.FillEllipse(b, x, y + 4 + i * 18, 10, 10);
                TextRenderer.DrawText(g, names[i], Font, new Point(x + 16, y + i * 18), TextC);
            }
            TextRenderer.DrawText(g, "휠 확대 · 드래그 이동", Font, new Point(x, y + names.Length * 18 + 2), Color.FromArgb(130, 130, 140));
        }

        private void DrawTip(Graphics g, GeoNode n)
        {
            string ko = TreeKo.Name(n.Id, n.Name);
            bool small = n.Type == 'S' || n.Type == 'a';
            string title = ko ?? (small ? (n.Asc.Length > 0 ? "전직 작은 노드" : "작은 노드") : (n.Name.Length > 0 ? n.Name : "(이름 없음)"));
            string sub = n.Name.Length > 0 && n.Name != title ? n.Name : "";
            string state = alloc.Contains(n.Id) ? (ws1.Contains(n.Id) ? "무기 세트1" : ws2.Contains(n.Id) ? "무기 세트2" : n.Asc.Length > 0 ? "전직" : "찍음") : "안 찍음";
            string kind = n.Type == 'K' ? "키스톤" : n.Type == 'N' ? "주요 노드" : n.Type == 'J' ? "주얼 홈" : n.Asc.Length > 0 ? "전직 노드" : "작은 노드";
            string body = TreeKo.StatsText(n.Stats, "\n");
            if (sub.Length > 0) body = body.Length > 0 ? sub + "\n" + body : sub;
            SocketJewel tj;
            if (n.Type == 'J' && jewels.TryGetValue(n.Id, out tj))
            {
                title = "주얼 " + tj.Index + ": " + tj.Name;
                body = tj.Rarity + " 주얼" + (tj.Mods.Count > 0 ? "\n" + string.Join("\n", tj.Mods.ToArray()) : "");
            }
            using (Font bold = new Font(Font, FontStyle.Bold))
            {
                Size s1 = TextRenderer.MeasureText(title + "  [" + kind + " · " + state + "]", bold);
                Size s2 = body.Length > 0 ? TextRenderer.MeasureText(body, Font, new Size(380, 1000), TextFormatFlags.WordBreak) : Size.Empty;
                int w = Math.Max(s1.Width, s2.Width) + 16, h = s1.Height + s2.Height + 14;
                int x = mouse.X + 16, y = mouse.Y + 16;
                if (x + w > ClientSize.Width) x = mouse.X - w - 8;
                if (y + h > ClientSize.Height) y = Math.Max(0, ClientSize.Height - h);
                using (SolidBrush back = new SolidBrush(Color.FromArgb(235, 30, 30, 36))) g.FillRectangle(back, x, y, w, h);
                using (Pen border = new Pen(Color.FromArgb(90, 90, 100))) g.DrawRectangle(border, x, y, w, h);
                Color tc = n.Type == 'J' && jewels.ContainsKey(n.Id) ? JewelColor(jewels[n.Id]) : NodeColor(n) == NodeOff ? TextC : NodeColor(n);
                TextRenderer.DrawText(g, title + "  [" + kind + " · " + state + "]", bold, new Point(x + 8, y + 6), tc);
                if (body.Length > 0)
                    TextRenderer.DrawText(g, body, Font, new Rectangle(x + 8, y + 8 + s1.Height, 380, s2.Height + 4), TextC, TextFormatFlags.WordBreak);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (geo == null) return;
            PointF before = ToTree(e.Location);
            float f = e.Delta > 0 ? 1.25f : 0.8f;
            scale = Math.Max(0.004f, Math.Min(0.4f, scale * f));
            PointF after = ToTree(e.Location);
            offset = new PointF(offset.X + before.X - after.X, offset.Y + before.Y - after.Y);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Focus(); // 휠 이벤트 받기
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { dragging = true; dragged = false; dragFrom = e.Location; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            if (!dragged) FitToBuild();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != null) { hover = null; Invalidate(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if (geo == null) return;
            if (dragging)
            {
                int dx = e.X - dragFrom.X, dy = e.Y - dragFrom.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 2) dragged = true;
                offset = new PointF(offset.X - dx / scale, offset.Y - dy / scale);
                dragFrom = e.Location;
                hover = null;
                Invalidate();
                return;
            }
            // 가장 가까운 노드 (반지름 + 6px 안)
            GeoNode best = null;
            float bestD = float.MaxValue;
            foreach (GeoNode n in geo.Nodes.Values)
            {
                if (!Shown(n)) continue;
                PointF p = ToScreen(n.X, n.Y);
                float dx = p.X - e.X, dy = p.Y - e.Y, d = dx * dx + dy * dy;
                float lim = Radius(n) + 6;
                if (d <= lim * lim && d < bestD) { best = n; bestD = d; }
            }
            if (best != hover) { hover = best; Invalidate(); }
            else if (hover != null) Invalidate();
        }
    }
}
