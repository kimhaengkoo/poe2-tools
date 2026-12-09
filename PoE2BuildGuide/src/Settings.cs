using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PoE2BuildGuide
{
    // settings.ini (exe와 같은 폴더) 읽기/쓰기
    internal class Settings
    {
        public string Server = "kakao";      // kakao | ggg
        public string League = "";           // 비우면 자동 선택
        public string Status = "available";  // available(즉시+온라인) | securable(즉시) | online | any
        public int MinPercent = 90;          // 최솟값 = 내 수치 × MinPercent%
        public bool HideOnFocusLoss = false;
        public bool RestoreClipboard = true;
        public bool AnyWindow = false;       // true면 PoE가 아니어도 단축키 동작(테스트용)
        public int TimeoutSec = 8;
        public string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        public string Cookie = "";           // 필요할 때만: POESESSID=xxxx
        public string Hotkey = "B";          // Alt + 이 키로 빌드 창 열기/닫기
        public int Opacity = 96;             // 창 불투명도(%)
        public string WindowBounds = "";     // x,y,w,h
        public int CacheMinutes = 10;        // 시세 결과 재사용 시간(분)
        public int CampaignAct = 0;          // [액트 진행]에서 마지막으로 본 막
        public string CampaignProgress = "";
        public bool ActOverlayOn = false;    // 게임 위 액트 오버레이 켜기
        public string ActOverlayBounds = ""; // 오버레이 위치·크기 x,y,w,h
        public int ActOverlayOpacity = 80;   // 오버레이 투명도(%) 30~100
        public string ActLogPath = "";
        public bool ShowBanner = true;       // 창 맨 위 배너
        public string BannerUrl = "";        // 배너 설정 파일(ads.json) 주소. 비우면 링크가드와 같은 주소       // 게임 로그 파일/폴더. 비우면 자동 (KakaoClient.txt / Client.txt) // 막별 진행 단계 "막:단계,..." (그 단계 앞까지 완료)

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
            if (kv.TryGetValue("HideOnFocusLoss", out v)) s.HideOnFocusLoss = ParseBool(v, false);
            if (kv.TryGetValue("RestoreClipboard", out v)) s.RestoreClipboard = ParseBool(v, true);
            if (kv.TryGetValue("AnyWindow", out v)) s.AnyWindow = ParseBool(v, false);
            if (kv.TryGetValue("TimeoutSec", out v)) int.TryParse(v, out s.TimeoutSec);
            if (kv.TryGetValue("UserAgent", out v) && v.Length > 0) s.UserAgent = v;
            if (kv.TryGetValue("Cookie", out v)) s.Cookie = v;
            if (kv.TryGetValue("Hotkey", out v) && v.Trim().Length == 1 && char.IsLetterOrDigit(v.Trim()[0])) s.Hotkey = v.Trim().ToUpperInvariant();
            if (kv.TryGetValue("Opacity", out v)) int.TryParse(v, out s.Opacity);
            if (kv.TryGetValue("WindowBounds", out v)) s.WindowBounds = v;
            if (kv.TryGetValue("CacheMinutes", out v)) int.TryParse(v, out s.CacheMinutes);
            if (kv.TryGetValue("CampaignAct", out v)) int.TryParse(v, out s.CampaignAct);
            if (kv.TryGetValue("CampaignProgress", out v)) s.CampaignProgress = v.Trim();
            if (kv.TryGetValue("ActOverlayOn", out v)) s.ActOverlayOn = ParseBool(v, false);
            if (kv.TryGetValue("ActOverlayBounds", out v)) s.ActOverlayBounds = v.Trim();
            if (kv.TryGetValue("ActOverlayOpacity", out v)) int.TryParse(v, out s.ActOverlayOpacity);
            if (kv.TryGetValue("ActLogPath", out v)) s.ActLogPath = v.Trim();
            if (kv.TryGetValue("ShowBanner", out v)) s.ShowBanner = ParseBool(v, true);
            if (kv.TryGetValue("BannerUrl", out v)) s.BannerUrl = v.Trim();
            if (s.ActOverlayOpacity < 30 || s.ActOverlayOpacity > 100) s.ActOverlayOpacity = 80;
            if (s.Opacity < 50 || s.Opacity > 100) s.Opacity = 96;
            if (s.CacheMinutes < 0) s.CacheMinutes = 10;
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
            sb.AppendLine("; 빌드 창 밖(게임)을 클릭하면 자동으로 숨김");
            sb.AppendLine("HideOnFocusLoss=" + (HideOnFocusLoss ? "true" : "false"));
            sb.AppendLine("; true면 PoE 창이 아니어도 단축키가 동작 (테스트용)");
            sb.AppendLine("AnyWindow=" + (AnyWindow ? "true" : "false"));
            sb.AppendLine("; 거래소 응답 대기 시간(초)");
            sb.AppendLine("TimeoutSec=" + TimeoutSec);
            sb.AppendLine("UserAgent=" + UserAgent);
            sb.AppendLine("; 거래소가 로그인을 요구할 때만 입력. 예) POESESSID=브라우저에서_복사한_값");
            sb.AppendLine("Cookie=" + Cookie);
            sb.AppendLine("; 게임 중 Alt + 이 키로 빌드 창 열기/닫기 (영문 1글자)");
            sb.AppendLine("Hotkey=" + Hotkey);
            sb.AppendLine("; 창 불투명도 50~100(%)");
            sb.AppendLine("Opacity=" + Opacity);
            sb.AppendLine("; 시세 결과를 다시 조회하지 않고 재사용하는 시간(분)");
            sb.AppendLine("CacheMinutes=" + CacheMinutes);
            sb.AppendLine("; 액트 진행 상황 (자동 저장)");
            sb.AppendLine("CampaignAct=" + CampaignAct);
            sb.AppendLine("CampaignProgress=" + CampaignProgress);
            sb.AppendLine("; 게임 위 액트 오버레이 (지역 자동 인식)");
            sb.AppendLine("ActOverlayOn=" + (ActOverlayOn ? "true" : "false"));
            sb.AppendLine("ActOverlayBounds=" + ActOverlayBounds);
            sb.AppendLine("ActOverlayOpacity=" + ActOverlayOpacity);
            sb.AppendLine("; 게임 로그 파일 또는 폴더 (비우면 자동: ...\\logs\\KakaoClient.txt / Client.txt)");
            sb.AppendLine("ActLogPath=" + ActLogPath);
            sb.AppendLine("; 창 맨 위 배너 (false면 숨김), 배너 설정 파일 주소(비우면 기본)");
            sb.AppendLine("ShowBanner=" + (ShowBanner ? "true" : "false"));
            sb.AppendLine("BannerUrl=" + BannerUrl);
            sb.AppendLine("; 창 위치(자동 저장)");
            sb.AppendLine("WindowBounds=" + WindowBounds);
            try { File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(true)); }
            catch { } // 쓰기 권한 없는 폴더면 기본값으로 계속 동작
        }
    }
}
