using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;

namespace PoE2BuildGuide
{
    // Path of Building(PoE2) 코드/링크 → BuildGuide(json) 자동 생성
    internal static class PobImporter
    {
        // ---------------- 1) 입력 → PoB 코드 ----------------

        private static readonly Regex CodeRx = new Regex(@"^[A-Za-z0-9_\-+/=]{100,}$", RegexOptions.Compiled);
        private static readonly Regex CodeInHtmlRx = new Regex(@"[A-Za-z0-9_\-]{300,}={0,2}", RegexOptions.Compiled);

        // 코드 그대로면 그대로, 링크면 사이트에서 코드를 받아옴
        public static string ResolveCode(string input, Action<string> status)
        {
            string s = (input ?? "").Trim();
            if (s.Length == 0) throw new Exception("PoB 코드나 링크를 붙여넣으세요");
            if (!s.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                string code = Regex.Replace(s, @"\s+", "");
                if (!CodeRx.IsMatch(code)) throw new Exception("PoB 코드 형식이 아닙니다 (영문·숫자로 된 긴 문자열이어야 함)");
                return code;
            }
            if (s.IndexOf("maxroll.gg", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new Exception("maxroll 플래너 링크는 PoB 코드가 아니라서 가져올 수 없습니다. 페이지의 PoB 내보내기 코드를 복사하세요");

            List<string> urls = new List<string>();
            Match m = Regex.Match(s, @"pobb\.in/(?:pob/)?([A-Za-z0-9_\-]+)", RegexOptions.IgnoreCase);
            if (m.Success) urls.Add("https://pobb.in/pob/" + m.Groups[1].Value);
            m = Regex.Match(s, @"poe2?\.ninja/(?:poe2/)?pob/(?:raw/)?([A-Za-z0-9_\-]+)", RegexOptions.IgnoreCase);
            if (m.Success) urls.Add("https://poe.ninja/poe2/pob/raw/" + m.Groups[1].Value);
            urls.Add(s); // 그 밖의 사이트: 페이지 안에서 코드 찾기

            Exception last = null;
            foreach (string url in urls)
            {
                try
                {
                    if (status != null) status("링크에서 PoB 코드 받는 중...");
                    string body = HttpGet(url).Trim();
                    string compact = Regex.Replace(body, @"\s+", "");
                    if (CodeRx.IsMatch(compact)) { DecodeXml(compact); return compact; }
                    foreach (Match c in CodeInHtmlRx.Matches(body))
                    {
                        try { DecodeXml(c.Value); return c.Value; }
                        catch { }
                    }
                    last = new Exception("페이지에서 PoB 코드를 찾지 못함");
                }
                catch (Exception ex) { last = ex; }
            }
            throw new Exception("링크에서 코드를 받지 못했습니다 (" + (last != null ? last.Message : "") + "). 페이지에서 PoB 코드를 직접 복사해 붙여넣으세요");
        }

        private static string HttpGet(string url)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 20000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        // ---------------- 2) PoB 코드 → XML ----------------

        // base64(url-safe) → zlib 압축 해제
        public static string DecodeXml(string code)
        {
            string b64 = code.Trim().Replace('-', '+').Replace('_', '/');
            b64 = Regex.Replace(b64, @"\s+", "");
            int pad = b64.Length % 4;
            if (pad == 2) b64 += "==";
            else if (pad == 3) b64 += "=";
            byte[] data;
            try { data = System.Convert.FromBase64String(b64); }
            catch { throw new Exception("PoB 코드를 해석할 수 없습니다 (base64 오류)"); }
            if (data.Length < 3) throw new Exception("PoB 코드가 너무 짧습니다");
            try
            {
                using (MemoryStream ms = new MemoryStream(data, 2, data.Length - 2)) // zlib 헤더 2바이트 건너뜀
                using (DeflateStream ds = new DeflateStream(ms, CompressionMode.Decompress))
                using (StreamReader sr = new StreamReader(ds, Encoding.UTF8))
                {
                    string xml = sr.ReadToEnd();
                    if (xml.IndexOf("<PathOfBuilding", StringComparison.Ordinal) < 0) throw new Exception();
                    return xml;
                }
            }
            catch { throw new Exception("PoB 코드를 해석할 수 없습니다 (압축 해제 실패 또는 PoB 빌드가 아님)"); }
        }

        // ---------------- 3) XML → BuildGuide ----------------

        private static readonly Dictionary<string, string> SlotKo = new Dictionary<string, string>
        {
            { "Weapon 1", "무기 세트1 주무기" }, { "Weapon 2", "무기 세트1 보조" },
            { "Weapon 1 Swap", "무기 세트2 주무기" }, { "Weapon 2 Swap", "무기 세트2 보조" },
            { "Helmet", "헬멧" }, { "Body Armour", "몸통" }, { "Gloves", "장갑" }, { "Boots", "신발" },
            { "Amulet", "아뮬렛" }, { "Ring 1", "반지1" }, { "Ring 2", "반지2" }, { "Ring 3", "반지3" }, { "Belt", "허리띠" },
            { "Flask 1", "플라스크1" }, { "Flask 2", "플라스크2" },
            { "Charm 1", "호신부1" }, { "Charm 2", "호신부2" }, { "Charm 3", "호신부3" }
        };

        private static string Attr(XmlNode n, string name)
        {
            if (n == null || n.Attributes == null) return null;
            XmlAttribute a = n.Attributes[name];
            return a == null ? null : a.Value;
        }

        private static List<XmlElement> Children(XmlNode parent, string name)
        {
            List<XmlElement> list = new List<XmlElement>();
            if (parent == null) return list;
            foreach (XmlNode c in parent.ChildNodes)
            {
                XmlElement e = c as XmlElement;
                if (e != null && e.Name == name) list.Add(e);
            }
            return list;
        }

        private static XmlElement Child(XmlNode parent, string name)
        {
            List<XmlElement> l = Children(parent, name);
            return l.Count > 0 ? l[0] : null;
        }

        // 이미 있는 빌드에 PoB 링크의 패시브 트리만 채워 넣기 (트리 그림용). 나머지 내용은 그대로
        public static void FillTreeFromLink(BuildGuide b, string link, Action<string> status)
        {
            string xml = DecodeXml(ResolveCode(link, status));
            if (status != null) status("트리 정리 중...");
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xml);
            XmlElement root = doc.DocumentElement;
            XmlElement build = Child(root, "Build");
            string asc = Attr(build, "ascendClassName") ?? "";
            if (asc == "None") asc = "";
            XmlElement treeEl = Child(root, "Tree");
            List<XmlElement> specs = Children(treeEl, "Spec");
            if (specs.Count == 0) throw new Exception("PoB에 패시브 트리 정보가 없습니다");
            int active;
            if (!int.TryParse(Attr(treeEl, "activeSpec"), out active)) active = 1;
            XmlElement spec = specs[Math.Max(0, Math.Min(specs.Count, active) - 1)];
            b.Passives.TreeVersion = Attr(spec, "treeVersion") ?? "0_5";
            b.Passives.AscendClass = asc;
            b.Passives.Nodes = Ids(Attr(spec, "nodes"));
            b.Passives.WeaponSet1 = Ids(Attr(Child(spec, "WeaponSet1"), "nodes"));
            b.Passives.WeaponSet2 = Ids(Attr(Child(spec, "WeaponSet2"), "nodes"));
            b.Passives.Jewels = ReadJewels(root, spec);
            // 예전에 가져온 장비 표의 "주얼" 줄에 번호 붙이기 (순서가 같음)
            List<GearEntry> old = b.Gear.FindAll(delegate(GearEntry g) { return g.Slot == "주얼"; });
            if (old.Count == b.Passives.Jewels.Count)
                for (int i = 0; i < old.Count; i++) old[i].Slot = "주얼 " + (i + 1);
            b.Passives.TreeSource = link;
        }

        // 원래 파일 이름 그대로 저장 (기존 빌드 수정용)
        public static void SaveTo(BuildGuide b, string path)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            string tmp = path + ".new";
            File.WriteAllText(tmp, PrettyJson(js.Serialize(b)), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static BuildGuide Convert(string xmlText, string buildName, string sourceUrl, Action<string> status)
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xmlText);
            XmlElement root = doc.DocumentElement;

            XmlElement build = Child(root, "Build");
            string level = Attr(build, "level") ?? "";
            string cls = Attr(build, "className") ?? "";
            string asc = Attr(build, "ascendClassName") ?? "";
            if (asc == "None") asc = "";

            BuildGuide b = new BuildGuide();
            b.Pros = new List<string>();
            b.Cons = new List<string>();
            b.Mechanics = new List<string>();
            b.RotationClear = new List<string>();
            b.RotationBoss = new List<string>();
            b.Leveling = new List<string>();
            b.Sources = new List<LinkInfo>();
            b.Notes = new List<string>();

            // 스킬
            List<SkillSetup> skills = ReadSkills(root);
            b.Skills = skills;
            string mainSkill = null;
            int mainIdx;
            if (int.TryParse(Attr(build, "mainSocketGroup"), out mainIdx) && mainIdx >= 1 && mainIdx <= skillGroupsOrder.Count)
                mainSkill = skillGroupsOrder[mainIdx - 1];
            if (mainSkill == null && skills.Count > 0) mainSkill = skills[0].Skill;

            // 패시브 / 전직
            XmlElement treeEl = Child(root, "Tree");
            List<XmlElement> specs = Children(treeEl, "Spec");
            int active;
            if (!int.TryParse(Attr(treeEl, "activeSpec"), out active)) active = 1;
            XmlElement spec = specs.Count == 0 ? null : specs[Math.Max(0, Math.Min(specs.Count, active) - 1)];
            string treeVer = Attr(spec, "treeVersion") ?? "0_5";
            ReadTree(b, spec, treeVer, asc, status);

            // 장비
            b.Gear = ReadItems(root, spec);
            b.Passives.Jewels = ReadJewels(root, spec);

            // 메모(PoB Notes)
            XmlElement notes = Child(root, "Notes");
            if (notes != null)
            {
                string t = Regex.Replace(notes.InnerText ?? "", @"\^x[0-9A-Fa-f]{6}|\^[0-9]", "");
                foreach (string line in t.Replace("\r\n", "\n").Split('\n'))
                {
                    string l = line.TrimEnd();
                    if (l.Trim().Length == 0) continue;
                    b.Notes.Add(l);
                    if (b.Notes.Count >= 300) break;
                }
            }

            string version = treeVer.Replace('_', '.');
            b.Name = string.IsNullOrEmpty(buildName) ? (Names.Ko(mainSkill ?? "") + " " + (asc.Length > 0 ? asc : cls)).Trim() : buildName.Trim();
            b.NameEn = (mainSkill ?? "") + (asc.Length > 0 ? " " + asc : "");
            b.Version = version;
            b.ClassName = cls + (asc.Length > 0 ? " → " + asc : "") + (level.Length > 0 ? "  (레벨 " + level + ")" : "");
            b.Updated = DateTime.Now.ToString("yyyy-MM-dd") + " PoB에서 가져옴";
            b.Summary = "Path of Building 코드에서 자동으로 만든 빌드입니다. 주력 스킬: " + Names.Both(mainSkill ?? "-")
                + ". 젬·장비·전직·패시브는 PoB 그대로이고, 운영법·장단점 같은 설명은 비어 있습니다.";
            b.Id = "pob-" + SafeName(b.Name);
            if (!string.IsNullOrEmpty(sourceUrl) && sourceUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                b.Passives.TreeSource = sourceUrl.Trim();
                LinkInfo l = new LinkInfo();
                l.Title = "PoB 원본 링크";
                l.Url = sourceUrl.Trim();
                b.Sources.Add(l);
                b.Passives.Links.Add(l);
            }
            return b;
        }

        // Skills → SkillSetup 목록 (활성 스킬 세트)
        private static List<string> skillGroupsOrder = new List<string>();

        private static List<SkillSetup> ReadSkills(XmlElement root)
        {
            skillGroupsOrder = new List<string>();
            List<SkillSetup> list = new List<SkillSetup>();
            XmlElement skillsEl = Child(root, "Skills");
            if (skillsEl == null) return list;
            List<XmlElement> sets = Children(skillsEl, "SkillSet");
            XmlNode container = skillsEl;
            if (sets.Count > 0)
            {
                string activeId = Attr(skillsEl, "activeSkillSet") ?? "1";
                container = sets[0];
                foreach (XmlElement s in sets) if (Attr(s, "id") == activeId) container = s;
            }
            foreach (XmlElement sk in Children(container, "Skill"))
            {
                List<string> actives = new List<string>();
                List<string> supports = new List<string>();
                string lvl = null, q = null;
                foreach (XmlElement g in Children(sk, "Gem"))
                {
                    string name = Attr(g, "nameSpec");
                    if (string.IsNullOrEmpty(name)) continue;
                    string sid = (Attr(g, "skillId") ?? "") + " " + (Attr(g, "gemId") ?? "");
                    bool support = sid.IndexOf("Support", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (support) supports.Add(name);
                    else
                    {
                        if (actives.Count == 0) { lvl = Attr(g, "level"); q = Attr(g, "quality"); }
                        actives.Add(name);
                    }
                }
                string label = Attr(sk, "label") ?? "";
                string main = actives.Count > 0 ? actives[0] : (label.Length > 0 ? label : null);
                skillGroupsOrder.Add(main ?? "");
                if (main == null && supports.Count == 0) continue;

                SkillSetup s2 = new SkillSetup();
                s2.Skill = main ?? "(아이템 스킬)";
                // 레벨 표시: PoB에 낮은 레벨(5 이하)로 적힌 스킬은 일부러 고정한 것으로 봄, 나머지는 최대까지
                int gl;
                if (lvl != null && int.TryParse(lvl, out gl))
                {
                    GemInfo gi = GemData.Get(main);
                    int maxLv = gi != null ? gi.MaxLevel : 20;
                    if (gl <= 5 && maxLv > 5) { s2.LevelMode = "고정"; s2.Level = gl; }
                    else s2.LevelMode = "최대";
                }
                s2.Supports = supports;
                bool set1 = Attr(sk, "set1") != "false", set2 = Attr(sk, "set2") != "false";
                s2.Set = set1 && set2 ? "공통" : set1 ? "1" : set2 ? "2" : "";
                List<string> note = new List<string>();
                if (q != null && q != "0") note.Add("퀄리티 " + q + "%");
                if (actives.Count > 1)
                {
                    List<string> extra = new List<string>();
                    for (int i = 1; i < actives.Count; i++) extra.Add(Names.Ko(actives[i]));
                    note.Add("+ " + string.Join(", ", extra.ToArray()));
                }
                string slot = Attr(sk, "slot");
                if (!string.IsNullOrEmpty(slot)) note.Add("아이템: " + SlotName(slot));
                if (Attr(sk, "enabled") == "false") note.Add("(꺼짐)");
                s2.Note = string.Join(" · ", note.ToArray());
                list.Add(s2);
            }
            return list;
        }

        private static string SlotName(string slot)
        {
            string k;
            return SlotKo.TryGetValue(slot, out k) ? k : slot;
        }

        private static List<int> Ids(string csv)
        {
            List<int> l = new List<int>();
            foreach (string p in (csv ?? "").Split(','))
            {
                int v;
                if (int.TryParse(p.Trim(), out v)) l.Add(v);
            }
            return l;
        }

        private static void ReadTree(BuildGuide b, XmlElement spec, string treeVer, string asc, Action<string> status)
        {
            b.Ascendancy = new List<AscNode>();
            b.Passives = new PassiveInfo();
            b.Passives.Keys = new List<PassiveKey>();
            b.Passives.Notes = new List<string>();
            b.Passives.Links = new List<LinkInfo>();
            b.Passives.Nodes = new List<int>();
            b.Passives.WeaponSet1 = new List<int>();
            b.Passives.WeaponSet2 = new List<int>();
            if (spec == null) { b.Passives.Points = "PoB에 패시브 트리 정보 없음"; return; }

            List<int> all = Ids(Attr(spec, "nodes"));
            HashSet<int> ws1 = new HashSet<int>(Ids(Attr(Child(spec, "WeaponSet1"), "nodes")));
            HashSet<int> ws2 = new HashSet<int>(Ids(Attr(Child(spec, "WeaponSet2"), "nodes")));
            b.Passives.TreeVersion = treeVer;
            b.Passives.AscendClass = asc;
            b.Passives.Nodes = new List<int>(all);
            b.Passives.WeaponSet1 = new List<int>(ws1);
            b.Passives.WeaponSet2 = new List<int>(ws2);
            Dictionary<int, TreeNode> tree = TreeData.Get(treeVer, status);

            int main = 0, ascCount = 0;
            foreach (int id in all)
            {
                TreeNode n;
                bool known = tree.TryGetValue(id, out n);
                if (known && !string.IsNullOrEmpty(n.Ascendancy)) { ascCount++; continue; }
                if (ws1.Contains(id) || ws2.Contains(id)) continue;
                main++;
            }
            b.Passives.Points = "메인 트리 " + main + " / 무기 세트1 " + ws1.Count + " / 무기 세트2 " + ws2.Count
                + " / 전직 노드 " + ascCount + "  (트리 버전 " + treeVer.Replace('_', '.') + ")";
            if (tree.Count == 0)
                b.Passives.Notes.Add("패시브 트리 데이터(" + treeVer + ")를 받지 못해 노드 이름을 표시할 수 없습니다. 인터넷 연결 후 다시 가져오세요.");

            int order = 1;
            List<PassiveKey> keystones = new List<PassiveKey>(), notables = new List<PassiveKey>();
            foreach (int id in all)
            {
                TreeNode n;
                if (!tree.TryGetValue(id, out n)) continue;
                if (n.Type == 'A' || n.Type == 'O')
                {
                    AscNode a = new AscNode();
                    a.Order = order++;
                    a.Name = TreeKo.Label(TreeKo.Name(id, n.Name), n.Name);
                    a.Effect = TreeKo.StatsText(n.Stats, " / ");
                    a.Note = n.Type == 'O' ? "선택지" : "";
                    b.Ascendancy.Add(a);
                }
                else if (n.Type == 'K' || n.Type == 'N')
                {
                    PassiveKey k = new PassiveKey();
                    k.Name = TreeKo.Label(TreeKo.Name(id, n.Name), n.Name);
                    k.Type = n.Type == 'K' ? "키스톤" : "주요 노드";
                    if (ws1.Contains(id)) k.Type += " · 세트1";
                    else if (ws2.Contains(id)) k.Type += " · 세트2";
                    k.Note = TreeKo.StatsText(n.Stats, " / ");
                    (n.Type == 'K' ? keystones : notables).Add(k);
                }
            }
            b.Passives.Keys.AddRange(keystones);
            b.Passives.Keys.AddRange(notables);
            b.Passives.Notes.Add("전직 순서는 PoB에 기록되지 않아 번호는 참고용입니다.");
        }

        // Items → GearEntry 목록 (활성 아이템 세트 + 주얼)
        private static List<GearEntry> ReadItems(XmlElement root, XmlElement spec)
        {
            List<GearEntry> list = new List<GearEntry>();
            XmlElement itemsEl = Child(root, "Items");
            if (itemsEl == null) return list;
            Dictionary<string, string> raw = RawItems(itemsEl);

            List<KeyValuePair<string, string>> slots = new List<KeyValuePair<string, string>>();
            List<XmlElement> sets = Children(itemsEl, "ItemSet");
            XmlElement set = null;
            string activeSet = Attr(itemsEl, "activeItemSet");
            foreach (XmlElement s in sets) if (Attr(s, "id") == activeSet) set = s;
            if (set == null && sets.Count > 0) set = sets[0];
            if (set != null)
            {
                foreach (XmlElement sl in Children(set, "Slot"))
                {
                    string name = Attr(sl, "name"), itemId = Attr(sl, "itemId");
                    if (string.IsNullOrEmpty(itemId) || itemId == "0" || name == null) continue;
                    if (name.EndsWith("Abyssal Socket") || name.Contains("Graft")) continue;
                    slots.Add(new KeyValuePair<string, string>(SlotName(name), itemId));
                }
            }
            // 트리에 끼운 주얼 (번호는 트리 그림의 주얼 번호와 같음)
            int jn = 0;
            foreach (KeyValuePair<int, string> so in SocketItems(spec, raw))
                slots.Add(new KeyValuePair<string, string>("주얼 " + (++jn), so.Value));

            foreach (KeyValuePair<string, string> p in slots)
            {
                string text;
                if (!raw.TryGetValue(p.Value, out text)) continue;
                GearEntry g = ParseItem(text, p.Key);
                if (g != null) list.Add(g);
            }
            return list;
        }

        // 아이템 id → 아이템 텍스트(자식 요소 제외)
        private static Dictionary<string, string> RawItems(XmlElement itemsEl)
        {
            Dictionary<string, string> raw = new Dictionary<string, string>();
            foreach (XmlElement it in Children(itemsEl, "Item"))
            {
                string id = Attr(it, "id");
                if (id == null) continue;
                StringBuilder sb = new StringBuilder();
                foreach (XmlNode c in it.ChildNodes)
                    if (c.NodeType == XmlNodeType.Text || c.NodeType == XmlNodeType.CDATA) sb.Append(c.Value);
                raw[id] = sb.ToString();
            }
            return raw;
        }

        // 트리 주얼 홈(노드 번호) → 아이템 id (PoB Sockets 순서, 빈 홈 제외)
        private static List<KeyValuePair<int, string>> SocketItems(XmlElement spec, Dictionary<string, string> raw)
        {
            List<KeyValuePair<int, string>> l = new List<KeyValuePair<int, string>>();
            foreach (XmlElement so in Children(Child(spec, "Sockets"), "Socket"))
            {
                string itemId = Attr(so, "itemId");
                int node;
                if (string.IsNullOrEmpty(itemId) || itemId == "0" || !raw.ContainsKey(itemId)) continue;
                if (!int.TryParse(Attr(so, "nodeId"), out node)) continue;
                l.Add(new KeyValuePair<int, string>(node, itemId));
            }
            return l;
        }

        // 트리에 꽂은 주얼 목록 (트리 그림용)
        private static List<SocketJewel> ReadJewels(XmlElement root, XmlElement spec)
        {
            List<SocketJewel> list = new List<SocketJewel>();
            XmlElement itemsEl = Child(root, "Items");
            if (itemsEl == null || spec == null) return list;
            Dictionary<string, string> raw = RawItems(itemsEl);
            int n = 0;
            foreach (KeyValuePair<int, string> so in SocketItems(spec, raw))
            {
                SocketJewel j = new SocketJewel();
                j.Index = ++n;
                j.Node = so.Key;
                j.Mods = new List<string>();
                List<string> lines = new List<string>();
                foreach (string l in raw[so.Value].Replace("\r\n", "\n").Split('\n'))
                {
                    string t = l.Trim();
                    if (t.Length > 0) lines.Add(t);
                }
                int ri = lines.FindIndex(delegate(string l) { return l.StartsWith("Rarity:"); });
                string rarity = ri >= 0 ? lines[ri].Substring(7).Trim().ToUpperInvariant() : "";
                string name = ri >= 0 && ri + 1 < lines.Count ? lines[ri + 1] : "주얼";
                string baseName = (rarity == "UNIQUE" || rarity == "RARE") && ri + 2 < lines.Count ? lines[ri + 2] : name;
                j.Rarity = rarity == "UNIQUE" ? "고유" : rarity == "RARE" ? "레어" : rarity == "MAGIC" ? "마법" : "일반";
                if (rarity == "UNIQUE")
                {
                    j.Unique = name;
                    j.Name = Names.Both(name);
                }
                else
                {
                    j.Unique = "";
                    j.Name = BaseKo(baseName);
                }
                // 옵션: "Implicits: N" 다음부터 (고정 옵션 포함)
                int ii = lines.FindIndex(delegate(string l) { return l.StartsWith("Implicits:"); });
                if (ii >= 0)
                {
                    for (int i = ii + 1; i < lines.Count; i++)
                    {
                        string m = TagRx.Replace(lines[i], "").Trim();
                        if (m.Length == 0 || m.StartsWith("Corrupted")) continue;
                        j.Mods.Add(KoreanMod(m));
                    }
                }
                list.Add(j);
            }
            return list;
        }

        // 옵션 한 줄 → 한글 (거래소 데이터 → 패시브 보충 데이터 순)
        private static string KoreanMod(string m)
        {
            string ko;
            if (ModTranslator.TryKorean(m, out ko)) return ko.Replace("\n", " / ");
            return TreeKo.StatsText(m, " / ");
        }

        private static readonly Regex TagRx = new Regex(@"^(\{[^}]*\})+", RegexOptions.Compiled);

        private static GearEntry ParseItem(string text, string slot)
        {
            List<string> lines = new List<string>();
            foreach (string l in text.Replace("\r\n", "\n").Split('\n'))
            {
                string t = l.Trim();
                if (t.Length > 0) lines.Add(t);
            }
            int ri = lines.FindIndex(delegate(string l) { return l.StartsWith("Rarity:"); });
            if (ri < 0 || ri + 1 >= lines.Count) return null;
            string rarity = lines[ri].Substring(7).Trim().ToUpperInvariant();
            string name = lines[ri + 1];
            string baseName = (rarity == "UNIQUE" || rarity == "RARE") && ri + 2 < lines.Count ? lines[ri + 2] : name;

            // 옵션: "Implicits: N" 다음 N줄은 고정 옵션, 그 뒤가 일반 옵션
            List<string> explicits = new List<string>();
            int ii = lines.FindIndex(delegate(string l) { return l.StartsWith("Implicits:"); });
            if (ii >= 0)
            {
                int n;
                int.TryParse(lines[ii].Substring(10).Trim(), out n);
                for (int i = ii + 1 + n; i < lines.Count; i++)
                {
                    string m = TagRx.Replace(lines[i], "").Trim();
                    if (m.Length > 0) explicits.Add(m);
                }
            }

            GearEntry g = new GearEntry();
            g.Slot = slot;
            if (rarity == "UNIQUE")
            {
                g.Unique = name;
                g.Tier = "장착";
                g.Stats = "";
                g.Note = "PoB 장착 고유 아이템";
                return g;
            }
            g.Unique = "";
            g.Tier = rarity == "RARE" ? "레어" : rarity == "MAGIC" ? "마법" : "일반";
            List<string> ko = new List<string>();
            foreach (string m in explicits)
            {
                ko.Add(ModTranslator.ToKorean(m));
                if (ko.Count >= 8) break;
            }
            string baseKo = BaseKo(baseName);
            g.Stats = baseKo + (ko.Count > 0 ? ": " + string.Join(" / ", ko.ToArray()) : "");
            g.Note = "PoB 장착 아이템";
            return g;
        }

        private static string BaseKo(string baseName)
        {
            try
            {
                LangData en = LangData.Get("en");
                ItemDef d = en.FindBaseIn(baseName);
                if (d != null) return Names.Ko(d.RefName);
            }
            catch { }
            return baseName;
        }

        // ---------------- 4) 저장 ----------------

        public static string SafeName(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in (s ?? "").Trim())
            {
                if (Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0) sb.Append('_');
                else sb.Append(c);
            }
            string r = sb.ToString().Trim();
            return r.Length == 0 ? "pob-build" : r;
        }

        public static string FilePathFor(BuildGuide b)
        {
            return Path.Combine(BuildGuide.Dir, SafeName(b.Name) + ".json");
        }

        public static string Save(BuildGuide b)
        {
            Directory.CreateDirectory(BuildGuide.Dir);
            string path = FilePathFor(b);
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            File.WriteAllText(path, PrettyJson(js.Serialize(b)), new UTF8Encoding(false));
            return path;
        }

        // 메모장으로 고치기 쉽게 들여쓰기
        public static string PrettyJson(string json)
        {
            StringBuilder sb = new StringBuilder();
            int indent = 0;
            bool inStr = false, esc = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (esc && c == 'u' && i + 4 < json.Length)
                    {
                        int code;
                        if (int.TryParse(json.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code) && (code >= 0x80 || code == 0x27 || code == 0x3c || code == 0x3e || code == 0x26))
                        {
                            sb.Length -= 1; // 앞의 \ 지우고 글자 그대로 (메모장에서 한글이 보이도록)
                            sb.Append((char)code);
                            i += 4;
                            esc = false;
                            continue;
                        }
                    }
                    sb.Append(c);
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }
                switch (c)
                {
                    case '"': inStr = true; sb.Append(c); break;
                    case '{':
                    case '[':
                        if (i + 1 < json.Length && (json[i + 1] == ']' || json[i + 1] == '}'))
                        {
                            sb.Append(c).Append(json[i + 1]); // 빈 목록은 [] 한 줄로
                            i++;
                            break;
                        }
                        sb.Append(c).Append("\r\n");
                        indent++;
                        sb.Append(new string(' ', indent * 2));
                        break;
                    case '}':
                    case ']':
                        sb.Append("\r\n");
                        indent = Math.Max(0, indent - 1);
                        sb.Append(new string(' ', indent * 2)).Append(c);
                        break;
                    case ',':
                        sb.Append(c).Append("\r\n").Append(new string(' ', indent * 2));
                        break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }

    // 영문 옵션 문구 → 한글 (EE2 데이터의 같은 스탯끼리 연결)
    internal static class ModTranslator
    {
        private static readonly Regex NumRx = new Regex(@"(?<!\d|\))[+-]?\d+(?:\.\d+)?", RegexOptions.Compiled);
        private static Dictionary<string, List<StatMatcher>> koByRef;

        private static void Init()
        {
            if (koByRef != null) return;
            koByRef = new Dictionary<string, List<StatMatcher>>();
            LangData ko = LangData.Get("ko");
            foreach (List<StatMatcher> bucket in ko.StatsByText.Values)
            {
                foreach (StatMatcher m in bucket)
                {
                    if (m.Stat == null || m.Stat.Ref == null) continue;
                    List<StatMatcher> l;
                    if (!koByRef.TryGetValue(m.Stat.Ref, out l)) { l = new List<StatMatcher>(); koByRef[m.Stat.Ref] = l; }
                    l.Add(m);
                }
            }
        }

        public static void Reset() { koByRef = null; }

        public static string ToKorean(string line)
        {
            string ko;
            return TryKorean(line, out ko) ? ko.Replace("\n", " / ") : line;
        }

        // 바꿀 수 있으면 true (여러 줄 효과는 줄바꿈 그대로)
        public static bool TryKorean(string line, out string result)
        {
            result = line;
            if (string.IsNullOrEmpty(line)) return false;
            try
            {
                Init();
                LangData en = LangData.Get("en");
                MatchCollection mc = NumRx.Matches(line);
                int n = mc.Count;
                if (n > 4) return false;
                // 숫자를 많이 남긴 조합부터 시도 (EE2와 같은 순서)
                List<int> masks = new List<int>();
                for (int mask = 0; mask < (1 << n); mask++) masks.Add(mask);
                masks.Sort(delegate(int a, int b)
                {
                    int c = Bits(b).CompareTo(Bits(a));
                    return c != 0 ? c : a.CompareTo(b);
                });
                foreach (int literal in masks)
                {
                    StringBuilder sb = new StringBuilder();
                    List<string> vals = new List<string>();
                    int last = 0;
                    for (int i = 0; i < n; i++)
                    {
                        Match x = mc[i];
                        sb.Append(line, last, x.Index - last);
                        if ((literal & (1 << i)) != 0) sb.Append(x.Value);
                        else { sb.Append('#'); vals.Add(x.Value); }
                        last = x.Index + x.Length;
                    }
                    sb.Append(line, last, line.Length - last);
                    List<StatMatcher> bucket;
                    if (!en.StatsByText.TryGetValue(sb.ToString(), out bucket) || bucket.Count == 0) continue;
                    StatMatcher em = bucket[0];
                    List<StatMatcher> kos;
                    if (em.Stat == null || !koByRef.TryGetValue(em.Stat.Ref, out kos)) continue;
                    StatMatcher best = null;
                    foreach (StatMatcher k in kos)
                    {
                        // 목록에서 고르는 옵션("Allocates 우박" 등)은 같은 항목 번호끼리만
                        if (em.OptionValue != int.MinValue && k.OptionValue != em.OptionValue) continue;
                        if (Count(k.Text, '#') != vals.Count) continue;
                        if (k.Negate == em.Negate) { best = k; break; }
                        if (best == null) best = k;
                    }
                    if (best == null) continue;
                    StringBuilder ko = new StringBuilder();
                    int vi = 0;
                    foreach (char c in best.Text)
                    {
                        if (c == '#' && vi < vals.Count) ko.Append(vals[vi++]);
                        else ko.Append(c);
                    }
                    result = ko.ToString();
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static int Bits(int v)
        {
            int c = 0;
            while (v != 0) { c += v & 1; v >>= 1; }
            return c;
        }

        private static int Count(string s, char ch)
        {
            int c = 0;
            foreach (char x in s) if (x == ch) c++;
            return c;
        }
    }
}
