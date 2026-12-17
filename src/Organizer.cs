using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Dandi
{
    class Options
    {
        public string Src, Dst, Prefix = "";
        public bool Sub = true, Move, SkipDup = true;
        public int Layout, Naming;
        /// Layout 이 '내 규칙대로'일 때 쓰는 폴더 이름 규칙과 현장명
        public string Rule = FolderRule.DefaultRule, Site = "";
    }

    class Item
    {
        public string Src, Dst, Kind, DateFrom, Note = "";
        public DateTime Date;
        public bool Skip;
    }

    static class Organizer
    {
        public static readonly string[] Layouts = {
            "연도 → 월   (2026 \\ 2026-12)",
            "연도 → 월 → 종류   (2026 \\ 2026-12 \\ 사진)",
            "종류 → 연도 → 월   (사진 \\ 2026 \\ 2026-12)",
            "날짜(하루)별   (2026-12-11)",
            "연도 → 날짜(하루)   (2026 \\ 2026-12-11)",
            "종류 → 날짜(하루)   (사진 \\ 2026-12-11)",
            "내 규칙대로   (아래 ‘폴더 이름 규칙’ 칸 · 예: 현장명_2026-12-18)",
        };
        public static readonly string[] Namings = {
            "날짜_시간   (2026-12-11_143005.jpg)",
            "날짜_순번   (2026-12-11_001.jpg)",
            "앞글자_날짜_순번   (현장_2026-12-11_001.jpg)",
            "원래 이름 그대로",
        };
        public const string LogDir = "_단디사진정리_기록";

        static readonly HashSet<string> Video = new HashSet<string> { ".mp4", ".mov", ".avi", ".mkv", ".3gp", ".m4v", ".wmv", ".mts", ".m2ts", ".webm" };
        static readonly HashSet<string> Photo = new HashSet<string> { ".jpg", ".jpeg", ".heic", ".heif", ".dng", ".cr2", ".cr3", ".nef", ".arw", ".rw2", ".orf", ".raf" };
        static readonly HashSet<string> Picture = new HashSet<string> { ".png", ".gif", ".bmp", ".webp", ".tif", ".tiff" };

        public static bool IsVideo(string ext) => Video.Contains(ext);
        public static bool IsMedia(string ext) => Video.Contains(ext) || Photo.Contains(ext) || Picture.Contains(ext);

        public static string KindOf(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            string name = Path.GetFileName(path).ToLowerInvariant();
            if (Video.Contains(ext)) return "동영상";
            if (name.Contains("screenshot") || name.Contains("screen shot") || name.Contains("screen_shot") || name.Contains("스크린샷") || name.Contains("캡처") || name.Contains("capture")) return "스크린샷";
            if (name.StartsWith("kakaotalk") || path.IndexOf("KakaoTalk", StringComparison.OrdinalIgnoreCase) >= 0) return "카톡사진";
            if (Photo.Contains(ext)) return "사진";
            return "그림파일";
        }

        static IEnumerable<string> Walk(string dir, bool sub, string skipDir)
        {
            var stack = new Stack<string>(); stack.Push(dir);
            while (stack.Count > 0)
            {
                string d = stack.Pop();
                string[] files = new string[0], dirs = new string[0];
                try { files = Directory.GetFiles(d); } catch { }
                if (sub) try { dirs = Directory.GetDirectories(d); } catch { }
                foreach (var f in files) yield return f;
                foreach (var x in dirs)
                {
                    if (skipDir != null && Full(x).StartsWith(skipDir, StringComparison.OrdinalIgnoreCase)) continue;
                    try { if ((new DirectoryInfo(x).Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue; } catch { continue; }
                    if (Path.GetFileName(x) == LogDir) continue;
                    stack.Push(x);
                }
            }
        }

        static string Full(string p) => Path.GetFullPath(p).TrimEnd('\\') + "\\";

        /// 미리 보기: 무엇을 어디로 옮길지 계획만 만든다(파일은 건드리지 않음)
        public static List<Item> Plan(Options o, Action<string> progress, CancellationToken ct)
        {
            string dstFull = Full(o.Dst);
            string skip = dstFull.StartsWith(Full(o.Src), StringComparison.OrdinalIgnoreCase) ? dstFull : null;
            var items = new List<Item>();
            int n = 0;
            foreach (var f in Walk(o.Src, o.Sub, skip))
            {
                ct.ThrowIfCancellationRequested();
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (!IsMedia(ext)) continue;
                var (when, from) = DateReader.Read(f);
                items.Add(new Item { Src = f, Date = when, DateFrom = from, Kind = KindOf(f) });
                if (++n % 25 == 0) progress($"사진 날짜 읽는 중… {n}개");
            }
            items = items.OrderBy(i => i.Date).ThenBy(i => i.Src, StringComparer.OrdinalIgnoreCase).ToList();

            if (o.SkipDup)
            {
                progress("같은 사진 찾는 중…");
                foreach (var g in items.GroupBy(i => SafeLen(i.Src)).Where(g => g.Key > 0 && g.Count() > 1))
                {
                    var seen = new Dictionary<string, Item>();
                    foreach (var it in g)
                    {
                        ct.ThrowIfCancellationRequested();
                        string h = Hash(it.Src);
                        if (h == null) continue;
                        if (seen.TryGetValue(h, out var first)) { it.Skip = true; it.Note = "같은 사진 (" + Path.GetFileName(first.Src) + ") → 건너뜀"; }
                        else seen[h] = it;
                    }
                }
            }

            // 새 이름 정하기 (이미 있는 파일·이번에 정한 이름과 겹치지 않게)
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string prefix = Clean(o.Prefix);
            foreach (var it in items)
            {
                if (it.Skip) continue;
                string folder = Path.Combine(o.Dst, FolderFor(o, it));
                string ext = Path.GetExtension(it.Src).ToLowerInvariant();
                string day = it.Date.ToString("yyyy-MM-dd");
                string path;
                if (o.Naming == 0)
                {
                    string b = it.Date.ToString("yyyy-MM-dd_HHmmss");
                    path = Path.Combine(folder, b + ext);
                    for (int k = 2; Exists(path, taken); k++) path = Path.Combine(folder, b + "_" + k + ext);
                }
                else if (o.Naming == 3)
                {
                    string b = Path.GetFileNameWithoutExtension(it.Src);
                    path = Path.Combine(folder, b + Path.GetExtension(it.Src));
                    for (int k = 2; Exists(path, taken); k++) path = Path.Combine(folder, b + " (" + k + ")" + Path.GetExtension(it.Src));
                }
                else
                {
                    string head = (o.Naming == 2 && prefix.Length > 0 ? prefix + "_" : "") + day + "_";
                    string key = folder + "|" + head;
                    seq.TryGetValue(key, out int c);
                    do { c++; path = Path.Combine(folder, head + c.ToString("000") + ext); } while (Exists(path, taken));
                    seq[key] = c;
                }
                taken.Add(path);
                it.Dst = path;
            }
            return items;
        }

        static bool Exists(string p, HashSet<string> taken) => taken.Contains(p) || File.Exists(p);
        static long SafeLen(string p) { try { return new FileInfo(p).Length; } catch { return -1; } }
        /// 같은 사진 찾기용 SHA-256
        static string Hash(string p)
        {
            try { return Convert.ToBase64String(FileMover.HashFile(p)); }
            catch { return null; }
        }
        public static string Clean(string s)
        {
            s = (s ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c.ToString(), "");
            return s.Length > 30 ? s.Substring(0, 30) : s;
        }

        static string FolderFor(Options o, Item it)
        {
            string y = it.Date.ToString("yyyy"), m = it.Date.ToString("yyyy-MM"), d = it.Date.ToString("yyyy-MM-dd");
            switch (o.Layout)
            {
                case FolderRule.LayoutIndex: return FolderRule.Build(o.Rule, o.Site, it.Date, it.Kind);
                case 1: return Path.Combine(y, m, it.Kind);
                case 2: return Path.Combine(it.Kind, y, m);
                case 3: return d;
                case 4: return Path.Combine(y, d);
                case 5: return Path.Combine(it.Kind, d);
                default: return Path.Combine(y, m);
            }
        }

        /// 정리 실행. 기록 파일을 남겨 되돌릴 수 있게 한다.
        public static (int done, int skipped, List<string> errors, string log) Run(Options o, List<Item> items, Action<int, int> progress, CancellationToken ct)
        {
            Directory.CreateDirectory(o.Dst);
            string logDir = Path.Combine(o.Dst, LogDir);
            Directory.CreateDirectory(logDir);
            try { new DirectoryInfo(logDir).Attributes |= FileAttributes.Hidden; } catch { }
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string log = Path.Combine(logDir, "기록_" + stamp + ".txt");
            for (int k = 2; File.Exists(log) || File.Exists(log.Substring(0, log.Length - 4) + "_되돌림.txt"); k++) log = Path.Combine(logDir, "기록_" + stamp + "_" + k + ".txt");
            var errors = new List<string>();
            int done = 0, skipped = 0, i = 0, total = items.Count;
            using (var w = new StreamWriter(log, false, new UTF8Encoding(true)))
            {
                w.WriteLine("방법\t원래 위치\t새 위치");
                foreach (var it in items)
                {
                    if (ct.IsCancellationRequested) { errors.Add("사용자가 멈춤 — 나머지는 그대로 둠"); break; }
                    progress(++i, total);
                    if (it.Skip || it.Dst == null) { skipped++; continue; }
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(it.Dst));
                        if (File.Exists(it.Dst)) throw new IOException("같은 이름 파일이 이미 있음");
                        string how = o.Move ? "이동" : "복사";
                        if (o.Move)
                        {
                            // 같은 드라이브 = 그대로 이동, 다른 드라이브 = 복사 → 크기·SHA-256 확인 → 원본 지우기
                            if (FileMover.Move(it.Src, it.Dst) == FileMover.Result.CopiedKeptSource)
                            {
                                how = "복사"; // 원본이 남았으니 되돌리기 때는 복사본만 휴지통으로
                                errors.Add(Path.GetFileName(it.Src) + " — 새 자리에 복사는 됐지만 원본을 지우지 못해 원본도 그대로 있음");
                            }
                        }
                        else
                        {
                            File.Copy(it.Src, it.Dst, false);
                            try { File.SetCreationTime(it.Dst, File.GetCreationTime(it.Src)); } catch { }
                        }
                        w.WriteLine(how + "\t" + it.Src + "\t" + it.Dst);
                        w.Flush();
                        done++;
                    }
                    catch (Exception e) { errors.Add(Path.GetFileName(it.Src) + " — " + e.Message); }
                }
            }
            return (done, skipped, errors, log);
        }

        public static string LastLog(string dst)
        {
            string d = Path.Combine(dst ?? "", LogDir);
            if (!Directory.Exists(d)) return null;
            return Directory.GetFiles(d, "기록_*.txt").Where(f => !Path.GetFileName(f).Contains("_되돌림")).OrderByDescending(f => File.GetLastWriteTimeUtc(f)).ThenByDescending(f => f).FirstOrDefault();
        }

        /// 되돌리기: 이동한 파일은 원래 자리로, 복사본은 휴지통으로. 비게 된 폴더는 지운다.
        public static (int ok, List<string> errors) Undo(string log, string dst)
        {
            var lines = File.ReadAllLines(log, Encoding.UTF8).Skip(1).Select(l => l.Split('\t')).Where(a => a.Length == 3).Reverse().ToList();
            var errors = new List<string>();
            int ok = 0;
            var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in lines)
            {
                string how = a[0], src = a[1], now = a[2];
                try
                {
                    if (!File.Exists(now)) { errors.Add(Path.GetFileName(now) + " — 정리된 자리에 없음(옮기거나 지운 듯)"); continue; }
                    dirs.Add(Path.GetDirectoryName(now));
                    if (how == "이동")
                    {
                        if (File.Exists(src)) { errors.Add(Path.GetFileName(src) + " — 원래 자리에 같은 이름이 있어 그대로 둠"); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(src));
                        // 다른 드라이브에서 돌아올 때도 복사 → 확인 → 지우기
                        if (FileMover.Move(now, src) == FileMover.Result.CopiedKeptSource)
                        {
                            errors.Add(Path.GetFileName(src) + " — 원래 자리로 복사는 됐지만 정리된 쪽 파일을 지우지 못해 두 곳에 다 있음");
                            ok++;
                            continue;
                        }
                    }
                    else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(now, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    ok++;
                }
                catch (Exception e) { errors.Add(Path.GetFileName(now) + " — " + e.Message); }
            }
            // 비게 된 폴더 정리 (정리 폴더 자체는 남김)
            foreach (var d in dirs.OrderByDescending(x => x.Length))
            {
                var cur = d;
                while (cur != null && cur.Length > dst.TrimEnd('\\').Length && cur.StartsWith(dst, StringComparison.OrdinalIgnoreCase))
                {
                    try { if (Directory.Exists(cur) && !Directory.EnumerateFileSystemEntries(cur).Any()) Directory.Delete(cur); else break; } catch { break; }
                    cur = Path.GetDirectoryName(cur);
                }
            }
            string done = log.Substring(0, log.Length - 4) + "_되돌림.txt";
            for (int k = 2; File.Exists(done); k++) done = log.Substring(0, log.Length - 4) + "_되돌림" + k + ".txt";
            try { File.Move(log, done); } catch { }
            return (ok, errors);
        }
    }
}
