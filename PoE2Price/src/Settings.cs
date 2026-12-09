using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PoE2Price
{
    // settings.ini (exe와 같은 폴더) 읽기/쓰기
    internal class Settings
    {
        public string Server = "kakao";      // kakao | ggg
        public string League = "";           // 비우면 자동 선택
        public string Status = "available";  // available(즉시+온라인) | securable(즉시) | online | any
        public int MinPercent = 90;          // 최솟값 = 내 수치 × MinPercent%
        public bool HideOnFocusLoss = true;
        public bool RestoreClipboard = true;
        public bool AnyWindow = false;       // true면 PoE가 아니어도 Alt+D 동작(테스트용)
        public int TimeoutSec = 8;
        public string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        public string Cookie = "";           // 필요할 때만: POESESSID=xxxx

        public static string BaseDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory; }
        }

        public static string FilePath
        {
            get { return Path.Combine(BaseDir, "settings.ini"); }
        }

        public string Host
        {
            get { return Server == "ggg" ? "www.pathofexile.com" : "poe.kakaogames.com"; }
        }

        public string ServerLabel
        {
            get { return Server == "ggg" ? "GGG" : "카카오"; }
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            if (!File.Exists(FilePath))
            {
                s.Save();
                return s;
            }
            Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                kv[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            string v;
            if (kv.TryGetValue("Server", out v)) s.Server = v.ToLowerInvariant() == "ggg" ? "ggg" : "kakao";
            if (kv.TryGetValue("League", out v)) s.League = v;
            if (kv.TryGetValue("Status", out v) && v.Length > 0) s.Status = v;
            if (kv.TryGetValue("MinPercent", out v)) int.TryParse(v, out s.MinPercent);
            if (kv.TryGetValue("HideOnFocusLoss", out v)) s.HideOnFocusLoss = ParseBool(v, true);
            if (kv.TryGetValue("RestoreClipboard", out v)) s.RestoreClipboard = ParseBool(v, true);
            if (kv.TryGetValue("AnyWindow", out v)) s.AnyWindow = ParseBool(v, false);
            if (kv.TryGetValue("TimeoutSec", out v)) int.TryParse(v, out s.TimeoutSec);
            if (kv.TryGetValue("UserAgent", out v) && v.Length > 0) s.UserAgent = v;
            if (kv.TryGetValue("Cookie", out v)) s.Cookie = v;
            if (s.MinPercent < 0 || s.MinPercent > 100) s.MinPercent = 90;
            if (s.TimeoutSec < 2) s.TimeoutSec = 8;
            return s;
        }

        private static bool ParseBool(string v, bool def)
        {
            v = v.Trim().ToLowerInvariant();
            if (v == "true" || v == "1" || v == "yes") return true;
            if (v == "false" || v == "0" || v == "no") return false;
            return def;
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[General]");
            sb.AppendLine("; 서버: kakao (poe.kakaogames.com) 또는 ggg (www.pathofexile.com)");
            sb.AppendLine("Server=" + Server);
            sb.AppendLine("; 리그 ID. 비우면 트레이 메뉴에서 고르거나 자동 선택");
            sb.AppendLine("League=" + League);
            sb.AppendLine("; available=즉시구매+온라인, securable=즉시구매만, online=온라인(직거래), any=오프라인 포함");
            sb.AppendLine("Status=" + Status);
            sb.AppendLine("; 옵션 최솟값 자동 입력 비율(%). 90이면 내 수치의 90% 이상으로 검색");
            sb.AppendLine("MinPercent=" + MinPercent);
            sb.AppendLine("; 시세창 밖을 클릭하면 자동으로 숨김");
            sb.AppendLine("HideOnFocusLoss=" + (HideOnFocusLoss ? "true" : "false"));
            sb.AppendLine("; Alt+D 후 원래 클립보드 내용 복원");
            sb.AppendLine("RestoreClipboard=" + (RestoreClipboard ? "true" : "false"));
            sb.AppendLine("; true면 PoE 창이 아니어도 Alt+D가 동작 (테스트용)");
            sb.AppendLine("AnyWindow=" + (AnyWindow ? "true" : "false"));
            sb.AppendLine("; 거래소 요청 제한 시간(초)");
            sb.AppendLine("TimeoutSec=" + TimeoutSec);
            sb.AppendLine("UserAgent=" + UserAgent);
            sb.AppendLine("; 거래소가 로그인을 요구할 때만 입력. 예) POESESSID=브라우저에서_복사한_값");
            sb.AppendLine("Cookie=" + Cookie);
            try { File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(true)); }
            catch { } // 쓰기 권한 없는 폴더면 기본값으로 계속 동작
        }
    }
}
