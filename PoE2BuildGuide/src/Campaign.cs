using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace PoE2BuildGuide
{
    // ---------------- 액트 진행 가이드 (guides\campaign.txt) ----------------
    // 막(액트) 안의 @ 줄 하나가 한 단계. 위에서 아래 순서대로 진행

    internal class CampaignLine
    {
        public char Kind;   // '-' 할 일, '+' 선택, '*' 영구 보상, '!' 주의
        public string Text;
    }

    internal class CampaignStep
    {
        public string Id = "";
        public string Ko = "", En = "";
        public int Level;
        public bool Waypoint;
        public bool Auto;   // 자동 데이터로 만든 단계 (설명 없음)
        public List<CampaignLine> Lines = new List<CampaignLine>();
    }

    internal class CampaignAct
    {
        public string Name = "";
        public bool Auto;
        public List<CampaignStep> Steps = new List<CampaignStep>();
    }

    internal class CampaignGuide
    {
        public List<CampaignAct> Acts = new List<CampaignAct>();
        public string Error;
        public CampaignAuto AutoData;

        public static string FilePath
        {
            get { return Path.Combine(Path.Combine(Settings.BaseDir, "guides"), "campaign.txt"); }
        }

        public static CampaignGuide Load()
        {
            CampaignGuide g = new CampaignGuide();
            try
            {
                if (!File.Exists(FilePath)) g.Error = "guides\\campaign.txt 파일이 없습니다.";
                else
                {
                    CampaignAct act = null;
                    CampaignStep step = null;
                    foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line[0] == ';') continue;
                        if (line[0] == '[' && line.EndsWith("]"))
                        {
                            act = new CampaignAct();
                            act.Name = line.Substring(1, line.Length - 2).Trim();
                            g.Acts.Add(act);
                            step = null;
                            continue;
                        }
                        if (line[0] == '@')
                        {
                            if (act == null) { act = new CampaignAct(); act.Name = "기타"; g.Acts.Add(act); }
                            string[] p = line.Substring(1).Split('|');
                            step = new CampaignStep();
                            step.Id = p[0].Trim();
                            step.Ko = p.Length > 1 ? p[1].Trim() : "";
                            step.En = p.Length > 2 ? p[2].Trim() : "";
                            if (p.Length > 3) int.TryParse(p[3].Trim(), out step.Level);
                            step.Waypoint = p.Length > 4 && p[4].Trim().ToUpperInvariant() == "O";
                            act.Steps.Add(step);
                            continue;
                        }
                        if (step != null && "-+*!>?".IndexOf(line[0]) >= 0)
                        {
                            CampaignLine cl = new CampaignLine();
                            cl.Kind = line[0] == '>' ? '-' : line[0];
                            cl.Text = line.Substring(1).Trim();
                            step.Lines.Add(cl);
                        }
                    }
                }
            }
            catch (Exception ex) { g.Error = "campaign.txt 읽기 실패: " + ex.Message; }

            // 자동 데이터(PoB): 지역 레벨을 최신으로 맞추고, 가이드에 없는 막(예: 1.0 새 막)은 자동으로 추가
            g.AutoData = CampaignAuto.Load();
            g.ApplyAuto();
            return g;
        }

        private void ApplyAuto()
        {
            CampaignAuto a = AutoData;
            if (a == null || a.Zones.Count == 0) return;
            HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CampaignAct act in Acts)
                foreach (CampaignStep s in act.Steps)
                {
                    known.Add(s.Id);
                    AutoZone z;
                    if (a.Zones.TryGetValue(s.Id, out z) && z.Level > 0) s.Level = z.Level;
                }
            // 가이드에 하나도 없는 지역 묶음(G5, G6처럼 ID 앞부분이 같은 지역들)만 막 번호별로 추가
            // (PoB 데이터에서 막간 지역 P1~P3도 6막 번호라서, 막 번호만 보면 1.0의 6장이 빠짐)
            HashSet<string> knownFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in known) knownFamilies.Add(Family(id));
            SortedDictionary<int, List<AutoZone>> byAct = new SortedDictionary<int, List<AutoZone>>();
            foreach (AutoZone z in a.Order)
            {
                if (known.Contains(z.Id) || knownFamilies.Contains(Family(z.Id))) continue;
                List<AutoZone> l;
                if (!byAct.TryGetValue(z.Act, out l)) { l = new List<AutoZone>(); byAct[z.Act] = l; }
                l.Add(z);
            }
            foreach (KeyValuePair<int, List<AutoZone>> kv in byAct)
            {
                CampaignAct act = new CampaignAct();
                act.Auto = true;
                act.Name = kv.Key + "장 (자동 데이터 · 진행 설명 없음)";
                foreach (AutoZone z in kv.Value)
                {
                    CampaignStep s = new CampaignStep();
                    s.Auto = true;
                    s.Id = z.Id;
                    s.En = z.Name;
                    s.Ko = TreeKo.HasHangul(z.Name) ? z.Name : z.Name;
                    s.Level = z.Level;
                    s.Waypoint = false;
                    if (z.Bosses.Count > 0)
                    {
                        CampaignLine b = new CampaignLine();
                        b.Kind = '-';
                        b.Text = "보스: " + string.Join(", ", z.Bosses.ToArray());
                        s.Lines.Add(b);
                    }
                    act.Steps.Add(s);
                }
                Acts.Add(act);
            }
        }

        // 지역에서 받는 영구 보상 (자동 데이터, 영문 지역 이름 기준)
        // 지역 ID 묶음: "G6_2" → "G6", "P1_Town" → "P1"
        private static string Family(string id)
        {
            Match m = Regex.Match(id ?? "", @"^[A-Za-z]+\d+");
            return m.Success ? m.Value : (id ?? "");
        }

        public List<string> RewardsFor(CampaignStep s)
        {
            List<string> r = new List<string>();
            if (AutoData == null) return r;
            // 같은 지역이 여러 단계로 나오면(마을 재방문 등) 마지막 단계에만 표시
            CampaignStep last = null;
            foreach (CampaignAct a in Acts)
                foreach (CampaignStep t in a.Steps)
                    if (string.Equals(t.Id, s.Id, StringComparison.OrdinalIgnoreCase)) last = t;
            if (last != null && last != s) return r;
            AutoZone z;
            string area = s.En;
            if (AutoData.Zones.TryGetValue(s.Id, out z)) area = z.Name;
            foreach (AutoReward q in AutoData.Rewards)
                if (Norm(q.Area) == Norm(area))
                {
                    string ko;
                    string stat;
                    Match wm = Regex.Match(q.Stat, @"^\+(\d+) Weapon Set Passive Skill Points?$", RegexOptions.IgnoreCase);
                    Match mm = Regex.Match(q.Stat, @"^(\d+)% increased Maximum (Mana|Life)$", RegexOptions.IgnoreCase);
                    if (wm.Success) stat = "무기 세트 패시브 +" + wm.Groups[1].Value;
                    else if (mm.Success) stat = "최대 " + (mm.Groups[2].Value.ToLowerInvariant() == "mana" ? "마나" : "생명력") + " " + mm.Groups[1].Value + "% 증가";
                    else stat = ModTranslator.TryKorean(q.Stat, out ko) ? ko.Replace("\n", " ") : TreeKo.StatsText(q.Stat, " / ");
                    r.Add(stat + (q.Info.Length > 0 ? "  (" + q.Info + ")" : ""));
                }
            return r;
        }

        private static string Norm(string n)
        {
            n = (n ?? "").Trim().ToLowerInvariant();
            if (n.StartsWith("the ")) n = n.Substring(4);
            return n;
        }

        public List<string> BossesFor(CampaignStep s)
        {
            AutoZone z;
            if (AutoData != null && AutoData.Zones.TryGetValue(s.Id, out z)) return z.Bosses;
            return new List<string>();
        }
    }

    // ---------------- 자동 데이터 (Path of Building 저장소의 WorldAreas.lua / QuestRewards.lua) ----------------
    // [데이터 갱신]을 누르면 새 버전이 있을 때 받아서 data\campaign_auto.tsv 로 저장

    internal class AutoZone
    {
        public string Id = "", Name = "";
        public int Act, Level;
        public List<string> Bosses = new List<string>();
    }

    internal class AutoReward
    {
        public int Act;
        public string Area = "", Info = "", Stat = "";
    }

    internal class CampaignAuto
    {
        public Dictionary<string, AutoZone> Zones = new Dictionary<string, AutoZone>(StringComparer.OrdinalIgnoreCase);
        public List<AutoZone> Order = new List<AutoZone>();
        public List<AutoReward> Rewards = new List<AutoReward>();
        public string Date = "";

        private const string RawBase = "https://raw.githubusercontent.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/dev/src/Data/";

        public static string FilePath
        {
            get { return Path.Combine(Path.Combine(Settings.BaseDir, "data"), "campaign_auto.tsv"); }
        }

        public static CampaignAuto Load()
        {
            CampaignAuto a = new CampaignAuto();
            try
            {
                if (!File.Exists(FilePath)) return a;
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    string[] p = line.Split('\t');
                    if (p[0] == "D" && p.Length > 1) a.Date = p[1];
                    else if (p[0] == "Z" && p.Length >= 5)
                    {
                        AutoZone z = new AutoZone();
                        z.Id = p[1];
                        int.TryParse(p[2], out z.Act);
                        int.TryParse(p[3], out z.Level);
                        z.Name = p[4];
                        if (p.Length > 5 && p[5].Length > 0) z.Bosses.AddRange(p[5].Split(';'));
                        if (!a.Zones.ContainsKey(z.Id)) { a.Zones[z.Id] = z; a.Order.Add(z); }
                    }
                    else if (p[0] == "R" && p.Length >= 5)
                    {
                        AutoReward r = new AutoReward();
                        int.TryParse(p[1], out r.Act);
                        r.Area = p[2];
                        r.Info = p[3];
                        r.Stat = p[4];
                        a.Rewards.Add(r);
                    }
                }
            }
            catch { }
            return a;
        }

        private static readonly Regex AreaRx = new Regex(@"worldAreas\[""([^""]+)""\] = \{(.*?)\n\}", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex RewardRx = new Regex(@"\{([^{}]*\[""Stat""\][^{}]*)\}", RegexOptions.Singleline | RegexOptions.Compiled);

        private static string Download(string file)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(RawBase + file);
            req.UserAgent = "PoE2BuildGuide/1.0 (personal tool)";
            req.Timeout = 60000;
            req.ReadWriteTimeout = 60000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd().Replace("\r\n", "\n");
        }

        // PoB에서 받아 campaign_auto.tsv 다시 만들기. 반환 = 지역 수
        public static int UpdateFromPoB()
        {
            return Build(Download("WorldAreas.lua"), Download("QuestRewards.lua"), DateTime.Now.ToString("yyyy-MM-dd"));
        }

        public static int Build(string areasLua, string rewardsLua, string date)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("# 캠페인 자동 데이터 (Path of Building PoE2 저장소 WorldAreas.lua / QuestRewards.lua 에서 생성). 직접 고치지 마세요\n");
            sb.Append("D\t" + date + "\n");
            int n = 0;
            foreach (Match m in AreaRx.Matches(areasLua))
            {
                string id = m.Groups[1].Value, b = m.Groups[2].Value;
                if (!Regex.IsMatch(id, @"^[GP]\d")) continue;                        // 캠페인 지역만 (G = 막, P = 막간)
                if (Regex.IsMatch(b, @"isMap = true") || Regex.IsMatch(b, @"isHideout = true")) continue;
                string name = Str(b, "baseName") ?? Str(b, "name") ?? id;
                string act = Num(b, "act") ?? "0", level = Num(b, "level") ?? "0";
                if (level == "0" || id.IndexOf("WorldMap", StringComparison.OrdinalIgnoreCase) >= 0) continue; // 지도 화면 같은 가짜 지역
                List<string> bosses = new List<string>();
                Match bm = Regex.Match(b, @"bossVarieties = \{(.*?)\}", RegexOptions.Singleline);
                if (bm.Success)
                    foreach (Match q in Regex.Matches(bm.Groups[1].Value, @"""([^""]+)"""))
                        bosses.Add(q.Groups[1].Value.Replace(";", ","));
                sb.Append("Z\t" + id + "\t" + act + "\t" + level + "\t" + Clean(name) + "\t" + string.Join(";", bosses.ToArray()) + "\n");
                n++;
            }
            foreach (Match m in RewardRx.Matches(rewardsLua))
            {
                string b = m.Groups[1].Value;
                string act = Num(b, @"\[""Act""\]") ?? "0";
                sb.Append("R\t" + act + "\t" + Clean(Str(b, @"\[""Area""\]") ?? "") + "\t" + Clean(Str(b, @"\[""Info""\]") ?? "") + "\t" + Clean(Str(b, @"\[""Stat""\]") ?? "") + "\n");
            }
            if (n == 0) throw new Exception("WorldAreas.lua 에서 캠페인 지역을 찾지 못함 (형식이 바뀌었을 수 있음)");
            string tmp = FilePath + ".new";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
            return n;
        }

        private static string Str(string b, string key)
        {
            Match m = Regex.Match(b, key + @"\s*=\s*""((?:[^""\\]|\\.)*)""");
            return m.Success ? m.Groups[1].Value.Replace("\\\"", "\"") : null;
        }

        private static string Num(string b, string key)
        {
            Match m = Regex.Match(b, key + @"\s*=\s*(\d+)");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace("\t", " ").Replace("\n", " ").Trim();
        }
    }
}
