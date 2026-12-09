using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace PoE2BuildGuide
{
    internal class TradeListing
    {
        public double Amount;
        public string Currency = "";
        public string Account = "";
        public string Character = "";
        public DateTime Indexed;
        public bool Afk;
    }

    internal class SearchResult
    {
        public string Id;
        public List<string> Result = new List<string>();
        public int Total;
    }

    internal class TradeException : Exception
    {
        public TradeException(string msg) : base(msg) { }
    }

    // PoE2 거래소 API (search → fetch). 카카오/GGG 동일 형식, 호스트만 다름
    internal class TradeApi
    {
        private readonly Settings settings;
        private readonly JavaScriptSerializer js = new JavaScriptSerializer();
        private DateTime searchBlockedUntil = DateTime.MinValue;
        private DateTime fetchBlockedUntil = DateTime.MinValue;
        private bool searchWithoutRealm;

        public TradeApi(Settings s)
        {
            settings = s;
            js.MaxJsonLength = int.MaxValue;
        }

        public string Host { get { return settings.Host; } }

        private class HttpResult
        {
            public int Status;
            public string Body = "";
            public WebHeaderCollection Headers;
        }

        private HttpResult Request(string method, string url, string body, string referer)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            if (referer != null) req.Referer = referer;
            req.UserAgent = settings.UserAgent;
            req.Accept = "application/json";
            req.Timeout = settings.TimeoutSec * 1000;
            req.ReadWriteTimeout = settings.TimeoutSec * 1000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Headers["Accept-Language"] = settings.Server == "ggg" ? "en-US,en;q=0.9" : "ko-KR,ko;q=0.9";
            if (!string.IsNullOrEmpty(settings.Cookie)) req.Headers["Cookie"] = settings.Cookie;
            HttpResult r = new HttpResult();
            HttpWebResponse resp = null;
            try
            {
                if (body != null)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(body);
                    req.ContentType = "application/json";
                    req.ContentLength = bytes.Length;
                    using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                }
                resp = (HttpWebResponse)req.GetResponse();
            }
            catch (WebException ex)
            {
                resp = ex.Response as HttpWebResponse;
                if (resp == null)
                {
                    if (ex.Status == WebExceptionStatus.Timeout) throw new TradeException("거래소 응답 시간 초과 (" + settings.TimeoutSec + "초)");
                    throw new TradeException("거래소 연결 실패: " + ex.Message);
                }
            }
            using (resp)
            {
                r.Status = (int)resp.StatusCode;
                r.Headers = resp.Headers;
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    r.Body = sr.ReadToEnd();
            }
            return r;
        }

        // X-Rate-Limit-Ip: "max:period:penalty,...", X-Rate-Limit-Ip-State: "current:period:activePenalty,..."
        private static DateTime BlockedUntilFrom(WebHeaderCollection h)
        {
            DateTime until = DateTime.MinValue;
            if (h == null) return until;
            string rules = h["X-Rate-Limit-Rules"];
            if (string.IsNullOrEmpty(rules)) return until;
            foreach (string rule0 in rules.Split(','))
            {
                string rule = rule0.Trim();
                string lim = h["X-Rate-Limit-" + rule];
                string st = h["X-Rate-Limit-" + rule + "-State"];
                if (lim == null || st == null) continue;
                string[] la = lim.Split(',');
                string[] sa = st.Split(',');
                for (int i = 0; i < la.Length && i < sa.Length; i++)
                {
                    string[] l = la[i].Split(':');
                    string[] s = sa[i].Split(':');
                    if (l.Length < 2 || s.Length < 3) continue;
                    int max, period, cur, penalty;
                    int.TryParse(l[0], out max);
                    int.TryParse(l[1], out period);
                    int.TryParse(s[0], out cur);
                    int.TryParse(s[2], out penalty);
                    DateTime t = DateTime.MinValue;
                    if (penalty > 0) t = DateTime.Now.AddSeconds(penalty);
                    else if (max > 0 && cur >= max) t = DateTime.Now.AddSeconds(period);
                    if (t > until) until = t;
                }
            }
            return until;
        }

        private void CheckBlocked(DateTime until)
        {
            if (until > DateTime.Now)
            {
                int sec = (int)Math.Ceiling((until - DateTime.Now).TotalSeconds);
                throw new TradeException("거래소 요청 제한: " + sec + "초 후 다시 시도하세요");
            }
        }

        private Dictionary<string, object> ParseJson(HttpResult r, ref DateTime blockedUntil)
        {
            DateTime b = BlockedUntilFrom(r.Headers);
            if (b > blockedUntil) blockedUntil = b;
            if (r.Status == 429)
            {
                int retry = 60;
                if (r.Headers != null && r.Headers["Retry-After"] != null) int.TryParse(r.Headers["Retry-After"], out retry);
                DateTime t = DateTime.Now.AddSeconds(retry);
                if (t > blockedUntil) blockedUntil = t;
                throw new TradeException("거래소 요청 제한(429): " + retry + "초 후 다시 시도하세요");
            }
            Dictionary<string, object> o = null;
            try { o = js.DeserializeObject(r.Body) as Dictionary<string, object>; }
            catch { }
            if (o == null)
            {
                string head = r.Body.Length > 120 ? r.Body.Substring(0, 120) : r.Body;
                if (r.Status == 403) throw new TradeException("거래소가 요청을 거부했습니다(403). 로그인(Cookie 설정)이 필요할 수 있습니다.");
                throw new TradeException("거래소 응답 오류 (HTTP " + r.Status + "): " + head);
            }
            Dictionary<string, object> err = J.Obj(o, "error");
            if (err != null)
            {
                string msg = J.Str(err, "message") ?? "알 수 없는 오류";
                if (r.Status == 401 || r.Status == 403) msg += " (로그인이 필요하면 settings.ini의 Cookie를 설정하세요)";
                throw new TradeException("거래소 오류: " + msg);
            }
            return o;
        }

        public List<KeyValuePair<string, string>> Leagues()
        {
            DateTime dummy = DateTime.MinValue;
            HttpResult r = Request("GET", "https://" + Host + "/api/trade2/data/leagues", null, null);
            Dictionary<string, object> o = ParseJson(r, ref dummy);
            List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
            foreach (object e in J.Arr(J.Get(o, "result")))
            {
                Dictionary<string, object> l = e as Dictionary<string, object>;
                if (l == null) continue;
                string realm = J.Str(l, "realm");
                if (realm != null && realm != "poe2") continue;
                string id = J.Str(l, "id");
                string text = J.Str(l, "text") ?? id;
                if (!string.IsNullOrEmpty(id)) list.Add(new KeyValuePair<string, string>(id, text));
            }
            return list;
        }

        public SearchResult Search(string league, Dictionary<string, object> query)
        {
            CheckBlocked(searchBlockedUntil);
            string body = js.Serialize(query);
            string lg = Uri.EscapeDataString(league);
            string referer = "https://" + Host + "/trade2/search/poe2/" + lg;
            HttpResult r = null;
            if (!searchWithoutRealm)
            {
                r = Request("POST", "https://" + Host + "/api/trade2/search/poe2/" + lg, body, referer);
                if (r.Status == 404) searchWithoutRealm = true;
            }
            if (searchWithoutRealm)
                r = Request("POST", "https://" + Host + "/api/trade2/search/" + lg, body, referer);

            Dictionary<string, object> o = ParseJson(r, ref searchBlockedUntil);
            SearchResult sr = new SearchResult();
            sr.Id = J.Str(o, "id");
            sr.Total = J.Int(o, "total", 0);
            foreach (object id in J.Arr(J.Get(o, "result"))) sr.Result.Add(Convert.ToString(id));
            return sr;
        }

        public List<TradeListing> Fetch(string queryId, List<string> ids)
        {
            List<TradeListing> list = new List<TradeListing>();
            if (ids.Count == 0) return list;
            CheckBlocked(fetchBlockedUntil);
            string url = "https://" + Host + "/api/trade2/fetch/" + string.Join(",", ids.ToArray())
                + "?query=" + Uri.EscapeDataString(queryId);
            HttpResult r = Request("GET", url, null, "https://" + Host + "/trade2/search/poe2");
            Dictionary<string, object> o = ParseJson(r, ref fetchBlockedUntil);
            return ParseListings(o);
        }

        public static List<TradeListing> ParseListings(Dictionary<string, object> o)
        {
            List<TradeListing> list = new List<TradeListing>();
            foreach (object e in J.Arr(J.Get(o, "result")))
            {
                Dictionary<string, object> res = e as Dictionary<string, object>;
                if (res == null) continue;
                Dictionary<string, object> listing = J.Obj(res, "listing");
                if (listing == null) continue;
                TradeListing t = new TradeListing();
                Dictionary<string, object> price = J.Obj(listing, "price");
                if (price != null)
                {
                    t.Amount = J.Dbl(price, "amount", 0);
                    t.Currency = J.Str(price, "currency") ?? "";
                }
                Dictionary<string, object> acc = J.Obj(listing, "account");
                if (acc != null)
                {
                    t.Account = J.Str(acc, "name") ?? "";
                    t.Character = J.Str(acc, "lastCharacterName") ?? "";
                    Dictionary<string, object> online = J.Obj(acc, "online");
                    t.Afk = online != null && J.Str(online, "status") == "afk";
                }
                DateTime.TryParse(J.Str(listing, "indexed"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t.Indexed);
                list.Add(t);
            }
            return list;
        }

        // 요청 제한으로 남은 대기 시간(초). 0이면 바로 요청 가능
        public int SearchWaitSeconds
        {
            get
            {
                DateTime until = searchBlockedUntil > fetchBlockedUntil ? searchBlockedUntil : fetchBlockedUntil;
                if (until <= DateTime.Now) return 0;
                return (int)Math.Ceiling((until - DateTime.Now).TotalSeconds);
            }
        }

        // 화폐 교환소: have 화폐로 want 화폐 1개를 사는 비율 목록 (have 개수 / want 개수), 싼 순서
        public List<double> ExchangeRatios(string league, string have, string want)
        {
            CheckBlocked(searchBlockedUntil);
            Dictionary<string, object> q = new Dictionary<string, object>();
            Dictionary<string, object> status = new Dictionary<string, object>();
            status["option"] = "online";
            q["status"] = status;
            q["have"] = new string[] { have };
            q["want"] = new string[] { want };
            Dictionary<string, object> sort = new Dictionary<string, object>();
            sort["have"] = "asc";
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["engine"] = "new";
            body["query"] = q;
            body["sort"] = sort;

            string lg = Uri.EscapeDataString(league);
            string referer = "https://" + Host + "/trade2/exchange/poe2/" + lg;
            string json = js.Serialize(body);
            HttpResult r = null;
            if (!searchWithoutRealm)
            {
                r = Request("POST", "https://" + Host + "/api/trade2/exchange/poe2/" + lg, json, referer);
                if (r.Status == 404) searchWithoutRealm = true;
            }
            if (searchWithoutRealm)
                r = Request("POST", "https://" + Host + "/api/trade2/exchange/" + lg, json, referer);
            Dictionary<string, object> o = ParseJson(r, ref searchBlockedUntil);
            return ParseExchange(o, have);
        }

        public static List<double> ParseExchange(Dictionary<string, object> o, string have)
        {
            List<double> ratios = new List<double>();
            Dictionary<string, object> result = J.Obj(o, "result");
            if (result == null) return ratios;
            foreach (KeyValuePair<string, object> kv in result)
            {
                Dictionary<string, object> res = kv.Value as Dictionary<string, object>;
                Dictionary<string, object> listing = J.Obj(res, "listing");
                foreach (object offerObj in J.Arr(J.Get(listing, "offers")))
                {
                    Dictionary<string, object> offer = offerObj as Dictionary<string, object>;
                    Dictionary<string, object> ex = J.Obj(offer, "exchange");
                    Dictionary<string, object> it = J.Obj(offer, "item");
                    if (ex == null || it == null) continue;
                    if (J.Str(ex, "currency") != have) continue;
                    double a = J.Dbl(ex, "amount", 0), b = J.Dbl(it, "amount", 0);
                    if (a > 0 && b > 0) ratios.Add(a / b);
                }
            }
            ratios.Sort();
            return ratios;
        }

        public string WebUrl(string league, string queryId)
        {
            return "https://" + Host + "/trade2/search/poe2/" + Uri.EscapeDataString(league) + "/" + queryId;
        }

        public string SerializeForUrl(Dictionary<string, object> query)
        {
            return js.Serialize(query);
        }
    }

    internal static class Currency
    {
        private static readonly Dictionary<string, string> ko = new Dictionary<string, string>
        {
            { "exalted", "엑잘" }, { "divine", "디바인" }, { "chaos", "카오스" }, { "alch", "연금술" },
            { "regal", "제왕" }, { "vaal", "바알" }, { "annul", "소멸" }, { "mirror", "거울" },
            { "aug", "증강" }, { "transmute", "변화" }, { "chance", "기회" }, { "wisdom", "지혜" },
            { "gcp", "보석세공" }, { "bauble", "유리구슬" }, { "artificers", "장인" },
            { "greater-exalted-orb", "상급 엑잘" }, { "perfect-exalted-orb", "완벽 엑잘" },
            { "greater-chaos-orb", "상급 카오스" }, { "perfect-chaos-orb", "완벽 카오스" },
            { "greater-regal-orb", "상급 제왕" }, { "perfect-regal-orb", "완벽 제왕" }
        };

        public static string Label(string id)
        {
            string v;
            if (id != null && ko.TryGetValue(id, out v)) return v;
            return id ?? "";
        }
    }
}
