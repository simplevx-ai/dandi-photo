using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;

namespace Dandi
{
    /// 창 없이 가짜 사진으로 미리 보기·복사·이동·되돌리기를 시험한다. 사용: DandiPhoto.exe --selftest <빈 폴더>
    static class SelfTest
    {
        static StringBuilder log = new StringBuilder();
        static int fails;
        static void Check(bool ok, string what) { log.AppendLine((ok ? "[통과] " : "[실패] ") + what); if (!ok) fails++; }

        public static int Run(string dir)
        {
            try
            {
                string src = Path.Combine(dir, "원본"), dst = Path.Combine(dir, "원본_정리");
                if (Directory.Exists(src)) Directory.Delete(src, true);
                if (Directory.Exists(dst)) Directory.Delete(dst, true);
                Directory.CreateDirectory(Path.Combine(src, "하위폴더"));

                string exif = Path.Combine(src, "DSC0001.jpg");
                MakeJpeg(exif, "2025:08:15 14:30:05");
                MakeJpeg(Path.Combine(src, "IMG_20240315_101500.jpg"), null);
                MakeJpeg(Path.Combine(src, "KakaoTalk_20231201_090000123.jpg"), null);
                MakePng(Path.Combine(src, "Screenshot_2025-01-02-12-30-45.png"));
                File.WriteAllBytes(Path.Combine(src, "20220707_123456.mp4"), new byte[] { 0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', 1, 2, 3 });
                File.Copy(exif, Path.Combine(src, "하위폴더", "복사본.jpg"));
                string nodate = Path.Combine(src, "그림.png"); MakePng(nodate);
                File.SetLastWriteTime(nodate, new DateTime(2021, 5, 5, 9, 0, 0)); File.SetCreationTime(nodate, new DateTime(2021, 5, 5, 9, 0, 0));
                File.WriteAllText(Path.Combine(src, "메모.txt"), "사진 아님");

                // 1) 미리 보기
                var o = new Options { Src = src, Dst = dst, Sub = true, Layout = 1, Naming = 2, Prefix = "현장", Move = false, SkipDup = true };
                var items = Organizer.Plan(o, s => { }, CancellationToken.None);
                foreach (var it in items) log.AppendLine($"   {Path.GetFileName(it.Src)} | {it.Date:yyyy-MM-dd HH:mm:ss} | {it.DateFrom} | {it.Kind} | {(it.Skip ? it.Note : it.Dst.Substring(dst.Length))}");
                Check(items.Count == 7, "사진·동영상 7개 찾음 (메모.txt 제외)");
                Check(!Directory.Exists(dst), "미리 보기는 파일을 만들지 않음");
                var e = items.First(i => i.Src == exif);
                Check(e.Date == new DateTime(2025, 8, 15, 14, 30, 5) && e.DateFrom == "촬영 정보", "EXIF 촬영 날짜 읽음");
                Check(items.Any(i => i.Skip && i.Src.EndsWith("복사본.jpg")), "똑같은 사진 건너뜀");
                var k = items.First(i => i.Src.Contains("KakaoTalk"));
                Check(k.Kind == "카톡사진" && k.Date == new DateTime(2023, 12, 1, 9, 0, 0) && k.DateFrom == "파일 이름", "카톡 사진 종류·이름 속 날짜");
                Check(items.First(i => i.Src.Contains("Screenshot")).Kind == "스크린샷", "스크린샷 종류");
                Check(items.First(i => i.Src.EndsWith(".mp4")).Kind == "동영상", "동영상 종류");
                var nd = items.First(i => i.Src == nodate);
                Check(nd.DateFrom == "파일 날짜" && nd.Date.Year == 2021, "날짜 없는 그림은 파일 날짜");
                Check(e.Dst == Path.Combine(dst, "2025", "2025-08", "사진", "현장_2025-08-15_001.jpg"), "폴더·이름 규칙 (연도\\월\\종류, 현장_날짜_순번)");

                // 2) 복사 → 되돌리기
                var r = Organizer.Run(o, items, (a, b) => { }, CancellationToken.None);
                Check(r.done == 6 && r.skipped == 1 && r.errors.Count == 0, $"복사 6개·건너뜀 1개 (실제 {r.done}/{r.skipped}/문제 {r.errors.Count})");
                Check(items.Where(i => !i.Skip).All(i => File.Exists(i.Dst) && File.Exists(i.Src)), "복사 뒤 원본·사본 모두 있음");
                var u = Organizer.Undo(Organizer.LastLog(dst), dst);
                Check(u.ok == 6 && u.errors.Count == 0, $"복사 되돌리기 6개 (실제 {u.ok}, 문제 {u.errors.Count})");
                Check(!Directory.EnumerateFiles(dst, "*.*", SearchOption.TopDirectoryOnly).Any() && !Directory.GetDirectories(dst).Any(d => Path.GetFileName(d) != Organizer.LogDir), "되돌린 뒤 결과 폴더가 비었음");

                // 3) 이동 → 되돌리기 (이름 그대로, 날짜별)
                var o2 = new Options { Src = src, Dst = dst, Sub = true, Layout = 3, Naming = 0, Move = true, SkipDup = true };
                var items2 = Organizer.Plan(o2, s => { }, CancellationToken.None);
                var r2 = Organizer.Run(o2, items2, (a, b) => { }, CancellationToken.None);
                Check(r2.done == 6 && !File.Exists(exif) && File.Exists(Path.Combine(dst, "2025-08-15", "2025-08-15_143005.jpg")), "이동: 원본 자리에서 옮겨지고 날짜_시간 이름");
                Check(File.Exists(Path.Combine(src, "하위폴더", "복사본.jpg")), "이동: 건너뛴 같은 사진은 그대로");
                var u2 = Organizer.Undo(Organizer.LastLog(dst), dst);
                Check(u2.ok == 6 && File.Exists(exif) && File.Exists(nodate), "이동 되돌리기: 원래 자리로 돌아옴");
                Check(Organizer.LastLog(dst) == null, "되돌린 기록은 다시 되돌리지 않음");
            }
            catch (Exception ex) { fails++; log.AppendLine("[오류] " + ex); }
            log.AppendLine(fails == 0 ? "== 모두 통과" : $"== 실패 {fails}건");
            File.WriteAllText(Path.Combine(dir, "selftest.txt"), log.ToString(), new UTF8Encoding(true));
            return fails;
        }

        static int seed = 1;
        static Color Next() { seed++; return Color.FromArgb((seed * 53) % 256, (seed * 97) % 256, (seed * 31) % 256); }

        static void MakePng(string path)
        {
            using (var b = new Bitmap(40, 30)) { using (var g = Graphics.FromImage(b)) g.Clear(Next()); b.Save(path, ImageFormat.Png); }
        }

        static void MakeJpeg(string path, string exifDate)
        {
            using (var b = new Bitmap(64, 48))
            {
                using (var g = Graphics.FromImage(b)) g.Clear(Next());
                if (exifDate != null)
                {
                    var p = (PropertyItem)FormatterServices.GetUninitializedObject(typeof(PropertyItem));
                    var bytes = Encoding.ASCII.GetBytes(exifDate + "\0");
                    p.Id = 0x9003; p.Type = 2; p.Len = bytes.Length; p.Value = bytes;
                    b.SetPropertyItem(p);
                }
                b.Save(path, ImageFormat.Jpeg);
            }
        }
    }
}
