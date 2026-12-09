using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PoE2BuildGuide
{
    // 게임 안 빌드 플래너(.build 파일)로 내보내기
    // 형식: GGG 개발자 문서 https://www.pathofexile.com/developer/docs/game (Build Planner, Version 1 실험판)
    // 게임은 문서\My Games\Path of Exile 2\BuildPlanner 의 *.build 를 읽음 (패시브 트리 왼쪽 위 파란 아이콘)
    // 패시브·전직·젬은 게임 내부 ID가 필요 → Path of Building 데이터에서 만든 표 사용
    //   data\tree\{버전}.ids : N 노드번호 stringId / C 클래스 internalId / A 전직이름 internalId
    //   data\gem_ids.tsv     : 젬이름 BaseItemTypes ID 젬계열
    public class BuildExportResult
    {
        public string Path;
        public int Passives, WeaponSetPassives, Skills, Supports, Items;
        public string Ascendancy;
        public List<string> Missing = new List<string>();   // ID를 못 찾아 빠진 것
        public List<string> Notes = new List<string>();     // 안내
    }

    public static class BuildExport
    {
        public static string PlannerDir
        {
            get
            {
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                return Path.Combine(Path.Combine(Path.Combine(docs, "My Games"), "Path of Exile 2"), "BuildPlanner");
            }
        }

        // ---------------- ID 표 ----------------

        private class TreeIds
        {
            public Dictionary<int, string> Nodes = new Dictionary<int, string>();
            public Dictionary<string, string> Asc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly Dictionary<string, TreeIds> treeCache = new Dictionary<string, TreeIds>();
        private static Dictionary<string, string> gemIds;                 // 이름 → ID
        private static Dictionary<string, List<string>> gemFamily;        // 계열 → 이름들(I, II, III)

        public static void Reset()
        {
            lock (treeCache) treeCache.Clear();
            gemIds = null;
            gemFamily = null;
        }

        private static string IdsPath(string version)
        {
            return Path.Combine(TreeGeo.Dir, version + ".ids");
        }

        private static TreeIds GetTree(string version)
        {
            lock (treeCache)
            {
                TreeIds t;
                if (treeCache.TryGetValue(version, out t)) return t;
                string path = IdsPath(version);
                if (!File.Exists(path))
                {
                    try
                    {
                        Directory.CreateDirectory(TreeGeo.Dir);
                        string text = BuildIdsText(TreeData.DownloadTreeJson(version));
                        File.WriteAllText(path, text, new UTF8Encoding(false));
                    }
                    catch { }
                }
                t = new TreeIds();
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string[] p = line.Split('\t');
                        if (p.Length < 3) continue;
                        int id;
                        if (p[0] == "N" && int.TryParse(p[1], out id)) t.Nodes[id] = p[2];
                        else if (p[0] == "A" || p[0] == "C") t.Asc[p[1]] = p[2];
                    }
                }
                treeCache[version] = t;
                return t;
            }
        }

        // PoB tree.json → .ids 글
        public static string BuildIdsText(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = js.DeserializeObject(json) as Dictionary<string, object>;
            Dictionary<string, object> nodes = J.Obj(root, "nodes");
            if (nodes == null) throw new Exception("tree.json 형식이 다름");
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, object> kv in nodes)
            {
                Dictionary<string, object> n = kv.Value as Dictionary<string, object>;
                string sid = J.Str(n, "stringId");
                int id;
                if (string.IsNullOrEmpty(sid) || !int.TryParse(kv.Key, out id)) continue;
                sb.Append("N\t").Append(id).Append('\t').Append(sid).Append('\n');
            }
            foreach (object co in J.Arr(J.Get(root, "classes")))
            {
                Dictionary<string, object> c = co as Dictionary<string, object>;
                if (c == null) continue;
                string cn = J.Str(c, "name");
                if (!string.IsNullOrEmpty(cn)) sb.Append("C\t").Append(cn).Append('\t').Append(J.Str(c, "internalId") ?? cn).Append('\n');
                foreach (object ao in J.Arr(J.Get(c, "ascendancies")))
                {
                    Dictionary<string, object> a = ao as Dictionary<string, object>;
                    string an = J.Str(a, "name"), aid = J.Str(a, "internalId") ?? J.Str(a, "id");
                    if (!string.IsNullOrEmpty(an) && !string.IsNullOrEmpty(aid)) sb.Append("A\t").Append(an).Append('\t').Append(aid).Append('\n');
                }
            }
            if (sb.Length < 1000) throw new Exception("노드 ID가 너무 적음");
            return sb.ToString();
        }

        public static string GemIdsPath { get { return Path.Combine(Path.Combine(Settings.BaseDir, "data"), "gem_ids.tsv"); } }

        private static void LoadGems()
        {
            if (gemIds != null) return;
            Dictionary<string, string> ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<string>> fam = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(GemIdsPath))
            {
                foreach (string line in File.ReadAllLines(GemIdsPath, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 2 || p[0].Length == 0) continue;
                    if (!ids.ContainsKey(p[0])) ids[p[0]] = p[1];
                    if (p.Length > 2 && p[2].Length > 0)
                    {
                        foreach (string f in p[2].Split(','))
                        {
                            string k = f.Trim();
                            if (k.Length == 0) continue;
                            List<string> l;
                            if (!fam.TryGetValue(k, out l)) { l = new List<string>(); fam[k] = l; }
                            l.Add(p[0]);
                        }
                    }
                }
            }
            gemFamily = fam;
            gemIds = ids;
        }

        // 젬 이름 → 게임 ID. "Elemental Armament"처럼 단계가 없으면 I 단계로
        private static string GemId(string name)
        {
            LoadGems();
            if (string.IsNullOrEmpty(name)) return null;
            name = name.Trim();
            string id;
            if (gemIds.TryGetValue(name, out id)) return id;
            if (gemIds.TryGetValue(name + " I", out id)) return id;
            List<string> l;
            if (gemFamily.TryGetValue(name, out l) && l.Count > 0)
            {
                l.Sort(StringComparer.Ordinal);
                if (gemIds.TryGetValue(l[0], out id)) return id;
            }
            return null;
        }

        // ---------------- 장비 칸 ----------------

        private static string InventoryId(string slot, Dictionary<string, int> used)
        {
            string s = (slot ?? "").Replace(" ", "");
            string baseId = null;
            bool set2 = s.Contains("세트2") || s.Contains("무기2");
            if (s.Contains("방패") || s.Contains("보조") || s.Contains("화살통") || s.Contains("집중")) baseId = set2 ? "Offhand2" : "Offhand1";
            else if (s.Contains("무기") || s.Contains("창") || s.Contains("셉터") || s.Contains("지팡이") || s.Contains("활") || s.Contains("석궁") || s.Contains("철퇴") || s.Contains("도끼") || s.Contains("검")) baseId = set2 ? "Weapon2" : "Weapon1";
            else if (s.Contains("투구") || s.Contains("머리")) baseId = "Helm1";
            else if (s.Contains("몸통") || s.Contains("갑옷")) baseId = "BodyArmour1";
            else if (s.Contains("장갑")) baseId = "Gloves1";
            else if (s.Contains("신발") || s.Contains("장화")) baseId = "Boots1";
            else if (s.Contains("호신부") || s.Contains("목걸이")) baseId = "Amulet1";
            else if (s.Contains("허리띠") || s.Contains("벨트")) baseId = "Belt1";
            else if (s.Contains("반지"))
            {
                int n;
                used.TryGetValue("Ring", out n);
                used["Ring"] = n + 1;
                return n == 0 ? "Ring1" : (n == 1 ? "Ring2" : null);
            }
            if (baseId == null) return null; // 플라스크·부적·주얼 등은 빼기
            if (used.ContainsKey(baseId)) return null;
            used[baseId] = 1;
            return baseId;
        }

        private static int TierRank(string tier)
        {
            switch (tier ?? "")
            {
                case "핵심": return 0;
                case "추천": return 1;
                case "후반": return 2;
                case "레어": return 3;
                case "선택": return 4;
                default: return 5; // 사치 등
            }
        }

        // 게임 글 꾸밈 기호(<tag>{..})와 겹치지 않게 정리
        private static string Text(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("{", "(").Replace("}", ")").Replace("<", "‹").Replace(">", "›").Trim();
        }

        // ---------------- 내보내기 ----------------

        public static BuildExportResult Export(BuildGuide b)
        {
            BuildExportResult r = new BuildExportResult();
            Dictionary<string, object> build = new Dictionary<string, object>();
            build["name"] = string.IsNullOrEmpty(b.Name) ? "PoE2BuildGuide" : b.Name;
            build["author"] = "PoE2BuildGuide";
            PassiveInfo pi = b.Passives;
            if (pi != null && !string.IsNullOrEmpty(pi.TreeSource)) build["link"] = pi.TreeSource;

            // 설명: 요약 + 운영
            StringBuilder desc = new StringBuilder();
            if (!string.IsNullOrEmpty(b.Summary)) desc.Append(Text(b.Summary));
            if (b.RotationClear != null && b.RotationClear.Count > 0)
            {
                desc.Append("\n\n사냥: ");
                for (int i = 0; i < b.RotationClear.Count; i++) desc.Append(i == 0 ? "" : " → ").Append(Text(b.RotationClear[i]));
            }
            if (b.RotationBoss != null && b.RotationBoss.Count > 0)
            {
                desc.Append("\n보스: ");
                for (int i = 0; i < b.RotationBoss.Count; i++) desc.Append(i == 0 ? "" : " → ").Append(Text(b.RotationBoss[i]));
            }
            if (desc.Length > 0) build["description"] = desc.ToString().Trim();

            // 패시브·전직
            string ver = pi != null && !string.IsNullOrEmpty(pi.TreeVersion) ? pi.TreeVersion : null;
            if (pi != null && pi.Nodes != null && pi.Nodes.Count > 0 && ver != null)
            {
                TreeIds t = GetTree(ver);
                if (t.Nodes.Count == 0) r.Notes.Add("패시브 ID 표(" + ver + ")를 받지 못해 패시브를 빼고 내보냈습니다.");
                else
                {
                    HashSet<int> ws1 = new HashSet<int>(pi.WeaponSet1 ?? new List<int>());
                    HashSet<int> ws2 = new HashSet<int>(pi.WeaponSet2 ?? new List<int>());
                    List<object> passives = new List<object>();
                    int missing = 0;
                    foreach (int n in pi.Nodes)
                    {
                        string sid;
                        if (!t.Nodes.TryGetValue(n, out sid)) { missing++; continue; }
                        int set = ws1.Contains(n) ? 1 : (ws2.Contains(n) ? 2 : 0);
                        if (set == 0) passives.Add(sid);
                        else
                        {
                            Dictionary<string, object> o = new Dictionary<string, object>();
                            o["id"] = sid;
                            o["weapon_set"] = set;
                            passives.Add(o);
                            r.WeaponSetPassives++;
                        }
                    }
                    if (passives.Count > 0) build["passives"] = passives;
                    r.Passives = passives.Count;
                    if (missing > 0) r.Missing.Add("패시브 노드 " + missing + "개 (트리 버전이 다를 수 있음)");

                    if (!string.IsNullOrEmpty(pi.AscendClass))
                    {
                        string asc;
                        if (t.Asc.TryGetValue(pi.AscendClass.Trim(), out asc))
                        {
                            build["ascendancy"] = asc;
                            r.Ascendancy = pi.AscendClass;
                        }
                        else r.Missing.Add("전직 " + pi.AscendClass);
                    }
                }
            }
            else r.Notes.Add("이 빌드에는 트리 정보가 없어 패시브는 빠졌습니다 (패시브·전직 탭 → [PoB 링크에서 트리 불러오기] 후 다시 보내기).");

            // 스킬·보조 젬
            if (!File.Exists(GemIdsPath))
            {
                try { GemData.UpdateFromPoB(); Reset(); }
                catch { }
            }
            List<object> skills = new List<object>();
            if (b.Skills != null)
            {
                foreach (SkillSetup s in b.Skills)
                {
                    string sid = GemId(s.Skill);
                    if (sid == null) { r.Missing.Add("스킬 " + s.Skill); continue; }
                    if (sid.IndexOf("PlayerDefault", StringComparison.OrdinalIgnoreCase) >= 0) continue; // 무기 기본 공격은 젬이 아님
                    Dictionary<string, object> o = new Dictionary<string, object>();
                    o["id"] = sid;
                    List<string> info = new List<string>();
                    if (s.LevelMode == "고정" && s.Level > 0) info.Add("Lv" + s.Level + " 고정 (레벨 올리지 않기)");
                    else if (s.LevelMode == "최대") info.Add("최대 레벨까지");
                    if (!string.IsNullOrEmpty(s.Set)) info.Add("무기 세트 " + s.Set);
                    if (!string.IsNullOrEmpty(s.Note)) info.Add(Text(s.Note));
                    if (info.Count > 0) o["additional_text"] = string.Join("\n", info.ToArray());
                    List<object> sup = new List<object>();
                    if (s.Supports != null)
                    {
                        foreach (string su in s.Supports)
                        {
                            string id = GemId(su);
                            if (id == null) { r.Missing.Add("보조 젬 " + su); continue; }
                            sup.Add(id);
                            r.Supports++;
                        }
                    }
                    if (sup.Count > 0) o["support_skills"] = sup;
                    skills.Add(o);
                }
            }
            if (skills.Count > 0) build["skills"] = skills;
            r.Skills = skills.Count;

            // 장비: 부위별로 가장 중요한 고유 1개, 나머지는 설명에
            List<object> slots = new List<object>();
            if (b.Gear != null)
            {
                List<GearEntry> gear = new List<GearEntry>(b.Gear);
                gear.Sort(delegate(GearEntry x, GearEntry y) { return TierRank(x.Tier).CompareTo(TierRank(y.Tier)); });
                Dictionary<string, int> used = new Dictionary<string, int>();
                foreach (GearEntry g in gear)
                {
                    if (TierRank(g.Tier) >= 4) continue; // 선택·사치는 빼기
                    string inv = InventoryId(g.Slot, used);
                    if (inv == null) continue;
                    Dictionary<string, object> o = new Dictionary<string, object>();
                    o["inventory_id"] = inv;
                    List<string> info = new List<string>();
                    if (g.IsUnique)
                    {
                        o["unique_name"] = g.Unique;
                        info.Add(Names.Ko(g.Unique) + (string.IsNullOrEmpty(g.Tier) ? "" : " (" + g.Tier + ")"));
                    }
                    else if (!string.IsNullOrEmpty(g.Tier)) info.Add("레어 (" + g.Tier + ")");
                    if (!string.IsNullOrEmpty(g.Stats)) info.Add(Text(g.Stats));
                    if (!string.IsNullOrEmpty(g.Note)) info.Add(Text(g.Note));
                    if (info.Count > 0) o["additional_text"] = string.Join("\n", info.ToArray());
                    slots.Add(o);
                }
            }
            if (slots.Count > 0) build["inventory_slots"] = slots;
            r.Items = slots.Count;

            // 파일 쓰기
            string dir = PlannerDir;
            Directory.CreateDirectory(dir);
            string file = SafeName(build["name"].ToString()) + ".build";
            string path = Path.Combine(dir, file);
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            string json = PobImporter.PrettyJson(js.Serialize(build));
            string tmp = path + ".new";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            r.Path = path;
            return r;
        }

        private static string SafeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().TrimEnd('.');
            return name.Length == 0 ? "PoE2BuildGuide" : name;
        }
    }
}
