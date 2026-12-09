using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PoE2BuildGuide
{
    internal class GeoNode
    {
        public int Id;
        public float X, Y;
        public char Type;        // S 작은, N 주요, K 키스톤, J 주얼 홈, C 직업 시작, A/a 전직 주요/작은, M/O 전직 선택, s 전직 시작
        public string Asc = "";  // 전직 이름 (일반 노드는 빈칸)
        public string Name = "";
        public string Stats = "";
    }

    // 패시브 트리 그림용 좌표·연결 (data\tree\{버전}.geo)
    internal class TreeGeo
    {
        public Dictionary<int, GeoNode> Nodes = new Dictionary<int, GeoNode>();
        public List<int[]> Edges = new List<int[]>();

        private static readonly Dictionary<string, TreeGeo> cache = new Dictionary<string, TreeGeo>();

        public static string Dir { get { return Path.Combine(Path.Combine(Settings.BaseDir, "data"), "tree"); } }

        // 없으면 PoB 저장소의 tree.json을 받아 만들어 둠. 실패하면 null
        public static TreeGeo Get(string version, Action<string> status)
        {
            if (string.IsNullOrEmpty(version)) version = "0_5";
            lock (cache)
            {
                TreeGeo g;
                if (cache.TryGetValue(version, out g)) return g;
                string path = Path.Combine(Dir, version + ".geo");
                if (!File.Exists(path))
                {
                    try
                    {
                        if (status != null) status("패시브 트리 그림 데이터(" + version + ") 받는 중...");
                        Directory.CreateDirectory(Dir);
                        File.WriteAllText(path, BuildGeoText(TreeData.DownloadTreeJson(version)), new UTF8Encoding(false));
                    }
                    catch { return null; }
                }
                g = Load(path);
                if (g != null) cache[version] = g;
                return g;
            }
        }

        private static TreeGeo Load(string path)
        {
            TreeGeo g = new TreeGeo();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length >= 8 && p[0] == "N")
                {
                    GeoNode n = new GeoNode();
                    if (!int.TryParse(p[1], out n.Id)) continue;
                    n.X = float.Parse(p[2], CultureInfo.InvariantCulture);
                    n.Y = float.Parse(p[3], CultureInfo.InvariantCulture);
                    n.Type = p[4].Length > 0 ? p[4][0] : 'S';
                    n.Asc = p[5];
                    n.Name = p[6];
                    n.Stats = p[7];
                    g.Nodes[n.Id] = n;
                }
                else if (p.Length >= 3 && p[0] == "E")
                {
                    int a, b;
                    if (int.TryParse(p[1], out a) && int.TryParse(p[2], out b)) g.Edges.Add(new int[] { a, b });
                }
            }
            return g.Nodes.Count > 100 ? g : null;
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        // PoB tree.json → geo 텍스트. 위치 = 그룹 좌표 + 궤도 반지름·각도 (PoB PassiveTree.lua와 같은 계산)
        public static string BuildGeoText(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = js.DeserializeObject(json) as Dictionary<string, object>;
            Dictionary<string, object> nodes = J.Obj(root, "nodes");
            Dictionary<string, object> constants = J.Obj(root, "constants");
            List<object> groups = new List<object>();
            object gobj = J.Get(root, "groups");
            Dictionary<string, object> gdict = gobj as Dictionary<string, object>;
            if (gdict == null) foreach (object o in J.Arr(gobj)) groups.Add(o);

            List<double> radii = new List<double>();
            foreach (object r in J.Arr(J.Get(constants, "orbitRadii"))) radii.Add(Convert.ToDouble(r, CultureInfo.InvariantCulture));
            List<List<double>> angles = new List<List<double>>();
            foreach (object orb in J.Arr(J.Get(constants, "orbitAnglesByOrbit")))
            {
                List<double> l = new List<double>();
                foreach (object a in J.Arr(orb)) l.Add(Convert.ToDouble(a, CultureInfo.InvariantCulture));
                angles.Add(l);
            }
            if (nodes == null || radii.Count == 0 || angles.Count == 0) throw new Exception("tree.json 형식이 다름");

            StringBuilder sb = new StringBuilder();
            HashSet<int> kept = new HashSet<int>();
            Dictionary<int, string> ascOf = new Dictionary<int, string>();
            Dictionary<int, double[]> posOf = new Dictionary<int, double[]>();
            foreach (KeyValuePair<string, object> kv in nodes)
            {
                Dictionary<string, object> n = kv.Value as Dictionary<string, object>;
                int id;
                if (n == null || !int.TryParse(kv.Key, out id)) continue;
                if (J.Bool(n, "isOnlyImage")) continue;
                object gref = J.Get(n, "group");
                if (gref == null) continue;
                Dictionary<string, object> grp = null;
                int gi = Convert.ToInt32(gref, CultureInfo.InvariantCulture);
                if (gdict != null) grp = J.Obj(gdict, gi.ToString());
                else if (gi >= 1 && gi <= groups.Count) grp = groups[gi - 1] as Dictionary<string, object>; // 배열은 Lua식 1부터
                if (grp == null) continue;
                int orbit = J.Int(n, "orbit", 0), idx = J.Int(n, "orbitIndex", 0);
                if (orbit < 0 || orbit >= radii.Count || orbit >= angles.Count || idx < 0 || idx >= angles[orbit].Count) continue;
                double ang = angles[orbit][idx], r = radii[orbit];
                double x = J.Dbl(grp, "x", 0) + Math.Sin(ang) * r;
                double y = J.Dbl(grp, "y", 0) - Math.Cos(ang) * r;

                string asc = J.Str(n, "ascendancyName") ?? "";
                char ty;
                if (J.Bool(n, "isAscendancyStart")) ty = 's';
                else if (J.Get(n, "classesStart") != null) ty = 'C';
                else if (J.Bool(n, "isKeystone")) ty = 'K';
                else if (J.Bool(n, "isJewelSocket")) ty = 'J';
                else if (asc.Length > 0 && J.Bool(n, "isMultipleChoice")) ty = 'M';
                else if (asc.Length > 0 && J.Bool(n, "isMultipleChoiceOption")) ty = 'O';
                else if (asc.Length > 0) ty = J.Bool(n, "isNotable") ? 'A' : 'a';
                else if (J.Bool(n, "isNotable")) ty = 'N';
                else ty = 'S';

                List<string> stats = new List<string>();
                foreach (object s in J.Arr(J.Get(n, "stats"))) stats.Add(Clean(Convert.ToString(s)));
                sb.Append("N\t").Append(id).Append('\t')
                  .Append(x.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(y.ToString("0.#", CultureInfo.InvariantCulture)).Append('\t')
                  .Append(ty).Append('\t').Append(Clean(asc)).Append('\t')
                  .Append(Clean(J.Str(n, "name"))).Append('\t').Append(string.Join(" / ", stats.ToArray())).Append('\n');
                kept.Add(id);
                ascOf[id] = asc;
                posOf[id] = new[] { x, y };
            }
            // 연결선 (같은 영역끼리만, 중복 제거)
            HashSet<long> seen = new HashSet<long>();
            foreach (KeyValuePair<string, object> kv in nodes)
            {
                Dictionary<string, object> n = kv.Value as Dictionary<string, object>;
                int a;
                if (n == null || !int.TryParse(kv.Key, out a) || !kept.Contains(a)) continue;
                foreach (object co in J.Arr(J.Get(n, "connections")))
                {
                    Dictionary<string, object> c = co as Dictionary<string, object>;
                    int b = c != null ? J.Int(c, "id", -1) : -1;
                    if (b < 0 || !kept.Contains(b) || ascOf[a] != ascOf[b]) continue;
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (!seen.Add(key)) continue;
                    double dx = posOf[a][0] - posOf[b][0], dy = posOf[a][1] - posOf[b][1];
                    if (dx * dx + dy * dy > 3000.0 * 3000.0) continue; // 그림에 안 쓰는 먼 연결
                    sb.Append("E\t").Append(a).Append('\t').Append(b).Append('\n');
                }
            }
            if (kept.Count < 100) throw new Exception("노드가 너무 적음");
            return sb.ToString();
        }
    }
}
