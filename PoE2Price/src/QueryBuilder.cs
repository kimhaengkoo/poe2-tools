using System;
using System.Collections.Generic;

namespace PoE2Price
{
    internal class ModFilter
    {
        public ParsedMod Mod;
        public bool Enabled;
        public bool HasMin, HasMax;
        public double Min, Max;
    }

    internal class QueryOptions
    {
        public string Status = "available";
        public List<ModFilter> Mods = new List<ModFilter>();
        public bool UseIlvl;
        public double Ilvl;
        public bool UseGemLevel;
        public double GemLevel;
        public bool MatchCorrupted;
    }

    // 파싱된 아이템 + 화면 선택값 → 거래소 search 요청 JSON(Dictionary)
    internal static class QueryBuilder
    {
        public static string SiteLang(string server)
        {
            return server == "ggg" ? "en" : "ko";
        }

        public static string SiteBaseName(ParsedItem item, string siteLang)
        {
            if (item.Base == null) return item.Lang == siteLang ? item.BaseLine : null;
            if (item.Lang == siteLang) return item.Base.Name;
            if (siteLang == "en") return item.Base.RefName;
            ItemDef d;
            if (LangData.Get(siteLang).BasesByRef.TryGetValue(item.Base.RefName, out d)) return d.Name;
            return null;
        }

        public static string SiteUniqueName(ParsedItem item, string siteLang)
        {
            if (item.Unique == null) return item.Lang == siteLang ? item.Name : null;
            if (item.Lang == siteLang) return item.Unique.Name;
            if (siteLang == "en") return item.Unique.RefName;
            ItemDef d;
            if (LangData.Get(siteLang).UniquesByRef.TryGetValue(item.Unique.RefName, out d)) return d.Name;
            return null;
        }

        public static Dictionary<string, object> Build(ParsedItem item, string server, QueryOptions o)
        {
            string siteLang = SiteLang(server);
            Dictionary<string, object> q = new Dictionary<string, object>();
            q["status"] = Obj("option", o.Status);

            string type = SiteBaseName(item, siteLang);
            if (!string.IsNullOrEmpty(type)) q["type"] = type;

            Dictionary<string, object> typeFilters = new Dictionary<string, object>();
            Dictionary<string, object> miscFilters = new Dictionary<string, object>();

            if (item.Rarity == "unique")
            {
                string name = SiteUniqueName(item, siteLang);
                if (!string.IsNullOrEmpty(name)) q["name"] = name;
                typeFilters["rarity"] = Obj("option", "unique");
            }
            else if (item.Rarity == "rare" || item.Rarity == "magic" || item.Rarity == "normal")
            {
                typeFilters["rarity"] = Obj("option", "nonunique");
            }

            List<object> andFilters = new List<object>();
            List<object> statGroups = new List<object>();
            foreach (ModFilter mf in o.Mods)
            {
                ParsedMod m = mf.Mod;
                if (!mf.Enabled || m.Match == null || m.TradeIds == null) continue;
                Dictionary<string, object> value = new Dictionary<string, object>();
                if (m.OptionValue != int.MinValue)
                {
                    value["option"] = m.OptionValue;
                }
                else
                {
                    bool hasMin = mf.HasMin, hasMax = mf.HasMax;
                    double min = mf.Min, max = mf.Max;
                    if (m.Match.Stat.Inverted)
                    {
                        // 거래소 값은 부호 반대: min/max 뒤집기
                        double tmin = -max, tmax = -min;
                        bool th = hasMax; hasMax = hasMin; hasMin = th;
                        min = tmin; max = tmax;
                    }
                    if (hasMin) value["min"] = min;
                    if (hasMax) value["max"] = max;
                }
                List<object> fl = new List<object>();
                foreach (string id in m.TradeIds)
                {
                    Dictionary<string, object> f = new Dictionary<string, object>();
                    f["id"] = id;
                    if (value.Count > 0) f["value"] = value;
                    f["disabled"] = false;
                    fl.Add(f);
                }
                if (fl.Count == 1) andFilters.Add(fl[0]);
                else
                {
                    // 같은 문구에 ID가 여럿(국지/전역 등)이면 하나라도 맞으면 되도록 count 그룹
                    Dictionary<string, object> g = new Dictionary<string, object>();
                    g["type"] = "count";
                    g["value"] = Obj("min", 1);
                    g["filters"] = fl;
                    statGroups.Add(g);
                }
            }
            List<object> stats = new List<object>();
            Dictionary<string, object> and = new Dictionary<string, object>();
            and["type"] = "and";
            and["filters"] = andFilters;
            stats.Add(and);
            stats.AddRange(statGroups);
            q["stats"] = stats;

            if (o.UseIlvl) miscFilters["ilvl"] = Obj("min", o.Ilvl);
            if (o.UseGemLevel) miscFilters["gem_level"] = Obj("min", o.GemLevel);
            if (o.MatchCorrupted) miscFilters["corrupted"] = Obj("option", item.Corrupted ? "true" : "false");

            Dictionary<string, object> filters = new Dictionary<string, object>();
            if (typeFilters.Count > 0) filters["type_filters"] = Obj("filters", typeFilters);
            if (miscFilters.Count > 0) filters["misc_filters"] = Obj("filters", miscFilters);
            q["filters"] = filters;

            Dictionary<string, object> root = new Dictionary<string, object>();
            root["query"] = q;
            root["sort"] = Obj("price", "asc");
            return root;
        }

        // 기본 선택값: 희귀/마법은 일반 옵션 체크 + 최솟값 = 내 수치의 MinPercent%
        public static ModFilter DefaultFilter(ParsedItem item, ParsedMod m, int minPercent)
        {
            ModFilter f = new ModFilter();
            f.Mod = m;
            if (m.Match == null) return f;
            bool autoCheck = item.Rarity == "rare" || item.Rarity == "magic";
            bool wanted = m.Type == "explicit" || m.Type == "fractured" || m.Type == "desecrated" || m.Type == "crafted";
            // "감소" 같은 불리한 옵션(높을수록 좋은 스탯인데 음수)은 기본 체크 안 함
            bool downside = m.HasValue && m.OptionValue == int.MinValue
                && ((m.Match.Stat.Better > 0 && m.Value < 0) || (m.Match.Stat.Better < 0 && m.Value > 0));
            f.Enabled = autoCheck && wanted && !downside;
            if (m.OptionValue != int.MinValue || !m.HasValue) return f;
            if (m.Match.Stat.Better < 0)
            {
                f.HasMax = true;
                f.Max = m.Value;
            }
            else
            {
                double p = minPercent / 100.0;
                double min = m.Value - Math.Abs(m.Value) * (1 - p);
                bool isInt = Math.Abs(m.Value - Math.Round(m.Value)) < 1e-9;
                f.HasMin = true;
                f.Min = isInt ? Math.Floor(min) : Math.Floor(min * 10) / 10.0;
            }
            return f;
        }

        private static Dictionary<string, object> Obj(string k, object v)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d[k] = v;
            return d;
        }
    }
}
