using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PoE2BuildGuide
{
    // 패시브 노드 이름·효과 한글화
    //  - 이름: 게임 데이터(data\ko\stats.ndjson)의 "Allocates #"(주요 노드), "Passives in Radius of # ..."(키스톤) 옵션 목록에서 노드 번호로 찾음
    //  - 효과: 거래소 옵션 문구 한글 데이터로 변환 (ModTranslator). 여러 줄로 나뉜 효과는 줄을 합쳐서도 찾아봄
    //  - 데이터에 없는 이름(전직 노드 등)은 영문 그대로
    internal static class TreeKo
    {
        private static Dictionary<int, string> names;
        private static Dictionary<string, string> extraNames;      // 보충: 영문 이름 → 한글
        private static Dictionary<string, string> extraStats;      // 보충: 영문 문구({0}) → 한글 문구
        private static readonly Regex NumRx = new Regex(@"\d+(?:\.\d+)?", RegexOptions.Compiled);
        private static readonly Dictionary<string, string[]> statCache = new Dictionary<string, string[]>();
        private static readonly object sync = new object();
        private static readonly Regex RadiusRx = new Regex(@"^반경\s*(.+?)\s*내 패시브", RegexOptions.Compiled);

        public static void Reset()
        {
            lock (sync)
            {
                names = null;
                extraNames = null;
                extraStats = null;
                statCache.Clear();
                byEn.Clear();
            }
        }

        private static void Init()
        {
            if (names != null) return;
            Dictionary<int, string> d = new Dictionary<int, string>();
            try
            {
                string path = Path.Combine(Path.Combine(Path.Combine(Settings.BaseDir, "data"), "ko"), "stats.ndjson");
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                foreach (string line in File.ReadLines(path, Encoding.UTF8))
                {
                    bool alloc = line.StartsWith("{\"ref\": \"Allocates #\"") || line.StartsWith("{\"ref\":\"Allocates #\"");
                    bool radius = line.Contains("\"Passives in Radius of # can be Allocated");
                    if (!alloc && !radius) continue;
                    Dictionary<string, object> o = js.DeserializeObject(line) as Dictionary<string, object>;
                    if (o == null) continue;
                    foreach (object mo in J.Arr(J.Get(o, "matchers")))
                    {
                        Dictionary<string, object> m = mo as Dictionary<string, object>;
                        if (m == null || !m.ContainsKey("value")) continue;
                        int id = J.Int(m, "value", -1);
                        string s = (J.Str(m, "string") ?? "").Trim();
                        if (id < 0 || s.Length == 0) continue;
                        string name = null;
                        if (alloc)
                        {
                            // "할당 공허" → "공허"
                            name = s.StartsWith("할당 ") ? s.Substring(3).Trim() : s;
                        }
                        else
                        {
                            Match x = RadiusRx.Match(s);
                            if (x.Success) name = x.Groups[1].Value.Trim();
                        }
                        if (!string.IsNullOrEmpty(name) && !d.ContainsKey(id)) d[id] = name;
                    }
                }
            }
            catch { }
            names = d;

            // 보충 데이터 (data\tree\ko_extra.tsv)
            extraNames = new Dictionary<string, string>(StringComparer.Ordinal);
            extraStats = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                string ep = Path.Combine(Path.Combine(Path.Combine(Settings.BaseDir, "data"), "tree"), "ko_extra.tsv");
                if (File.Exists(ep))
                {
                    foreach (string line in File.ReadAllLines(ep, Encoding.UTF8))
                    {
                        if (line.Length == 0 || line[0] == '#') continue;
                        string[] p = line.Split('\t');
                        if (p.Length < 3) continue;
                        if (p[0] == "N" && p[2].Trim().Length > 0) extraNames[p[1].Trim()] = p[2].Trim();
                        else if (p[0] == "S") extraStats[p[1].Trim()] = p[2].Trim();
                    }
                }
            }
            catch { }
        }

        // 보충 데이터로 한 줄 변환. 빈 번역이면 ""(표시 안 함), 없으면 null
        private static string ExtraStat(string line)
        {
            List<string> nums = new List<string>();
            string key = NumRx.Replace(line.Trim(), delegate(Match m) { nums.Add(m.Value); return "{" + (nums.Count - 1) + "}"; });
            string ko;
            if (!extraStats.TryGetValue(key, out ko)) return null;
            for (int i = 0; i < nums.Count; i++) ko = ko.Replace("{" + i + "}", nums[i]);
            return ko;
        }

        // 한글 이름: 공식 데이터 → 보충 데이터(영문 이름으로) → 없으면 null
        public static string Name(int id, string en)
        {
            lock (sync)
            {
                Init();
                string s;
                if (names.TryGetValue(id, out s)) return s;
                if (!string.IsNullOrEmpty(en) && extraNames.TryGetValue(en.Trim(), out s)) return s;
                return null;
            }
        }

        // 한글 이름, 없으면 영문
        public static string NameOr(int id, string en)
        {
            return Name(id, en) ?? en ?? "";
        }

        // " / " 로 이어진 영문 효과 → 한글 줄 목록 (모르는 줄은 영문 그대로)
        public static string[] Stats(string joined)
        {
            if (string.IsNullOrEmpty(joined)) return new string[0];
            lock (sync)
            {
                string[] cached;
                if (statCache.TryGetValue(joined, out cached)) return cached;
            }
            string[] lines = joined.Split(new[] { " / " }, StringSplitOptions.None);
            List<string> outp = new List<string>();
            int i = 0;
            while (i < lines.Length)
            {
                bool done = false;
                // 게임 문구는 한 효과가 여러 줄인 경우가 있어 3줄 → 1줄 순으로 합쳐 봄
                for (int span = Math.Min(3, lines.Length - i); span >= 1 && !done; span--)
                {
                    string text = string.Join("\n", lines, i, span);
                    string ko;
                    if (ModTranslator.TryKorean(text, out ko))
                    {
                        outp.Add(ko);
                        i += span;
                        done = true;
                    }
                }
                if (!done)
                {
                    string ex;
                    lock (sync) { Init(); ex = ExtraStat(lines[i]); }
                    if (ex == null) outp.Add(lines[i]);
                    else if (ex.Length > 0) outp.Add(ex);
                    i++;
                }
            }
            string[] res = outp.ToArray();
            lock (sync) statCache[joined] = res;
            return res;
        }

        public static bool HasHangul(string s)
        {
            if (s == null) return false;
            foreach (char c in s) if (c >= 0xAC00 && c <= 0xD7A3) return true;
            return false;
        }

        // 영문 이름 → 한글 (주요 노드·키스톤·전직 노드 이름이 트리에서 하나뿐일 때). 없으면 null
        private static readonly Dictionary<string, Dictionary<string, int>> byEn = new Dictionary<string, Dictionary<string, int>>();
        public static string NameFromEnglish(string en, string version)
        {
            if (string.IsNullOrEmpty(en) || HasHangul(en)) return null;
            if (string.IsNullOrEmpty(version)) version = "0_5";
            Dictionary<string, int> map;
            lock (sync)
            {
                if (!byEn.TryGetValue(version, out map))
                {
                    map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    HashSet<string> dup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    try
                    {
                        foreach (KeyValuePair<int, TreeNode> kv in TreeData.Get(version, null))
                        {
                            string nm = kv.Value.Name;
                            if (string.IsNullOrEmpty(nm) || dup.Contains(nm)) continue;
                            if (map.ContainsKey(nm)) { map.Remove(nm); dup.Add(nm); continue; }
                            map[nm] = kv.Key;
                        }
                    }
                    catch { }
                    byEn[version] = map;
                }
            }
            int id;
            if (map.TryGetValue(en.Trim(), out id)) return Name(id, en);
            lock (sync)
            {
                Init();
                string s;
                return extraNames.TryGetValue(en.Trim(), out s) ? s : null;
            }
        }

        // 화면 표시용: "한글 (English)" / 한글 이름이 없으면 영문 그대로
        public static string Label(string ko, string en)
        {
            if (string.IsNullOrEmpty(ko)) return en ?? "";
            if (string.IsNullOrEmpty(en) || en == ko) return ko;
            return ko + " (" + en + ")";
        }

        // 영문 효과면 한글로 (이미 한글이 섞여 있으면 그대로)
        public static string EffectText(string s)
        {
            if (string.IsNullOrEmpty(s) || HasHangul(s)) return s ?? "";
            return StatsText(s, " / ");
        }

        public static string StatsText(string joined, string sep)
        {
            return string.Join(sep, Stats(joined));
        }
    }
}
