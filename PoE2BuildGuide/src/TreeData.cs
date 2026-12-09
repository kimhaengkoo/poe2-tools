using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace PoE2BuildGuide
{
    internal class TreeNode
    {
        public int Id;
        public char Type;        // K=키스톤, N=주요 노드, A=전직 주요, O=전직 선택지, M=전직 선택(상위), a=전직 작은 노드
        public string Name;
        public string Ascendancy;
        public string Stats;
    }

    // 패시브 트리 노드 이름 (Path of Building 트리 데이터에서 추출, data\tree\{버전}.tsv)
    internal static class TreeData
    {
        private static readonly Dictionary<string, Dictionary<int, TreeNode>> cache = new Dictionary<string, Dictionary<int, TreeNode>>();

        private static string Dir { get { return Path.Combine(Path.Combine(Settings.BaseDir, "data"), "tree"); } }

        // 버전(예: "0_5")의 노드 표. 파일이 없으면 PoB 저장소에서 tree.json을 받아 만들어 둠. 실패하면 빈 표
        public static Dictionary<int, TreeNode> Get(string version, Action<string> status)
        {
            if (string.IsNullOrEmpty(version)) version = "0_5";
            lock (cache)
            {
                Dictionary<int, TreeNode> d;
                if (cache.TryGetValue(version, out d)) return d;
                string path = Path.Combine(Dir, version + ".tsv");
                if (!File.Exists(path))
                {
                    try
                    {
                        if (status != null) status("패시브 트리 데이터(" + version + ") 받는 중...");
                        Directory.CreateDirectory(Dir);
                        BuildTsv(version, path);
                    }
                    catch { }
                }
                d = new Dictionary<int, TreeNode>();
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string[] p = line.Split('\t');
                        int id;
                        if (p.Length < 5 || !int.TryParse(p[0], out id) || p[1].Length == 0) continue;
                        TreeNode n = new TreeNode();
                        n.Id = id;
                        n.Type = p[1][0];
                        n.Name = p[2];
                        n.Ascendancy = p[3];
                        n.Stats = p[4];
                        d[id] = n;
                    }
                }
                cache[version] = d;
                return d;
            }
        }

        // PoB(PoE2) 저장소의 tree.json → 이름 있는 키스톤/주요/전직 노드만 tsv로
        // PoB(PoE2) 저장소의 트리 데이터 받기 (한 번 받으면 몇 분간 재사용)
        private static string lastJsonVersion, lastJson;

        public static string DownloadTreeJson(string version)
        {
            lock (cache)
            {
                if (lastJsonVersion == version && lastJson != null) return lastJson;
            }
            string url = "https://raw.githubusercontent.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/dev/src/TreeData/" + version + "/tree.json";
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "PoE2BuildGuide/1.0 (personal tool)";
            req.Timeout = 60000;
            req.ReadWriteTimeout = 60000;
            string json;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                json = sr.ReadToEnd();
            lock (cache)
            {
                lastJsonVersion = version;
                lastJson = json;
            }
            return json;
        }

        private static void BuildTsv(string version, string path)
        {
            string json = DownloadTreeJson(version);

            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = js.DeserializeObject(json) as Dictionary<string, object>;
            Dictionary<string, object> nodes = J.Obj(root, "nodes");
            if (nodes == null) throw new Exception("tree.json 형식이 다름");

            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, object> kv in nodes)
            {
                Dictionary<string, object> n = kv.Value as Dictionary<string, object>;
                string name = J.Str(n, "name");
                if (n == null || string.IsNullOrEmpty(name)) continue;
                string asc = J.Str(n, "ascendancyName") ?? "";
                char ty;
                if (J.Bool(n, "isKeystone")) ty = 'K';
                else if (asc.Length > 0 && J.Bool(n, "isMultipleChoice")) ty = 'M';
                else if (asc.Length > 0 && J.Bool(n, "isMultipleChoiceOption")) ty = 'O';
                else if (asc.Length > 0 && J.Bool(n, "isNotable")) ty = 'A';
                else if (asc.Length > 0) ty = 'a';
                else if (J.Bool(n, "isNotable")) ty = 'N';
                else continue;
                List<string> stats = new List<string>();
                foreach (object s in J.Arr(J.Get(n, "stats"))) stats.Add(Clean(Convert.ToString(s)));
                sb.Append(kv.Key).Append('\t').Append(ty).Append('\t').Append(Clean(name)).Append('\t')
                  .Append(Clean(asc)).Append('\t').Append(string.Join(" / ", stats.ToArray())).Append('\n');
            }
            if (sb.Length < 1000) throw new Exception("노드가 너무 적음");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
