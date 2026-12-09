using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace PoE2BuildGuide
{
    // 거래소에 올라온 가격 그대로 (화폐 환산 안 함)
    internal class Price
    {
        public double Amount;
        public string Currency;

        public Price(double amount, string currency)
        {
            Amount = amount;
            Currency = currency ?? "";
        }

        public static string Num(double v)
        {
            return v.ToString("0.##", CultureInfo.InvariantCulture);
        }

        public override string ToString()
        {
            return Num(Amount) + " " + PoE2BuildGuide.Currency.Label(Currency);
        }
    }

    internal class PriceResult
    {
        public Price Min;                // 가장 싼 매물
        public Price Typical;            // 시세 = 싼 매물 5개 중 가운데 매물 (거래소 가격순 기준)
        public List<Price> Cheapest = new List<Price>(); // 싼 매물 가격 (최대 10개, 가격순)
        public int Total;                // 거래소 전체 매물 수
        public string Error;
        public DateTime At;
        public string QueryId;

        public bool Ok { get { return Error == null && Typical != null; } }
    }

    // 고유 아이템 시세 조회 (거래소 search → fetch). 결과는 CacheMinutes 동안 재사용
    internal class PriceService
    {
        private readonly Settings settings;
        private readonly TradeApi api;
        private readonly Dictionary<string, PriceResult> cache = new Dictionary<string, PriceResult>();

        public PriceService(Settings s, TradeApi api)
        {
            settings = s;
            this.api = api;
        }

        public void ClearCache()
        {
            lock (cache) cache.Clear();
        }

        public PriceResult Cached(string refName)
        {
            lock (cache)
            {
                PriceResult r;
                return cache.TryGetValue(refName, out r) ? r : null;
            }
        }

        private bool Fresh(DateTime at)
        {
            return (DateTime.Now - at).TotalMinutes < settings.CacheMinutes;
        }

        // 요청 제한에 걸려 있으면 최대 90초까지 기다림(남은 초를 status로 알림)
        private async Task WaitForLimit(Action<string> status)
        {
            int w = api.SearchWaitSeconds;
            if (w <= 0) return;
            if (w > 90) throw new TradeException("거래소 요청 제한: " + w + "초 후 다시 시도하세요");
            while ((w = api.SearchWaitSeconds) > 0)
            {
                status("거래소 요청 제한 대기 중... " + w + "초");
                await Task.Delay(1000);
            }
        }

        private string SiteLang { get { return settings.Server == "ggg" ? "en" : "ko"; } }

        // 고유 아이템 이름/베이스를 거래소 언어로
        public void SiteNames(string uniqueRef, out string name, out string type)
        {
            name = uniqueRef;
            type = null;
            string baseRef = null;
            try
            {
                LangData en = LangData.Get("en");
                ItemDef u;
                if (en.UniquesByRef.TryGetValue(uniqueRef, out u)) baseRef = u.UniqueBaseRef;
                if (SiteLang == "en")
                {
                    type = baseRef;
                    return;
                }
                LangData ko = LangData.Get("ko");
                ItemDef ku, kb;
                if (ko.UniquesByRef.TryGetValue(uniqueRef, out ku)) name = ku.Name;
                if (baseRef != null && ko.BasesByRef.TryGetValue(baseRef, out kb)) type = kb.Name;
            }
            catch { }
        }

        public Dictionary<string, object> UniqueQuery(string uniqueRef)
        {
            string name, type;
            SiteNames(uniqueRef, out name, out type);
            Dictionary<string, object> q = new Dictionary<string, object>();
            q["status"] = Obj("option", settings.Status);
            q["name"] = name;
            if (!string.IsNullOrEmpty(type)) q["type"] = type;
            q["filters"] = Obj("type_filters", Obj("filters", Obj("rarity", Obj("option", "unique"))));
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["query"] = q;
            root["sort"] = Obj("price", "asc");
            return root;
        }

        public async Task<PriceResult> PriceUnique(string league, string uniqueRef, bool force, Action<string> status)
        {
            PriceResult cached = Cached(uniqueRef);
            if (!force && cached != null && cached.Ok && Fresh(cached.At)) return cached;

            PriceResult r = new PriceResult();
            r.At = DateTime.Now;
            try
            {
                await WaitForLimit(status);
                status(Names.Ko(uniqueRef) + " 검색 중...");
                Dictionary<string, object> query = UniqueQuery(uniqueRef);
                SearchResult sr = await Task.Run(() => api.Search(league, query));
                r.Total = sr.Total;
                r.QueryId = sr.Id;
                if (sr.Result.Count == 0)
                {
                    r.Error = "매물 없음";
                }
                else
                {
                    await Task.Delay(400);
                    await WaitForLimit(status);
                    List<string> ids = sr.Result.GetRange(0, Math.Min(10, sr.Result.Count));
                    List<TradeListing> listings = await Task.Run(() => api.Fetch(sr.Id, ids));
                    // 거래소가 이미 가격 낮은 순으로 줌 → 순서 그대로 사용
                    foreach (TradeListing t in listings)
                        if (t.Amount > 0) r.Cheapest.Add(new Price(t.Amount, t.Currency));
                    if (r.Cheapest.Count == 0) r.Error = "가격이 적힌 매물 없음";
                    else
                    {
                        r.Min = r.Cheapest[0];
                        int k = Math.Min(5, r.Cheapest.Count);
                        r.Typical = r.Cheapest[(k - 1) / 2];
                    }
                }
            }
            catch (Exception ex)
            {
                r.Error = ex.Message;
            }
            lock (cache) cache[uniqueRef] = r;
            return r;
        }

        private static Dictionary<string, object> Obj(string k, object v)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d[k] = v;
            return d;
        }
    }
}
