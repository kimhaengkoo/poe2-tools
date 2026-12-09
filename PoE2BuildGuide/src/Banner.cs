using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace PoE2BuildGuide
{
    // 창 맨 위 배너 (링크가드 앱과 같은 원격 설정 파일 ads.json 사용)
    //   { "enabled": true,
    //     "slots": { "pc1": {...}, "pc2": {...}, "home": {...}, "result": {...} } }
    //   칸: type(image/text), image(그림 주소), title, text, link(누르면 열 주소), advertiser,
    //       start/end(yyyy-MM-dd, 이 기간만), enabled(false면 숨김)
    // PC 칸은 pc1, pc2를 먼저 쓰고, 없으면 링크가드의 home, result를 그대로 씀 (같은 배너는 한 번만, 화면에서는 창 너비만큼 되풀이해 채움)
    internal class BannerItem
    {
        public string Type = "image", ImageUrl = "", Title = "", Text = "", Link = "", Advertiser = "";
        public Image Image;
    }

    internal static class Banners
    {
        public const string DefaultUrl = "https://gist.githubusercontent.com/kimhaengkoo/eb8cb9ad6e6c1d02e9bc97080908b61e/raw/ads.json";
        private static readonly string[] PcSlots = { "pc1", "pc2" };
        private static readonly string[] AppSlots = { "home", "result" };

        private static string Dir { get { return Path.Combine(Path.Combine(Settings.BaseDir, "data"), "banner"); } }

        // 설정 파일 받기 → 칸 고르기 → 그림 받기. 인터넷이 안 되면 지난번에 받아 둔 것 사용
        public static List<BannerItem> Load(Settings settings)
        {
            List<BannerItem> list = new List<BannerItem>();
            if (!settings.ShowBanner) return list;
            string url = string.IsNullOrEmpty(settings.BannerUrl) ? DefaultUrl : settings.BannerUrl;
            string json = null, cache = Path.Combine(Dir, "ads.json");
            try
            {
                json = Get(url + (url.Contains("?") ? "&" : "?") + "t=" + DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute);
                Directory.CreateDirectory(Dir);
                File.WriteAllText(cache, json, new UTF8Encoding(false));
            }
            catch
            {
                try { if (File.Exists(cache)) json = File.ReadAllText(cache, Encoding.UTF8); } catch { }
            }
            if (string.IsNullOrEmpty(json)) return list;

            Dictionary<string, object> root;
            try { root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>; }
            catch { return list; }
            if (root == null) return list;
            object en;
            if (root.TryGetValue("enabled", out en) && en is bool && !(bool)en) return list;
            Dictionary<string, object> slots = J.Obj(root, "slots");
            if (slots == null) return list;

            bool anyPc = false;
            foreach (string k in PcSlots) if (slots.ContainsKey(k)) anyPc = true;
            HashSet<string> seen = new HashSet<string>();
            foreach (string k in anyPc ? PcSlots : AppSlots)
            {
                BannerItem b = Parse(J.Obj(slots, k));
                if (b == null) continue;
                if (!seen.Add(b.ImageUrl + "|" + b.Link + "|" + b.Title + "|" + b.Text)) continue;
                if (b.Type == "image")
                {
                    b.Image = LoadImage(b.ImageUrl);
                    if (b.Image == null)
                    {
                        if (b.Title.Length == 0 && b.Text.Length == 0) continue; // 그림을 못 받으면 글로 대신, 글도 없으면 빼기
                        b.Type = "text";
                    }
                }
                list.Add(b);
                if (list.Count >= 2) break;
            }
            return list;
        }

        private static BannerItem Parse(Dictionary<string, object> s)
        {
            if (s == null) return null;
            object en;
            if (s.TryGetValue("enabled", out en) && en is bool && !(bool)en) return null;
            DateTime today = DateTime.Today, d;
            string start = J.Str(s, "start"), end = J.Str(s, "end");
            if (!string.IsNullOrEmpty(start) && DateTime.TryParse(start, out d) && today < d.Date) return null;
            if (!string.IsNullOrEmpty(end) && DateTime.TryParse(end, out d) && today > d.Date) return null;
            BannerItem b = new BannerItem();
            b.Type = (J.Str(s, "type") ?? "image").ToLowerInvariant();
            b.ImageUrl = J.Str(s, "image") ?? "";
            b.Title = J.Str(s, "title") ?? "";
            b.Text = J.Str(s, "text") ?? "";
            b.Link = J.Str(s, "link") ?? "";
            b.Advertiser = J.Str(s, "advertiser") ?? "";
            if (b.Type == "image" && b.ImageUrl.Length == 0) b.Type = "text";
            if (b.Type == "text" && b.Title.Length == 0 && b.Text.Length == 0) return null;
            return b;
        }

        // 그림은 주소별로 data\banner 에 저장해 두고, 새로 받기 실패하면 저장본 사용
        private static Image LoadImage(string url)
        {
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;
            string file = Path.Combine(Dir, "img_" + Md5(url) + ".bin");
            try
            {
                byte[] data = GetBytes(url);
                if (data.Length > 0 && data.Length < 5 * 1024 * 1024)
                {
                    Directory.CreateDirectory(Dir);
                    File.WriteAllBytes(file, data);
                }
            }
            catch { }
            try
            {
                if (!File.Exists(file)) return null;
                using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(file)))
                using (Image img = Image.FromStream(ms))
                    return new Bitmap(img); // 파일·스트림과 분리
            }
            catch { return null; }
        }

        private static string Md5(string text)
        {
            using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(text));
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static string Get(string url)
        {
            return Encoding.UTF8.GetString(GetBytes(url));
        }

        private static byte[] GetBytes(string url)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "PoE2BuildGuide/1.0";
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        public static bool IsSafeLink(string link)
        {
            Uri u;
            return Uri.TryCreate(link, UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);
        }
    }
}
