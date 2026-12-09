using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace PoE2BuildGuide
{
    internal class DataUpdateResult
    {
        public bool Updated;
        public bool UpToDate;
        public string Error;
        public string Date = "";   // 데이터 기준 날짜 (yyyy-MM-dd)
        public bool GemsUpdated;   // 젬 단계·레벨 정보(gems.tsv)도 새로 받았는지
        public bool CampaignUpdated; // 캠페인 지역·보상 자동 데이터(campaign_auto.tsv)도 새로 받았는지
    }

    // Exiled Exchange 2 저장소의 게임 데이터(한글/영문 스탯·아이템)를 확인해서 새 버전이면 받아 교체
    internal static class DataUpdater
    {
        private const string Repo = "Kvan7/Exiled-Exchange-2";
        private const string DataPath = "renderer/public/data";
        private static readonly string[] Files = { "ko/stats.ndjson", "ko/items.ndjson", "en/stats.ndjson", "en/items.ndjson" };

        private static string DataDir { get { return Path.Combine(Settings.BaseDir, "data"); } }
        private static string VersionFile { get { return Path.Combine(DataDir, "version.txt"); } }

        // ---------------- version.txt ----------------

        private static Dictionary<string, string> ReadVersion()
        {
            Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(VersionFile)) return kv;
                foreach (string line in File.ReadAllLines(VersionFile, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) kv[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return kv;
        }

        private static void WriteVersion(Dictionary<string, string> kv)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("; Exiled Exchange 2 데이터 버전 (자동 기록, 지우면 다음 확인 때 새로 받음)");
                foreach (KeyValuePair<string, string> p in kv) sb.AppendLine(p.Key + "=" + p.Value);
                File.WriteAllText(VersionFile, sb.ToString(), new UTF8Encoding(true));
            }
            catch { }
        }

        // 화면 표시용 현재 데이터 날짜
        public static string CurrentDate
        {
            get
            {
                string d;
                return ReadVersion().TryGetValue("date", out d) ? ShortDate(d) : "알 수 없음";
            }
        }

        private static string ShortDate(string iso)
        {
            DateTime dt;
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out dt))
                return dt.ToString("yyyy-MM-dd");
            return iso;
        }

        // ---------------- HTTP ----------------

        private static HttpWebRequest Make(string url, int timeoutSec)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "PoE2BuildGuide/1.0 (personal tool)";
            req.Timeout = timeoutSec * 1000;
            req.ReadWriteTimeout = timeoutSec * 1000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return req;
        }

        private static string GetText(string url)
        {
            HttpWebRequest req = Make(url, 15);
            req.Accept = "application/vnd.github+json";
            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                HttpWebResponse r = ex.Response as HttpWebResponse;
                if (r != null && (int)r.StatusCode == 403)
                    throw new Exception("GitHub 확인 횟수 제한(시간당 60회). 잠시 후 다시 시도하세요");
                throw new Exception("GitHub 연결 실패: " + ex.Message);
            }
        }

        private static void Download(string url, string path)
        {
            HttpWebRequest req = Make(url, 60);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (FileStream fs = File.Create(path))
                s.CopyTo(fs);
        }

        // 받은 파일이 정상인지: 충분한 크기 + 첫 줄이 JSON
        private static void Validate(string path, string file)
        {
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists || fi.Length < 100 * 1024) throw new Exception(file + " 크기가 너무 작음 (" + (fi.Exists ? fi.Length : 0) + " bytes)");
            string first = null;
            using (StreamReader sr = new StreamReader(path, Encoding.UTF8))
            {
                while (!sr.EndOfStream)
                {
                    first = sr.ReadLine();
                    if (first != null && first.Trim().Length > 0) break;
                }
            }
            Dictionary<string, object> o = new JavaScriptSerializer().DeserializeObject(first ?? "") as Dictionary<string, object>;
            if (o == null) throw new Exception(file + " 형식이 이상함");
            string key = file.EndsWith("stats.ndjson") ? "matchers" : "name";
            if (!o.ContainsKey(key)) throw new Exception(file + " 에 '" + key + "' 항목이 없음 (데이터 형식이 바뀌었을 수 있음)");
        }

        // ---------------- 확인 + 업데이트 ----------------

        // [데이터 갱신] 버튼을 누를 때만 호출. force=true면 날짜가 같아도 커밋이 다르면 받음. status는 진행 메시지
        public static DataUpdateResult CheckAndUpdate(bool force, Action<string> status)
        {
            DataUpdateResult res = CheckEE2(force, status);
            // 젬 단계/최소 레벨 정보 (Path of Building 저장소의 Gems.lua)
            try
            {
                status("젬 정보 새 버전 확인 중...");
                Dictionary<string, string> ver = ReadVersion();
                string json = GetText("https://api.github.com/repos/PathOfBuildingCommunity/PathOfBuilding-PoE2/commits?path=src/Data/Gems.lua&per_page=1");
                object[] arr = new JavaScriptSerializer().DeserializeObject(json) as object[];
                string sha = arr != null && arr.Length > 0 ? J.Str(arr[0] as Dictionary<string, object>, "sha") : null;
                if (string.IsNullOrEmpty(sha)) throw new Exception("GitHub 응답에 커밋 번호가 없음");
                string local;
                ver.TryGetValue("gems_sha", out local);
                bool missing = !File.Exists(Path.Combine(DataDir, "gems.tsv"));
                if (local != sha || missing)
                {
                    status("젬 정보 받는 중...");
                    GemData.UpdateFromPoB();
                    ver = ReadVersion();
                    ver["gems_sha"] = sha;
                    WriteVersion(ver);
                    res.GemsUpdated = true;
                    res.Updated = true;
                    res.UpToDate = false;
                }
            }
            catch (Exception ex)
            {
                res.Error = (res.Error != null ? res.Error + " / " : "") + "젬 정보: " + ex.Message;
            }
            // 캠페인 지역·레벨·보스·영구 보상 (Path of Building 저장소의 WorldAreas.lua, QuestRewards.lua)
            // 1.0처럼 캠페인이 바뀌면 PoB가 이 파일을 고치므로, 여기서 바뀐 걸 알아채고 다시 받음
            try
            {
                status("캠페인 데이터 새 버전 확인 중...");
                Dictionary<string, string> ver = ReadVersion();
                string sha = LatestSha("src/Data/WorldAreas.lua") + "+" + LatestSha("src/Data/QuestRewards.lua");
                string local;
                ver.TryGetValue("campaign_sha", out local);
                if (local != sha || !File.Exists(CampaignAuto.FilePath))
                {
                    status("캠페인 데이터 받는 중...");
                    CampaignAuto.UpdateFromPoB();
                    ver = ReadVersion();
                    ver["campaign_sha"] = sha;
                    WriteVersion(ver);
                    res.CampaignUpdated = true;
                    res.Updated = true;
                    res.UpToDate = false;
                }
            }
            catch (Exception ex)
            {
                res.Error = (res.Error != null ? res.Error + " / " : "") + "캠페인 데이터: " + ex.Message;
            }
            return res;
        }

        // PoB 저장소에서 파일의 마지막 커밋 번호
        private static string LatestSha(string path)
        {
            string json = GetText("https://api.github.com/repos/PathOfBuildingCommunity/PathOfBuilding-PoE2/commits?path=" + path + "&per_page=1");
            object[] arr = new JavaScriptSerializer().DeserializeObject(json) as object[];
            string sha = arr != null && arr.Length > 0 ? J.Str(arr[0] as Dictionary<string, object>, "sha") : null;
            if (string.IsNullOrEmpty(sha)) throw new Exception("GitHub 응답에 커밋 번호가 없음 (" + path + ")");
            return sha.Substring(0, Math.Min(12, sha.Length));
        }

        private static DataUpdateResult CheckEE2(bool force, Action<string> status)
        {
            DataUpdateResult res = new DataUpdateResult();
            Dictionary<string, string> ver = ReadVersion();
            try
            {
                status("데이터 새 버전 확인 중...");
                string json = GetText("https://api.github.com/repos/" + Repo + "/commits?path=" + DataPath + "&per_page=1");
                object[] arr = new JavaScriptSerializer().DeserializeObject(json) as object[];
                if (arr == null || arr.Length == 0) throw new Exception("GitHub 응답에 커밋 정보가 없음");
                Dictionary<string, object> c = arr[0] as Dictionary<string, object>;
                string sha = J.Str(c, "sha");
                string date = J.Str(J.Obj(J.Obj(c, "commit"), "committer"), "date") ?? "";
                if (string.IsNullOrEmpty(sha)) throw new Exception("GitHub 응답에 커밋 번호가 없음");
                res.Date = ShortDate(date);

                string localSha, localDate;
                ver.TryGetValue("sha", out localSha);
                ver.TryGetValue("date", out localDate);
                bool same = localSha == sha || (!force && Newer(localDate, date));
                if (same)
                {
                    res.UpToDate = true;
                    WriteVersion(ver);
                    return res;
                }

                // 임시 파일로 전부 받아서 검사한 뒤 한 번에 교체 (중간에 실패하면 기존 데이터 유지)
                List<string> temps = new List<string>();
                try
                {
                    int i = 0;
                    foreach (string f in Files)
                    {
                        i++;
                        status("데이터 받는 중 (" + i + "/" + Files.Length + ") " + f);
                        string target = Path.Combine(DataDir, f.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        string tmp = target + ".new";
                        temps.Add(tmp);
                        Download("https://raw.githubusercontent.com/" + Repo + "/" + sha + "/" + DataPath + "/" + f, tmp);
                        Validate(tmp, f);
                    }
                    status("데이터 교체 중...");
                    foreach (string tmp in temps)
                    {
                        string target = tmp.Substring(0, tmp.Length - 4);
                        string bak = target + ".bak";
                        if (File.Exists(bak)) File.Delete(bak);
                        if (File.Exists(target)) File.Move(target, bak);
                        File.Move(tmp, target);
                    }
                }
                finally
                {
                    foreach (string tmp in temps) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
                }

                ver["sha"] = sha;
                ver["date"] = date;
                WriteVersion(ver);
                LangData.Reset();
                ModTranslator.Reset();
                TreeKo.Reset();
                res.Updated = true;
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
            }
            return res;
        }

        // local 날짜가 remote보다 같거나 최신이면 true
        private static bool Newer(string local, string remote)
        {
            DateTime l, r;
            if (!DateTime.TryParse(local, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out l)) return false;
            if (!DateTime.TryParse(remote, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out r)) return false;
            return l >= r;
        }
    }
}
