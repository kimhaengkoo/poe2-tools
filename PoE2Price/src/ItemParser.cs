using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PoE2Price
{
    internal class ParsedMod
    {
        public string Line;              // 화면 표시용 문구
        public string Type = "explicit"; // explicit | implicit | rune | enchant | fractured | desecrated | crafted
        public StatMatcher Match;        // null이면 거래소 스탯과 매칭 실패
        public string[] TradeIds;
        public bool HasValue;
        public double Value;             // 거래소 기준 값(두 숫자면 평균, 감소 문구는 음수)
        public int OptionValue = int.MinValue;

        public string TypeLabel
        {
            get
            {
                switch (Type)
                {
                    case "implicit": return "고정";
                    case "rune": return "룬";
                    case "enchant": return "인챈트";
                    case "fractured": return "분열";
                    case "desecrated": return "훼손";
                    case "crafted": return "제작";
                    default: return "";
                }
            }
        }
    }

    internal class ParsedItem
    {
        public string Lang = "ko";
        public string ItemClass = "";
        public string Rarity = "";       // normal | magic | rare | unique | gem | currency | other
        public string RarityText = "";
        public string Name = "";         // 희귀/고유 이름
        public string BaseLine = "";     // 베이스 줄 원문
        public ItemDef Base;
        public ItemDef Unique;
        public int ItemLevel;
        public int GemLevel;
        public bool Corrupted;
        public bool Unidentified;
        public bool Mirrored;
        public List<ParsedMod> Mods = new List<ParsedMod>();
        public string Raw = "";

        public string Title
        {
            get
            {
                if (Name.Length > 0) return Name;
                return BaseLine;
            }
        }
    }

    internal static class ItemParser
    {
        private class Strings
        {
            public string ItemClass, Rarity, ItemLevel, GemLevel, Corrupted, Unidentified, Mirrored;
            public string Normal, Magic, Rare, UniqueR, Gem, Currency;
            public string[] ImplicitHdr, EnchantHdr, FracturedHdr, DesecratedHdr, RuneHdr;
        }

        private static readonly Strings KO = new Strings
        {
            ItemClass = "아이템 종류: ", Rarity = "아이템 희귀도: ", ItemLevel = "아이템 레벨: ", GemLevel = "레벨: ",
            Corrupted = "타락", Unidentified = "미확인", Mirrored = "복제",
            Normal = "일반", Magic = "마법", Rare = "희귀", UniqueR = "고유", Gem = "젬", Currency = "화폐",
            ImplicitHdr = new[] { "고정 속성" }, EnchantHdr = new[] { "향상", "인챈트" },
            FracturedHdr = new[] { "분열" }, DesecratedHdr = new[] { "훼손" }, RuneHdr = new[] { "룬" }
        };

        private static readonly Strings EN = new Strings
        {
            ItemClass = "Item Class: ", Rarity = "Rarity: ", ItemLevel = "Item Level: ", GemLevel = "Level: ",
            Corrupted = "Corrupted", Unidentified = "Unidentified", Mirrored = "Mirrored",
            Normal = "Normal", Magic = "Magic", Rare = "Rare", UniqueR = "Unique", Gem = "Gem", Currency = "Currency",
            ImplicitHdr = new[] { "Implicit" }, EnchantHdr = new[] { "Enchant", "Corruption" },
            FracturedHdr = new[] { "Fractured" }, DesecratedHdr = new[] { "Desecrated" }, RuneHdr = new[] { "Rune", "Augment" }
        };

        private static readonly string[][] Suffixes = new string[][]
        {
            new[] { " (implicit)", "implicit" },
            new[] { " (rune)", "rune" },
            new[] { " (augmented)", "" },
            new[] { " (enchant)", "enchant" },
            new[] { " (fractured)", "fractured" },
            new[] { " (desecrated)", "desecrated" },
            new[] { " (crafted)", "crafted" }
        };

        // 상세 복사(Ctrl+Alt+C)의 "+25(20-30)%" 범위 표기 제거
        private static readonly Regex RangeRx = new Regex(@"(?<=\d)\([+-]?\d+(?:\.\d+)?(?:-[+-]?\d+(?:\.\d+)?)?\)", RegexOptions.Compiled);
        private static readonly Regex NumRx = new Regex(@"(?<!\d|\))[+-]?\d+(?:\.\d+)?", RegexOptions.Compiled);
        private static readonly Regex LabelRx = new Regex(@"^[^:+\-\d]{1,40}: ", RegexOptions.Compiled);

        public static bool LooksLikeItem(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.StartsWith(KO.ItemClass) || text.StartsWith(KO.Rarity)
                || text.StartsWith(EN.ItemClass) || text.StartsWith(EN.Rarity);
        }

        public static ParsedItem Parse(string text)
        {
            ParsedItem it = new ParsedItem();
            it.Raw = text;
            bool ko = text.StartsWith(KO.ItemClass) || text.StartsWith(KO.Rarity);
            it.Lang = ko ? "ko" : "en";
            Strings S = ko ? KO : EN;
            LangData data = LangData.Get(it.Lang);

            List<List<string>> sections = new List<List<string>>();
            List<string> cur = new List<string>();
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd('\r', ' ');
                if (line.StartsWith("--------"))
                {
                    sections.Add(cur);
                    cur = new List<string>();
                    continue;
                }
                if (line.Length > 0) cur.Add(line);
            }
            if (cur.Count > 0) sections.Add(cur);
            if (sections.Count == 0) return it;

            // 1) 머리 구역: 종류, 희귀도, 이름, 베이스
            List<string> names = new List<string>();
            foreach (string line in sections[0])
            {
                if (line.StartsWith(S.ItemClass)) it.ItemClass = line.Substring(S.ItemClass.Length).Trim();
                else if (line.StartsWith(S.Rarity))
                {
                    it.RarityText = line.Substring(S.Rarity.Length).Trim();
                    it.Rarity = MapRarity(it.RarityText, S);
                }
                else names.Add(line);
            }
            if (names.Count > 0)
            {
                it.BaseLine = names[names.Count - 1];
                if ((it.Rarity == "rare" || it.Rarity == "unique") && names.Count >= 2) it.Name = names[0];
            }

            if (it.Rarity == "unique" && it.Name.Length > 0)
            {
                ItemDef u;
                if (data.UniquesByName.TryGetValue(it.Name, out u)) it.Unique = u;
            }
            it.Base = data.FindBaseIn(it.BaseLine);

            // 2) 나머지 구역: 아이템 레벨, 타락 등 + 속성 줄
            for (int si = 1; si < sections.Count; si++)
            {
                List<string> sec = sections[si];
                string blockType = null;
                List<ParsedMod> candidates = new List<ParsedMod>();
                foreach (string line0 in sec)
                {
                    string line = line0.Trim();
                    if (line.StartsWith(S.ItemLevel))
                    {
                        int.TryParse(DigitsOnly(line.Substring(S.ItemLevel.Length)), out it.ItemLevel);
                        continue;
                    }
                    if (it.Rarity == "gem" && line.StartsWith(S.GemLevel))
                    {
                        int.TryParse(DigitsOnly(line.Substring(S.GemLevel.Length)), out it.GemLevel);
                        continue;
                    }
                    if (line == S.Corrupted) { it.Corrupted = true; continue; }
                    if (line == S.Mirrored) { it.Mirrored = true; continue; }
                    if (line.StartsWith(S.Unidentified)) { it.Unidentified = true; continue; }

                    if (line.StartsWith("{"))
                    {
                        blockType = HeaderType(line, S);
                        continue;
                    }
                    if (line.StartsWith("(") || line.StartsWith("（")) continue; // 설명문

                    string type = blockType ?? "explicit";
                    bool hadSuffix = false;
                    bool isProperty = false;
                    foreach (string[] sfx in Suffixes)
                    {
                        if (line.EndsWith(sfx[0]))
                        {
                            line = line.Substring(0, line.Length - sfx[0].Length);
                            if (sfx[1].Length > 0) type = sfx[1];
                            else isProperty = true; // " (augmented)"는 속성 수치 줄
                            hadSuffix = true;
                            break;
                        }
                    }
                    if (isProperty) continue;
                    if (!hadSuffix && LabelRx.IsMatch(line)) continue; // "방어도: 120" 같은 속성 줄

                    ParsedMod m = new ParsedMod();
                    m.Line = RangeRx.Replace(line, "");
                    m.Type = type;
                    candidates.Add(m);
                }

                // 한 줄씩, 안 되면 다음 줄과 합쳐서 매칭 (EE2와 같은 방식)
                bool anyMatched = false;
                List<ParsedMod> result = new List<ParsedMod>();
                for (int i = 0; i < candidates.Count; i++)
                {
                    ParsedMod m = candidates[i];
                    if (TryMatch(m, m.Line, data))
                    {
                        anyMatched = true;
                        result.Add(m);
                        continue;
                    }
                    if (i + 1 < candidates.Count && candidates[i + 1].Type == m.Type)
                    {
                        string joined = m.Line + "\n" + candidates[i + 1].Line;
                        ParsedMod mj = new ParsedMod();
                        mj.Type = m.Type;
                        mj.Line = m.Line + " / " + candidates[i + 1].Line;
                        if (TryMatch(mj, joined, data))
                        {
                            anyMatched = true;
                            result.Add(mj);
                            i++;
                            continue;
                        }
                    }
                    result.Add(m); // 매칭 실패도 표시는 함(체크 불가)
                }
                if (anyMatched) it.Mods.AddRange(result);
            }
            return it;
        }

        private static string MapRarity(string t, Strings S)
        {
            if (t == S.Normal) return "normal";
            if (t == S.Magic) return "magic";
            if (t == S.Rare) return "rare";
            if (t == S.UniqueR) return "unique";
            if (t == S.Gem) return "gem";
            if (t == S.Currency) return "currency";
            return "other";
        }

        private static string HeaderType(string line, Strings S)
        {
            foreach (string k in S.FracturedHdr) if (line.Contains(k)) return "fractured";
            foreach (string k in S.DesecratedHdr) if (line.Contains(k)) return "desecrated";
            foreach (string k in S.ImplicitHdr) if (line.Contains(k)) return "implicit";
            foreach (string k in S.EnchantHdr) if (line.Contains(k)) return "enchant";
            foreach (string k in S.RuneHdr) if (line.Contains(k)) return "rune";
            return "explicit";
        }

        private static string DigitsOnly(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in s)
            {
                if (char.IsDigit(c)) sb.Append(c);
                else if (sb.Length > 0) break;
            }
            return sb.ToString();
        }

        // 숫자 → # 치환 조합을 만들어 데이터의 문구와 대조
        private static bool TryMatch(ParsedMod m, string text, LangData data)
        {
            MatchCollection mc = NumRx.Matches(text);
            int n = mc.Count;
            if (n > 4) return false;
            double[] nums = new double[n];
            for (int i = 0; i < n; i++)
                nums[i] = double.Parse(mc[i].Value, NumberStyles.Float, CultureInfo.InvariantCulture);

            // literal로 남길 숫자 집합: 많은 것 → 적은 것 순서 (EE2와 동일)
            List<int> masks = new List<int>();
            for (int mask = 0; mask < (1 << n); mask++) masks.Add(mask);
            masks.Sort(delegate(int a, int b)
            {
                int c = BitCount(b).CompareTo(BitCount(a));
                return c != 0 ? c : a.CompareTo(b);
            });

            foreach (int literalMask in masks)
            {
                StringBuilder sb = new StringBuilder();
                int last = 0;
                List<double> vals = new List<double>();
                for (int i = 0; i < n; i++)
                {
                    Match x = mc[i];
                    sb.Append(text, last, x.Index - last);
                    if ((literalMask & (1 << i)) != 0) sb.Append(x.Value);
                    else { sb.Append('#'); vals.Add(nums[i]); }
                    last = x.Index + x.Length;
                }
                sb.Append(text, last, text.Length - last);
                string key = sb.ToString();

                List<StatMatcher> bucket;
                if (!data.StatsByText.TryGetValue(key, out bucket)) continue;

                StatMatcher chosen = null;
                string[] ids = null;
                foreach (StatMatcher sm in bucket)
                {
                    ids = IdsFor(sm.Stat, m.Type);
                    if (ids != null) { chosen = sm; break; }
                }
                if (chosen == null) continue;

                m.Match = chosen;
                m.TradeIds = ids;
                m.OptionValue = chosen.OptionValue;
                if (vals.Count > 0)
                {
                    double sum = 0;
                    foreach (double v in vals) sum += v;
                    double val = sum / vals.Count;
                    if (chosen.Negate) val = -val;
                    m.HasValue = true;
                    m.Value = val;
                }
                return true;
            }
            return false;
        }

        private static string[] IdsFor(StatDef def, string type)
        {
            string[] ids;
            if (def.Ids.TryGetValue(type, out ids) && ids.Length > 0) return ids;
            if (type == "crafted" || type == "desecrated" || type == "fractured")
            {
                if (def.Ids.TryGetValue("explicit", out ids) && ids.Length > 0) return ids;
            }
            return null;
        }

        private static int BitCount(int v)
        {
            int c = 0;
            while (v != 0) { c += v & 1; v >>= 1; }
            return c;
        }
    }
}
