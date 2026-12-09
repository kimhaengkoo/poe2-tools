using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PoE2BuildGuide
{
    internal class StatDef
    {
        public string Ref;
        public int Better = 1;           // 1: 높을수록 좋음, -1: 낮을수록 좋음
        public bool Option;              // 옵션형 스탯(값 대신 option 번호로 검색)
        public bool Inverted;            // 거래소에서는 부호가 반대인 스탯
        public Dictionary<string, string[]> Ids = new Dictionary<string, string[]>();
    }

    internal class StatMatcher
    {
        public StatDef Stat;
        public string Text;
        public bool Negate;              // "감소" 같은 반대 문구 → 값에 -1
        public int OptionValue = int.MinValue;
    }

    internal class ItemDef
    {
        public string Name;              // 데이터 언어 이름(ko면 한글)
        public string RefName;           // 영문 이름
        public string Namespace;         // ITEM | GEM | UNIQUE
        public string UniqueBaseRef;     // 고유 아이템의 영문 베이스
    }

    // Exiled Exchange 2 (MIT) 데이터(stats.ndjson, items.ndjson)를 읽어 문구 → 거래소 스탯 ID 매핑 구성
    internal class LangData
    {
        public string Lang;
        public Dictionary<string, List<StatMatcher>> StatsByText = new Dictionary<string, List<StatMatcher>>();
        public List<ItemDef> Bases = new List<ItemDef>();   // ITEM + GEM (긴 이름 순)
        public Dictionary<string, ItemDef> UniquesByName = new Dictionary<string, ItemDef>();
        public Dictionary<string, ItemDef> BasesByRef = new Dictionary<string, ItemDef>();
        public Dictionary<string, ItemDef> UniquesByRef = new Dictionary<string, ItemDef>();

        private static readonly Dictionary<string, LangData> cache = new Dictionary<string, LangData>();

        // 데이터 파일을 새로 받은 뒤 다시 읽도록 캐시 비우기
        public static void Reset()
        {
            lock (cache) cache.Clear();
        }

        public static LangData Get(string lang)
        {
            lock (cache)
            {
                LangData d;
                if (!cache.TryGetValue(lang, out d))
                {
                    d = new LangData();
                    d.Lang = lang;
                    d.Load(Path.Combine(Path.Combine(Settings.BaseDir, "data"), lang));
                    cache[lang] = d;
                }
                return d;
            }
        }

        private void Load(string dir)
        {
            string statsPath = Path.Combine(dir, "stats.ndjson");
            string itemsPath = Path.Combine(dir, "items.ndjson");
            if (!File.Exists(statsPath) || !File.Exists(itemsPath))
                throw new FileNotFoundException("데이터 파일이 없습니다: " + dir);

            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;

            foreach (string line in File.ReadLines(statsPath, Encoding.UTF8))
            {
                if (line.Trim().Length == 0) continue;
                Dictionary<string, object> o = js.DeserializeObject(line) as Dictionary<string, object>;
                if (o == null) continue;
                StatDef def = new StatDef();
                def.Ref = J.Str(o, "ref");
                def.Better = J.Int(o, "better", 1);
                Dictionary<string, object> trade = J.Obj(o, "trade");
                if (trade != null)
                {
                    def.Option = J.Bool(trade, "option");
                    def.Inverted = J.Bool(trade, "inverted");
                    Dictionary<string, object> ids = J.Obj(trade, "ids");
                    if (ids != null)
                    {
                        foreach (KeyValuePair<string, object> kv in ids)
                        {
                            List<string> list = new List<string>();
                            foreach (object id in J.Arr(kv.Value)) list.Add(Convert.ToString(id));
                            def.Ids[kv.Key] = list.ToArray();
                        }
                    }
                }
                foreach (object mo in J.Arr(J.Get(o, "matchers")))
                {
                    Dictionary<string, object> m = mo as Dictionary<string, object>;
                    if (m == null) continue;
                    StatMatcher sm = new StatMatcher();
                    sm.Stat = def;
                    sm.Text = J.Str(m, "string");
                    sm.Negate = J.Bool(m, "negate");
                    if (m.ContainsKey("value") && def.Option) sm.OptionValue = J.Int(m, "value", int.MinValue);
                    if (string.IsNullOrEmpty(sm.Text)) continue;
                    List<StatMatcher> bucket;
                    if (!StatsByText.TryGetValue(sm.Text, out bucket))
                    {
                        bucket = new List<StatMatcher>();
                        StatsByText[sm.Text] = bucket;
                    }
                    bucket.Add(sm);
                }
            }

            foreach (string line in File.ReadLines(itemsPath, Encoding.UTF8))
            {
                if (line.Trim().Length == 0) continue;
                Dictionary<string, object> o = js.DeserializeObject(line) as Dictionary<string, object>;
                if (o == null) continue;
                ItemDef it = new ItemDef();
                it.Name = J.Str(o, "name");
                it.RefName = J.Str(o, "refName");
                it.Namespace = J.Str(o, "namespace");
                if (string.IsNullOrEmpty(it.Name)) continue;
                if (it.Namespace == "UNIQUE")
                {
                    Dictionary<string, object> u = J.Obj(o, "unique");
                    if (u != null) it.UniqueBaseRef = J.Str(u, "base");
                    if (!UniquesByName.ContainsKey(it.Name)) UniquesByName[it.Name] = it;
                    if (it.RefName != null && !UniquesByRef.ContainsKey(it.RefName)) UniquesByRef[it.RefName] = it;
                }
                else
                {
                    Bases.Add(it);
                    if (it.RefName != null && !BasesByRef.ContainsKey(it.RefName)) BasesByRef[it.RefName] = it;
                }
            }
            Bases.Sort(delegate(ItemDef a, ItemDef b) { return b.Name.Length.CompareTo(a.Name.Length); });
        }

        // 이름 줄에 포함된 가장 긴 베이스 이름 (마법 아이템 "날카로운 사파이어 반지 의 섬광" → "사파이어 반지")
        public ItemDef FindBaseIn(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            foreach (ItemDef b in Bases)
            {
                if (text == b.Name) return b;
            }
            foreach (ItemDef b in Bases)
            {
                if (b.Name.Length >= 2 && text.Contains(b.Name)) return b;
            }
            return null;
        }
    }

    // JavaScriptSerializer 결과(Dictionary/object[]) 접근 도우미
    internal static class J
    {
        public static object Get(Dictionary<string, object> o, string key)
        {
            object v;
            if (o != null && o.TryGetValue(key, out v)) return v;
            return null;
        }

        public static string Str(Dictionary<string, object> o, string key)
        {
            object v = Get(o, key);
            return v == null ? null : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        public static int Int(Dictionary<string, object> o, string key, int def)
        {
            object v = Get(o, key);
            if (v == null) return def;
            try { return Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return def; }
        }

        public static double Dbl(Dictionary<string, object> o, string key, double def)
        {
            object v = Get(o, key);
            if (v == null) return def;
            try { return Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return def; }
        }

        public static bool Bool(Dictionary<string, object> o, string key)
        {
            object v = Get(o, key);
            return v is bool && (bool)v;
        }

        public static Dictionary<string, object> Obj(Dictionary<string, object> o, string key)
        {
            return Get(o, key) as Dictionary<string, object>;
        }

        public static IEnumerable Arr(object v)
        {
            IEnumerable e = v as IEnumerable;
            if (e == null || v is string) return new object[0];
            return e;
        }
    }
}
