using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace PoE2BuildGuide
{
    // 지역별 간단한 길찾기 도식 (guides\minimaps.txt, 메모장으로 수정 가능)
    // 좌표는 0~100 (왼쪽 위 0,0 / 오른쪽 아래 100,100), 위쪽 = 북쪽
    //   @지역ID                 도식 시작 (campaign.txt의 ID와 같음)
    //   area rect x y w h       지형 윤곽 (사각형)      area ellipse x y w h (타원)
    //   area poly x y x y ...   지형 윤곽 (다각형)
    //   wall x y x y ...        따라갈 벽 (하늘색 굵은 선)
    //   path x y x y ...        추천 경로 (점선 화살표)
    //   start x y [이름]        입구 (초록)
    //   boss x y [이름]         보스 (빨강)
    //   exit x y [이름]         출구 (파랑)
    //   wp x y                  웨이포인트
    //   poi x y [이름]          관심 지점 (노랑)
    //   alt x y [이름]          시드에 따라 이쪽일 수도 (회색 점선 원)
    //   star x y [이름]         영구 보상 (금색 별)
    //   note 글                 도식 아래 작은 설명
    internal class MapCmd
    {
        public string Kind;
        public string Sub;            // area 모양
        public List<PointF> Pts = new List<PointF>();
        public string Label = "";
    }

    internal class MapDef
    {
        public string Id;
        public List<MapCmd> Cmds = new List<MapCmd>();
        public List<string> Notes = new List<string>();
    }

    internal static class MiniMaps
    {
        private static Dictionary<string, MapDef> maps;
        private static DateTime loadedStamp;

        public static string FilePath { get { return Path.Combine(Path.Combine(Settings.BaseDir, "guides"), "minimaps.txt"); } }

        public static void Reset() { maps = null; }

        public static MapDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try
            {
                DateTime t = File.Exists(FilePath) ? File.GetLastWriteTime(FilePath) : DateTime.MinValue;
                if (maps == null || t != loadedStamp) { maps = Load(); loadedStamp = t; } // 메모장으로 고치면 바로 반영
            }
            catch { if (maps == null) maps = new Dictionary<string, MapDef>(); }
            foreach (string part in id.Split(','))
            {
                MapDef d;
                if (maps.TryGetValue(part.Trim(), out d)) return d;
            }
            return null;
        }

        private static Dictionary<string, MapDef> Load()
        {
            Dictionary<string, MapDef> d = new Dictionary<string, MapDef>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(FilePath)) return d;
            MapDef cur = null;
            foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                string line = raw.Trim();
                int sc = line.IndexOf(" ;");
                if (sc >= 0) line = line.Substring(0, sc).Trim();
                if (line.Length == 0 || line[0] == ';') continue;
                if (line[0] == '@')
                {
                    string id = line.Substring(1).Trim();
                    int sp = id.IndexOf(' ');
                    if (sp > 0) id = id.Substring(0, sp);
                    cur = new MapDef();
                    cur.Id = id;
                    foreach (string part in id.Split(',')) d[part.Trim()] = cur;
                    continue;
                }
                if (cur == null) continue;
                string[] tok = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                string kind = tok[0].ToLowerInvariant();
                if (kind == "note") { cur.Notes.Add(line.Substring(4).Trim()); continue; }
                MapCmd c = new MapCmd();
                c.Kind = kind;
                int i = 1;
                if (kind == "area" && tok.Length > 1) { c.Sub = tok[1].ToLowerInvariant(); i = 2; }
                List<float> nums = new List<float>();
                for (; i < tok.Length; i++)
                {
                    float f;
                    if (!float.TryParse(tok[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) break;
                    nums.Add(f);
                }
                if (i < tok.Length) c.Label = string.Join(" ", tok, i, tok.Length - i);
                for (int k = 0; k + 1 < nums.Count; k += 2) c.Pts.Add(new PointF(nums[k], nums[k + 1]));
                if (c.Kind == "area" && c.Sub != "poly" && nums.Count >= 4)
                {
                    c.Pts.Clear();
                    c.Pts.Add(new PointF(nums[0], nums[1]));
                    c.Pts.Add(new PointF(nums[2], nums[3])); // w, h
                }
                if (c.Pts.Count > 0) cur.Cmds.Add(c);
            }
            return d;
        }

        // ---------------- 그리기 ----------------

        private static readonly Color CArea = Color.FromArgb(38, 42, 54), CAreaLine = Color.FromArgb(95, 102, 122),
            CWall = Color.FromArgb(90, 200, 235), CPath = Color.FromArgb(240, 215, 120), CStart = Color.FromArgb(110, 220, 120),
            CBoss = Color.FromArgb(240, 80, 80), CExit = Color.FromArgb(110, 160, 255), CWp = Color.FromArgb(120, 230, 240),
            CPoi = Color.FromArgb(250, 220, 90), CAlt = Color.FromArgb(150, 150, 160), CStar = Color.FromArgb(255, 200, 60),
            CLabel = Color.FromArgb(220, 222, 230);

        // box 안에 도식 그리기. 그린 높이(아래 설명 포함)를 돌려줌
        public static int Draw(Graphics g, MapDef m, Rectangle box, Font labelFont, Font noteFont)
        {
            SmoothingMode oldSm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(22, 24, 32))) g.FillRectangle(bg, box);
            Rectangle inner = new Rectangle(box.X + 8, box.Y + 8, box.Width - 16, box.Height - 16);
            Converter<PointF, PointF> P = delegate(PointF p)
            {
                return new PointF(inner.X + p.X / 100f * inner.Width, inner.Y + p.Y / 100f * inner.Height);
            };
            float sx = inner.Width / 100f, sy = inner.Height / 100f;

            // 1) 지형
            foreach (MapCmd c in m.Cmds)
            {
                if (c.Kind != "area") continue;
                using (SolidBrush b = new SolidBrush(CArea))
                using (Pen pen = new Pen(CAreaLine, 1.5f))
                {
                    if (c.Sub == "poly" && c.Pts.Count >= 3)
                    {
                        PointF[] pts = c.Pts.ConvertAll(P).ToArray();
                        g.FillPolygon(b, pts);
                        g.DrawPolygon(pen, pts);
                    }
                    else if (c.Pts.Count >= 2)
                    {
                        PointF o = P(c.Pts[0]);
                        RectangleF r = new RectangleF(o.X, o.Y, c.Pts[1].X * sx, c.Pts[1].Y * sy);
                        if (c.Sub == "ellipse") { g.FillEllipse(b, r); g.DrawEllipse(pen, r.X, r.Y, r.Width, r.Height); }
                        else { g.FillRectangle(b, r); g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height); }
                    }
                }
            }
            // 2) 벽·경로
            foreach (MapCmd c in m.Cmds)
            {
                if (c.Pts.Count < 2) continue;
                if (c.Kind == "wall")
                {
                    using (Pen pen = new Pen(Color.FromArgb(170, CWall), 4f))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, c.Pts.ConvertAll(P).ToArray());
                    }
                }
                else if (c.Kind == "path")
                {
                    using (Pen pen = new Pen(CPath, 2.2f))
                    {
                        pen.DashStyle = DashStyle.Dash;
                        pen.LineJoin = LineJoin.Round;
                        pen.CustomEndCap = new AdjustableArrowCap(4.5f, 5f, true);
                        g.DrawLines(pen, c.Pts.ConvertAll(P).ToArray());
                    }
                }
            }
            // 3) 표시
            foreach (MapCmd c in m.Cmds)
            {
                if (c.Kind == "area" || c.Kind == "wall" || c.Kind == "path") continue;
                PointF p = P(c.Pts[0]);
                Color lc = CLabel;
                switch (c.Kind)
                {
                    case "start": Dot(g, p, 6, CStart, true); lc = CStart; if (c.Label.Length == 0) c.Label = "입구"; break;
                    case "boss": Dot(g, p, 7, CBoss, true); lc = Color.FromArgb(255, 140, 140); break;
                    case "exit":
                        using (SolidBrush b = new SolidBrush(CExit)) g.FillRectangle(b, p.X - 5, p.Y - 5, 10, 10);
                        using (Pen pen = new Pen(Color.White, 1)) g.DrawRectangle(pen, p.X - 5, p.Y - 5, 10, 10);
                        lc = Color.FromArgb(160, 195, 255);
                        break;
                    case "wp":
                        using (SolidBrush b = new SolidBrush(CWp))
                            g.FillPolygon(b, new[] { new PointF(p.X, p.Y - 6), new PointF(p.X + 5, p.Y), new PointF(p.X, p.Y + 6), new PointF(p.X - 5, p.Y) });
                        lc = CWp;
                        break;
                    case "poi": Dot(g, p, 4.5f, CPoi, false); lc = CPoi; break;
                    case "alt":
                        using (Pen pen = new Pen(CAlt, 1.6f)) { pen.DashStyle = DashStyle.Dot; g.DrawEllipse(pen, p.X - 7, p.Y - 7, 14, 14); }
                        lc = CAlt;
                        break;
                    case "star": Star(g, p, 7, CStar); lc = CStar; break;
                    default: continue;
                }
                if (c.Label.Length > 0) Label(g, c.Label, labelFont, p, box, lc);
            }
            // 방위
            TextRenderer.DrawText(g, "N↑", noteFont, new Point(box.Right - 26, box.Y + 3), Color.FromArgb(130, 135, 150));
            using (Pen pen = new Pen(Color.FromArgb(70, 75, 90))) g.DrawRectangle(pen, box.X, box.Y, box.Width - 1, box.Height - 1);
            g.SmoothingMode = oldSm;

            int h = box.Height;
            foreach (string n in m.Notes)
            {
                Size sz = TextRenderer.MeasureText(g, n, noteFont, new Size(box.Width, int.MaxValue), TextFormatFlags.WordBreak);
                TextRenderer.DrawText(g, n, noteFont, new Rectangle(box.X, box.Y + h + 2, box.Width, sz.Height), Color.FromArgb(150, 150, 160), TextFormatFlags.WordBreak);
                h += sz.Height + 2;
            }
            return h;
        }

        private static void Dot(Graphics g, PointF p, float r, Color c, bool ring)
        {
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, p.X - r, p.Y - r, r * 2, r * 2);
            if (ring) using (Pen pen = new Pen(Color.White, 1.2f)) g.DrawEllipse(pen, p.X - r, p.Y - r, r * 2, r * 2);
        }

        private static void Star(Graphics g, PointF c, float r, Color col)
        {
            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5;
                float rr = i % 2 == 0 ? r : r * 0.45f;
                pts[i] = new PointF(c.X + (float)(Math.Cos(a) * rr), c.Y + (float)(Math.Sin(a) * rr));
            }
            using (SolidBrush b = new SolidBrush(col)) g.FillPolygon(b, pts);
        }

        // 이름표: 기본은 오른쪽, 넘치면 왼쪽. 배경을 깔아 지형에 묻히지 않게
        private static void Label(Graphics g, string text, Font f, PointF p, Rectangle box, Color c)
        {
            Size sz = TextRenderer.MeasureText(g, text, f, Size.Empty, TextFormatFlags.NoPadding);
            int x = (int)p.X + 9, y = (int)p.Y - sz.Height / 2;
            if (x + sz.Width > box.Right - 2) x = (int)p.X - 9 - sz.Width;
            if (x < box.X + 2) x = box.X + 2;
            if (y < box.Y + 2) y = box.Y + 2;
            if (y + sz.Height > box.Bottom - 2) y = box.Bottom - 2 - sz.Height;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(170, 14, 15, 20))) g.FillRectangle(b, x - 2, y, sz.Width + 4, sz.Height);
            TextRenderer.DrawText(g, text, f, new Point(x, y), c, TextFormatFlags.NoPadding);
        }
    }
}
