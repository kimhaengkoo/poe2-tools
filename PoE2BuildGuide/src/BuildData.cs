using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PoE2BuildGuide
{
    // builds\*.json 구조. 아이템·젬 이름은 영문(refName)으로 적고, 화면에는 한글로 바꿔 표시
    public class LinkInfo
    {
        public string Title { get; set; }
        public string Url { get; set; }
    }

    public class AscNode
    {
        public int Order { get; set; }
        public string Name { get; set; }
        public string Effect { get; set; }
        public string Note { get; set; }
    }

    public class PassiveKey
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public string Note { get; set; }
    }

    public class PassiveInfo
    {
        public string Points { get; set; }
        public string TreeVersion { get; set; }     // 트리 그림용: PoB 트리 버전 (예: "0_5")
        public string AscendClass { get; set; }     // 전직 영문 이름 (예: "Gemling Legionnaire")
        public List<int> Nodes { get; set; }        // 찍은 노드 번호 (메인 + 무기 세트 + 전직)
        public List<int> WeaponSet1 { get; set; }
        public List<int> WeaponSet2 { get; set; }
        public string TreeSource { get; set; }      // 트리를 가져온 PoB 링크
        public List<SocketJewel> Jewels { get; set; } // 트리 주얼 홈에 꽂은 주얼
        public List<PassiveKey> Keys { get; set; }
        public List<string> Notes { get; set; }
        public List<LinkInfo> Links { get; set; }
    }

    public class SocketJewel
    {
        public int Index { get; set; }          // 번호 (트리 그림·장비 표의 "주얼 N")
        public int Node { get; set; }           // 주얼 홈 노드 번호
        public string Name { get; set; }        // 표시 이름 (한글)
        public string Rarity { get; set; }      // 고유 | 레어 | 마법 | 일반
        public string Unique { get; set; }      // 고유 주얼 영문 이름 (시세 조회용)
        public List<string> Mods { get; set; }  // 옵션 (한글)
    }

    public class SkillSetup
    {
        public string Skill { get; set; }
        public string LevelMode { get; set; }   // "최대" = 최대 레벨까지 올리기, "고정" = Level에서 멈춤, 비우면 표시만
        public int Level { get; set; }          // LevelMode가 "고정"일 때의 레벨
        public string Set { get; set; }
        public List<string> Supports { get; set; }
        public string Note { get; set; }
    }

    public class GearEntry
    {
        public string Slot { get; set; }
        public string Unique { get; set; }   // 고유 아이템 영문 이름. 비어 있으면 레어 부위
        public string Tier { get; set; }     // 핵심 | 추천 | 후반 | 선택 | 사치 | 레어
        public string Stats { get; set; }
        public string Note { get; set; }

        [ScriptIgnore]
        public bool IsUnique { get { return !string.IsNullOrEmpty(Unique); } }
    }

    public class BuildGuide
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string NameEn { get; set; }
        public string Version { get; set; }
        public string ClassName { get; set; }
        public string Updated { get; set; }
        public string Summary { get; set; }
        public List<string> Pros { get; set; }
        public List<string> Cons { get; set; }
        public List<string> Mechanics { get; set; }
        public List<AscNode> Ascendancy { get; set; }
        public PassiveInfo Passives { get; set; }
        public List<SkillSetup> Skills { get; set; }
        public List<GearEntry> Gear { get; set; }
        public List<string> RotationClear { get; set; }
        public List<string> RotationBoss { get; set; }
        public List<string> Leveling { get; set; }
        public List<LinkInfo> Sources { get; set; }
        public List<string> Notes { get; set; }      // PoB 메모 등 자유 메모

        [ScriptIgnore]
        public string FileName;

        [ScriptIgnore]
        public string Title
        {
            get { return Name + "  [" + Version + "]"; }
        }

        private void FillDefaults()
        {
            if (Pros == null) Pros = new List<string>();
            if (Cons == null) Cons = new List<string>();
            if (Mechanics == null) Mechanics = new List<string>();
            if (Ascendancy == null) Ascendancy = new List<AscNode>();
            if (Passives == null) Passives = new PassiveInfo();
            if (Passives.Keys == null) Passives.Keys = new List<PassiveKey>();
            if (Passives.Notes == null) Passives.Notes = new List<string>();
            if (Passives.Links == null) Passives.Links = new List<LinkInfo>();
            if (Passives.Nodes == null) Passives.Nodes = new List<int>();
            if (Passives.WeaponSet1 == null) Passives.WeaponSet1 = new List<int>();
            if (Passives.WeaponSet2 == null) Passives.WeaponSet2 = new List<int>();
            if (Passives.Jewels == null) Passives.Jewels = new List<SocketJewel>();
            foreach (SocketJewel j in Passives.Jewels) if (j.Mods == null) j.Mods = new List<string>();
            if (Skills == null) Skills = new List<SkillSetup>();
            foreach (SkillSetup s in Skills) if (s.Supports == null) s.Supports = new List<string>();
            if (Gear == null) Gear = new List<GearEntry>();
            if (RotationClear == null) RotationClear = new List<string>();
            if (RotationBoss == null) RotationBoss = new List<string>();
            if (Leveling == null) Leveling = new List<string>();
            if (Sources == null) Sources = new List<LinkInfo>();
            if (Notes == null) Notes = new List<string>();
            if (Name == null) Name = Path.GetFileNameWithoutExtension(FileName ?? "빌드");
            if (Version == null) Version = "";
        }

        public static string Dir
        {
            get { return Path.Combine(Settings.BaseDir, "builds"); }
        }

        // builds 폴더의 모든 json 읽기. 깨진 파일은 errors에 모음
        public static List<BuildGuide> LoadAll(List<string> errors)
        {
            List<BuildGuide> list = new List<BuildGuide>();
            if (!Directory.Exists(Dir)) return list;
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            string[] files = Directory.GetFiles(Dir, "*.json");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                try
                {
                    BuildGuide b = js.Deserialize<BuildGuide>(File.ReadAllText(f, Encoding.UTF8));
                    if (b == null) continue;
                    b.FileName = f;
                    b.FillDefaults();
                    list.Add(b);
                }
                catch (Exception ex)
                {
                    errors.Add(Path.GetFileName(f) + ": " + ex.Message);
                }
            }
            return list;
        }
    }

    // 영문 이름 → 한글 이름 (EE2 데이터 이용)
    internal static class Names
    {
        public static string Ko(string refName)
        {
            if (string.IsNullOrEmpty(refName)) return "";
            LangData ko;
            try { ko = LangData.Get("ko"); }
            catch { return refName; }
            ItemDef d;
            if (ko.UniquesByRef.TryGetValue(refName, out d)) return d.Name;
            if (ko.BasesByRef.TryGetValue(refName, out d)) return d.Name;
            // 보조 젬은 "Rage I/II/III"처럼 단계가 붙어 있음 → 단계 빼고 이름만
            foreach (string tier in new[] { " I", " II", " III" })
            {
                if (ko.BasesByRef.TryGetValue(refName + tier, out d))
                {
                    string n = d.Name;
                    return n.EndsWith(tier) ? n.Substring(0, n.Length - tier.Length) : n;
                }
            }
            return refName;
        }

        // "한글 (English)" — 한글이 없으면 영문만
        public static string Both(string refName)
        {
            string k = Ko(refName);
            if (k == refName) return refName;
            return k + " (" + refName + ")";
        }
    }
}
