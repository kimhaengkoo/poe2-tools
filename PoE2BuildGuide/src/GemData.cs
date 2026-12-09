using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace PoE2BuildGuide
{
    internal class GemInfo
    {
        public string Name;       // 영문 이름 (예: "Rage II")
        public bool Support;
        public int Tier;          // 스킬: 최소 젬 레벨 / 보조: 필요한 미가공 보조 젬 레벨 (0 = 특수, 드랍 전용)
        public int MaxLevel;      // 스킬 최대 레벨(보통 20), 보조는 1
    }

    // 젬 단계·최소/최대 레벨 (Path of Building Gems.lua에서 추출, data\gems.tsv)
    internal static class GemData
    {
        private static Dictionary<string, GemInfo> gems;

        // 젬 레벨별 필요 캐릭터 레벨 (PoE2 모든 스킬 젬 공통 표)
        private static readonly int[] ReqLevel = { 0, 3, 6, 10, 14, 18, 22, 26, 31, 36, 41, 46, 52, 58, 64, 66, 72, 78, 84, 90 };

        private static string FilePath { get { return Path.Combine(Path.Combine(Settings.BaseDir, "data"), "gems.tsv"); } }

        public static void Reset() { gems = null; }

        private static Dictionary<string, GemInfo> All
        {
            get
            {
                if (gems != null) return gems;
                Dictionary<string, GemInfo> d = new Dictionary<string, GemInfo>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string[] p = line.Split('\t');
                        if (p.Length < 4) continue;
                        GemInfo g = new GemInfo();
                        g.Name = p[0];
                        g.Support = p[1] == "S";
                        int.TryParse(p[2], out g.Tier);
                        int.TryParse(p[3], out g.MaxLevel);
                        if (!d.ContainsKey(g.Name)) d[g.Name] = g;
                    }
                }
                catch { }
                gems = d;
                return d;
            }
        }

        public static GemInfo Get(string name)
        {
            GemInfo g;
            return name != null && All.TryGetValue(name, out g) ? g : null;
        }

        // "Rage" → Rage I, Rage II, Rage III (있는 단계만)
        public static List<GemInfo> Tiers(string baseName)
        {
            List<GemInfo> l = new List<GemInfo>();
            foreach (string t in new[] { " I", " II", " III" })
            {
                GemInfo g = Get(baseName + t);
                if (g != null) l.Add(g);
            }
            return l;
        }

        // 젬 레벨 → 필요 캐릭터 레벨
        public static int CharLevelFor(int gemLevel)
        {
            if (gemLevel < 1) return 0;
            if (gemLevel > ReqLevel.Length) return ReqLevel[ReqLevel.Length - 1];
            return ReqLevel[gemLevel - 1];
        }

        public static string Roman(string name)
        {
            foreach (string t in new[] { " III", " II", " I" }) if (name.EndsWith(t)) return t.Trim();
            return "";
        }

        // ---------------- PoB 저장소에서 갱신 ----------------

        private static readonly Regex BlockRx = new Regex(@"\n\t\[""[^""]+""\] = \{(.*?)\n\t\},", RegexOptions.Singleline | RegexOptions.Compiled);

        private static string Field(string block, string key)
        {
            Match m = Regex.Match(block, @"\n\t\t" + key + @" = (""?)([^"",\n]*)\1,");
            return m.Success ? m.Groups[2].Value : null;
        }

        // Gems.lua 받아서 gems.tsv 다시 만들기. 성공하면 젬 개수
        public static int UpdateFromPoB()
        {
            string url = "https://raw.githubusercontent.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/dev/src/Data/Gems.lua";
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "PoE2BuildGuide/1.0 (personal tool)";
            req.Timeout = 60000;
            req.ReadWriteTimeout = 60000;
            string lua;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                lua = sr.ReadToEnd().Replace("\r\n", "\n");

            StringBuilder sb = new StringBuilder();
            StringBuilder ids = new StringBuilder(); // 게임 빌드 플래너용: 이름 → 게임 ID (gem_ids.tsv)
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in BlockRx.Matches(lua))
            {
                string b = m.Groups[1].Value;
                string name = Field(b, "name"), tier = Field(b, "Tier");
                Match km = Regex.Match(m.Value, @"\[""([^""]+)""\] = \{");
                if (!string.IsNullOrEmpty(name) && km.Success && seenIds.Add(name))
                    ids.Append(name).Append('\t').Append(km.Groups[1].Value).Append('\t').Append(Field(b, "gemFamily") ?? "").Append('\n');
                if (string.IsNullOrEmpty(name) || tier == null || !seen.Add(name)) continue;
                string type = Field(b, "gemType") == "Support" ? "S" : "A";
                string max = Field(b, "naturalMaxLevel") ?? "20";
                sb.Append(name).Append('\t').Append(type).Append('\t').Append(tier).Append('\t').Append(max).Append('\n');
            }
            if (seen.Count < 100) throw new Exception("Gems.lua 형식이 바뀌었을 수 있음 (젬 " + seen.Count + "개)");
            string tmp = FilePath + ".new";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
            if (seenIds.Count >= 100)
            {
                string idPath = BuildExport.GemIdsPath, idTmp = idPath + ".new";
                File.WriteAllText(idTmp, ids.ToString(), new UTF8Encoding(false));
                if (File.Exists(idPath)) File.Delete(idPath);
                File.Move(idTmp, idPath);
            }
            Reset();
            BuildExport.Reset();
            return seen.Count;
        }
    }
}
