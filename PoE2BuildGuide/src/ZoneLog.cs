using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PoE2BuildGuide
{
    // 게임 로그 파일로 지금 있는 지역 알아내기 (게임 메모리는 읽지 않음, 읽기 전용)
    //   카카오: ...\Path of Exile2\logs\KakaoClient.txt   스팀/GGG: ...\Path of Exile 2\logs\Client.txt
    //   지역 이동 때 게임이 남기는 줄:
    //     ... Generating level 4 area "G1_4" with seed 12345   → 지역 ID·레벨
    //     ... [SCENE] Set Source [그렐숲]                      → 게임 언어 지역 이름
    // 1초마다 새로 붙은 부분만 읽음. 처음엔 끝 4MB만 읽어 마지막 지역을 찾음
    internal class ZoneLog : IDisposable
    {
        private static readonly Regex GenRx = new Regex(@"Generating level (\d+) area ""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex SceneRx = new Regex(@"\[SCENE\] Set Source \[([^\]]*)\]", RegexOptions.Compiled);
        private const long FirstReadBytes = 4L * 1024 * 1024;

        private readonly object sync = new object();
        private readonly Settings settings;
        private Timer timer;
        private string path;           // 읽고 있는 로그 파일
        private long pos;              // 다음에 읽을 위치
        private string partial = "";   // 줄 끝이 아직 안 온 조각
        private DateTime lastFind = DateTime.MinValue;
        private bool busy;

        // 화면에서 읽어 가는 값 (sync로 보호)
        private string zoneId = "", sceneName = "", status = "게임 로그를 찾는 중";
        private int zoneLevel, changeCount;

        public ZoneLog(Settings settings)
        {
            this.settings = settings;
        }

        public void Start()
        {
            if (timer != null) return;
            timer = new Timer(delegate { Tick(); }, null, 300, 1000);
        }

        public void Dispose()
        {
            Timer t = timer;
            timer = null;
            if (t != null) t.Dispose();
        }

        // 화면용 상태: 지역 ID, 레벨, 게임 언어 이름, 바뀐 횟수(바뀌었는지 비교용), 상태 글
        public void Read(out string id, out int level, out string scene, out int count, out string stat, out string file)
        {
            lock (sync)
            {
                id = zoneId; level = zoneLevel; scene = sceneName; count = changeCount; stat = status; file = path ?? "";
            }
        }

        // 로그 경로를 바꿨을 때 처음부터 다시
        public void Reset()
        {
            lock (sync)
            {
                path = null;
                pos = 0;
                partial = "";
                lastFind = DateTime.MinValue;
                status = "게임 로그를 찾는 중";
            }
        }

        private void SetStatus(string s)
        {
            lock (sync) status = s;
        }

        private void Tick()
        {
            if (busy) return;
            busy = true;
            try
            {
                string p;
                lock (sync) p = path;
                if (p == null || !File.Exists(p))
                {
                    if ((DateTime.Now - lastFind).TotalSeconds < 5) return;
                    lastFind = DateTime.Now;
                    p = FindLog(settings.ActLogPath);
                    if (p == null)
                    {
                        SetStatus(string.IsNullOrEmpty(settings.ActLogPath)
                            ? "게임 로그(KakaoClient.txt / Client.txt)를 못 찾음 → 트레이 메뉴 \"게임 로그 위치 지정\""
                            : "지정한 로그 파일이 없음: " + settings.ActLogPath);
                        return;
                    }
                    lock (sync)
                    {
                        path = p;
                        pos = -1; // 처음 읽기
                        partial = "";
                    }
                }
                ReadNew(p);
            }
            catch (Exception ex)
            {
                SetStatus("로그 읽기 오류: " + ex.Message);
            }
            finally
            {
                busy = false;
            }
        }

        private void ReadNew(string p)
        {
            using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length;
                long start;
                bool first;
                lock (sync)
                {
                    first = pos < 0;
                    if (first) start = Math.Max(0, len - FirstReadBytes);
                    else if (len < pos) { start = 0; partial = ""; } // 로그가 새로 시작됨
                    else start = pos;
                }
                if (start >= len)
                {
                    lock (sync) { pos = len; if (status.StartsWith("게임 로그")) status = "연결됨: " + Path.GetFileName(p); }
                    return;
                }
                fs.Seek(start, SeekOrigin.Begin);
                byte[] buf = new byte[len - start];
                int read = 0;
                while (read < buf.Length)
                {
                    int n = fs.Read(buf, read, buf.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                string text = Encoding.UTF8.GetString(buf, 0, read);
                string carry;
                lock (sync) carry = first ? "" : partial;
                text = carry + text;
                int lastNl = text.LastIndexOf('\n');
                string complete = lastNl >= 0 ? text.Substring(0, lastNl + 1) : "";
                string rest = lastNl >= 0 ? text.Substring(lastNl + 1) : text;
                if (first)
                {
                    // 처음 읽은 조각의 맨 앞 줄은 중간부터일 수 있으니 버림
                    int nl = complete.IndexOf('\n');
                    if (start > 0 && nl >= 0) complete = complete.Substring(nl + 1);
                }
                Parse(complete, first);
                lock (sync)
                {
                    pos = start + read;
                    partial = rest.Length > 4096 ? "" : rest;
                    if (zoneId.Length == 0) status = "연결됨: " + Path.GetFileName(p) + " (지역 이동 대기)";
                    else status = "연결됨: " + Path.GetFileName(p);
                }
            }
        }

        private void Parse(string text, bool first)
        {
            if (text.Length == 0) return;
            string id = null, scene = null;
            int level = 0;
            bool genSeen = false;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                Match m = GenRx.Match(line);
                if (m.Success)
                {
                    id = m.Groups[2].Value;
                    int.TryParse(m.Groups[1].Value, out level);
                    scene = null; // 새 지역의 이름은 다음 SCENE 줄에서
                    genSeen = true;
                    continue;
                }
                m = SceneRx.Match(line);
                if (m.Success)
                {
                    string s = m.Groups[1].Value.Trim();
                    if (s.Length > 0 && s != "(null)") scene = s;
                }
            }
            if (!genSeen && scene == null) return;
            lock (sync)
            {
                if (genSeen && id != null)
                {
                    zoneId = id;
                    zoneLevel = level;
                    sceneName = scene ?? "";
                    changeCount++; // 같은 지역에 다시 들어와도(새 인스턴스) 알려 줌
                }
                else if (scene != null && scene != sceneName)
                {
                    sceneName = scene;
                    changeCount++;
                }
            }
        }

        // ---------------- 로그 파일 찾기 ----------------

        private static readonly string[] LogNames = { "KakaoClient.txt", "Client.txt" };

        // 지정 경로(파일 또는 폴더) → 실행 중인 게임 폴더 → 흔한 설치 경로. 여러 개면 가장 최근에 쓰인 파일
        public static string FindLog(string configured)
        {
            List<string> candidates = new List<string>();
            if (!string.IsNullOrEmpty(configured))
            {
                if (File.Exists(configured)) return configured;
                if (Directory.Exists(configured)) AddDir(candidates, configured);
                return Newest(candidates);
            }
            foreach (string exe in RunningGamePaths())
            {
                string dir = Path.GetDirectoryName(exe);
                if (!string.IsNullOrEmpty(dir)) AddDir(candidates, dir);
            }
            string newest = Newest(candidates);
            if (newest != null) return newest;

            List<string> roots = new List<string>();
            foreach (DriveInfo d in SafeDrives()) roots.Add(d.RootDirectory.FullName);
            string[] subs =
            {
                @"Daum Games\Path of Exile2", @"Daum Games\Path of Exile 2", @"KakaoGames\Path of Exile2", @"Kakao Games\Path of Exile2",
                @"Program Files (x86)\Daum Games\Path of Exile2", @"Program Files\Daum Games\Path of Exile2",
                @"Program Files (x86)\Steam\steamapps\common\Path of Exile 2", @"Program Files\Steam\steamapps\common\Path of Exile 2",
                @"SteamLibrary\steamapps\common\Path of Exile 2", @"Steam\steamapps\common\Path of Exile 2",
                @"Program Files (x86)\Grinding Gear Games\Path of Exile 2", @"Program Files\Grinding Gear Games\Path of Exile 2",
                @"Games\Path of Exile 2", @"Games\Path of Exile2", @"Program Files\Epic Games\PathOfExile2"
            };
            foreach (string r in roots)
                foreach (string s in subs)
                {
                    try { AddDir(candidates, Path.Combine(r, s)); } catch { }
                }
            return Newest(candidates);
        }

        private static IEnumerable<DriveInfo> SafeDrives()
        {
            List<DriveInfo> l = new List<DriveInfo>();
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try { if (d.DriveType == DriveType.Fixed && d.IsReady) l.Add(d); } catch { }
                }
            }
            catch { }
            return l;
        }

        // 게임 폴더 또는 logs 폴더 → 그 안의 로그 파일들
        private static void AddDir(List<string> list, string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string sub in new[] { "logs", "" })
            {
                string d = sub.Length > 0 ? Path.Combine(dir, sub) : dir;
                foreach (string n in LogNames)
                {
                    string f = Path.Combine(d, n);
                    if (File.Exists(f) && !list.Contains(f)) list.Add(f);
                }
            }
        }

        private static string Newest(List<string> files)
        {
            string best = null;
            DateTime bt = DateTime.MinValue;
            foreach (string f in files)
            {
                try
                {
                    DateTime t = File.GetLastWriteTime(f);
                    if (best == null || t > bt) { best = f; bt = t; }
                }
                catch { }
            }
            return best;
        }

        // 실행 중인 PathOfExile*.exe 경로 (관리자 권한으로 실행된 게임도 읽을 수 있는 방식)
        private static List<string> RunningGamePaths()
        {
            List<string> l = new List<string>();
            Process[] all;
            try { all = Process.GetProcesses(); }
            catch { return l; }
            foreach (Process p in all)
            {
                try
                {
                    if (!p.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase)) continue;
                    string exe = Native.ProcessPath(p.Id);
                    if (!string.IsNullOrEmpty(exe)) l.Add(exe);
                }
                catch { }
                finally { p.Dispose(); }
            }
            return l;
        }
    }
}
