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
    /// 창 없이 가짜 사진으로 미리 보기·복사·이동·되돌리기·폴더 이름 규칙·규칙 저장을 시험한다.
    /// 사용: DandiPhoto.exe --selftest <빈 폴더> [<다른 드라이브의 빈 폴더>]
    static class SelfTest
    {
        static StringBuilder log = new StringBuilder();
        static int fails;
        static void Check(bool ok, string what) { log.AppendLine((ok ? "[통과] " : "[실패] ") + what); if (!ok) fails++; }
        static string Sha(string p) => BitConverter.ToString(FileMover.HashFile(p));

        public static int Run(string dir, string other = null)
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

                // 4) 폴더 이름 규칙
                log.AppendLine("-- 폴더 이름 규칙");
                var day = new DateTime(2026, 12, 18, 10, 0, 0);
                const string site = "대구 수성구 OO아파트";
                Check(FolderRule.Build("{현장명}_{날짜}", site, day, "사진") == "대구 수성구 OO아파트_2026-12-18", "{현장명}_{날짜} → 대구 수성구 OO아파트_2026-12-18");
                Check(FolderRule.Build("{날짜}_{현장명}", site, day, "사진") == "2026-12-18_대구 수성구 OO아파트", "{날짜}_{현장명} → 2026-12-18_대구 수성구 OO아파트");
                Check(FolderRule.Build("{년}/{월}/{현장명}_{날짜}", site, day, "사진") == Path.Combine("2026", "12", "대구 수성구 OO아파트_2026-12-18"), "{년}/{월}/{현장명}_{날짜} → 2026\\12\\대구 수성구 OO아파트_2026-12-18");
                Check(FolderRule.Build("{현장명}/{종류}", site, day, "동영상") == Path.Combine(site, "동영상"), "{현장명}/{종류} → 현장\\동영상");
                string bad = "대구/수성구: \"A동\" <3층>?|*";
                string bb = FolderRule.Build("{현장명}_{날짜}", bad, day, "사진");
                Check(bb == "대구-수성구 A동 3층_2026-12-18" && bb.IndexOfAny(Path.GetInvalidFileNameChars()) < 0, "못 쓰는 글자( \\ / : * ? \" < > | ) 자동으로 바꾸거나 뺌 → " + bb);
                Check(FolderRule.Build("{현장명}_{날짜}", "101동/1502호", day, "사진") == "101동-1502호_2026-12-18", "현장명 속 / 는 폴더를 나누지 않고 - 로 바꿈 (101동-1502호)");
                Check(FolderRule.Build("{현장명}", "CON", day, "사진") == "CON_", "윈도우가 막는 이름(CON) 피함");
                Check(FolderRule.Build("{현장명}. ", "현장 ", day, "사진") == "현장", "폴더 이름 끝의 점·빈칸 지움");
                string emptyMsg = FolderRule.Check("{현장명}_{날짜}", "  ");
                Check(emptyMsg != null && emptyMsg.Contains("현장명 칸을 적어"), "빈 현장명이면 쉬운 안내");
                Check(FolderRule.Check("{날짜}", "") == null, "{현장명}이 없는 규칙은 현장명이 비어도 됨");
                Check(FolderRule.Check("{장소}_{날짜}", site)?.Contains("{장소}") == true, "모르는 낱말 안내");
                Check(FolderRule.Check("{현장명_{날짜}", site) != null, "중괄호 짝 안내");
                Check(FolderRule.Check(" ", site) != null, "빈 규칙 안내");
                string ex1 = FolderRule.Example("{현장명}_{날짜}", site, out bool w1);
                Check(ex1 == "예: 대구 수성구 OO아파트_" + DateTime.Today.ToString("yyyy-MM-dd") && !w1, "미리보기 한 줄: " + ex1);
                string ex2 = FolderRule.Example("{현장명}_{날짜}", "", out bool w2);
                Check(w2 && ex2.Contains("현장명 칸이 비어"), "미리보기: 빈 현장명 주의 — " + ex2);

                var o3 = new Options { Src = src, Dst = dst, Sub = true, Layout = FolderRule.LayoutIndex, Rule = "{년}/{월}/{현장명}_{날짜}", Site = site, Naming = 2, Prefix = "현장", Move = false, SkipDup = true };
                var items3 = Organizer.Plan(o3, s => { }, CancellationToken.None);
                foreach (var it in items3) log.AppendLine($"   {Path.GetFileName(it.Src)} | {it.Date:yyyy-MM-dd} | {it.DateFrom} | {(it.Skip ? it.Note : it.Dst.Substring(dst.Length))}");
                var e3 = items3.First(i => i.Src == exif);
                Check(e3.Dst == Path.Combine(dst, "2025", "08", "대구 수성구 OO아파트_2025-08-15", "현장_2025-08-15_001.jpg"), "규칙 폴더 이름에 사진 촬영 날짜(EXIF) 씀");
                var nd3 = items3.First(i => i.Src == nodate);
                Check(nd3.Dst.StartsWith(Path.Combine(dst, "2021", "05", "대구 수성구 OO아파트_2021-05-05") + "\\"), "촬영 날짜가 없으면 파일 날짜로 폴더 이름");
                var r3 = Organizer.Run(o3, items3, (a, b) => { }, CancellationToken.None);
                Check(r3.done == 6 && r3.errors.Count == 0 && items3.Where(i => !i.Skip).All(i => File.Exists(i.Dst)), "규칙대로 실제 폴더 만들고 복사 6개");
                foreach (var d in Directory.GetDirectories(dst, "*", SearchOption.AllDirectories).Where(x => !x.Contains(Organizer.LogDir)).OrderBy(x => x)) log.AppendLine("   만든 폴더: " + d.Substring(dst.Length));
                var u3 = Organizer.Undo(Organizer.LastLog(dst), dst);
                Check(u3.ok == 6 && !Directory.Exists(Path.Combine(dst, "2025")), "규칙 복사 되돌리기");

                // 5) 규칙 저장·불러오기·지우기 (프로그램을 다시 켠 것처럼 파일에서 다시 읽음)
                log.AppendLine("-- 규칙 저장·불러오기");
                string rf = Path.Combine(dir, "설정", "rules.txt");
                if (File.Exists(rf)) File.Delete(rf);
                var l0 = RuleStore.Load(rf);
                Check(l0.Count == 3 && l0[0].Rule == "{현장명}_{날짜}" && l0[1].Rule == "{날짜}_{현장명}" && l0[2].Rule == "{년}/{월}/{현장명}_{날짜}", "처음엔 기본 규칙 3개");
                l0.Add(new RulePreset { Name = "수성구\t현장", Rule = "{현장명}/{날짜}", Site = site });
                RuleStore.Save(rf, l0);
                var l1 = RuleStore.Load(rf);
                Check(l1.Count == 4 && l1[3].Name == "수성구 현장" && l1[3].Rule == "{현장명}/{날짜}" && l1[3].Site == site, "저장 → 다시 읽기 (이름·규칙·현장명 그대로)");
                l1.RemoveAt(0); RuleStore.Save(rf, l1);
                var l2 = RuleStore.Load(rf);
                Check(l2.Count == 3 && l2.All(p => p.Name != "현장명_날짜"), "지우기 → 다시 읽어도 지워져 있음");
                RuleStore.Save(rf, new List<RulePreset>());
                Check(RuleStore.Load(rf).Count == 0 && !File.Exists(rf + ".tmp"), "다 지우면 빈 목록 (기본 규칙이 저절로 다시 생기지 않음)");

                // 6) 같은 드라이브 이동 = 이름만 바꿈 (복사·확인 과정을 타지 않음)
                log.AppendLine("-- 안전한 이동");
                string s1 = Path.Combine(dir, "같은드라이브.jpg"), s2 = Path.Combine(dir, "같은드라이브_옮김.jpg");
                if (File.Exists(s2)) File.Delete(s2);
                File.Copy(exif, s1, true);
                string h1 = Sha(s1);
                bool copied = false;
                FileMover.TestAfterCopy = t => copied = true;
                var mv = FileMover.Move(s1, s2);
                FileMover.TestAfterCopy = null;
                Check(mv == FileMover.Result.Moved && !copied && !File.Exists(s1) && Sha(s2) == h1, "같은 드라이브는 그대로 이동");
                File.Delete(s2);

                // 7) 다른 드라이브로 이동: 복사 → 크기·SHA-256 확인 → 원본 지우기
                if (other == null) log.AppendLine("[건너뜀] 다른 드라이브 시험 (두 번째 폴더를 주지 않음)");
                else
                {
                    string odst = Path.Combine(other, "원본_정리");
                    if (Directory.Exists(odst)) Directory.Delete(odst, true);
                    var o4 = new Options { Src = src, Dst = odst, Sub = true, Layout = FolderRule.LayoutIndex, Rule = "{현장명}_{날짜}", Site = site, Naming = 0, Move = true, SkipDup = true };
                    var items4 = Organizer.Plan(o4, s => { }, CancellationToken.None);
                    var moved = items4.Where(i => !i.Skip).ToList();
                    var hash = moved.ToDictionary(i => i.Src, i => Sha(i.Src));
                    var wt = moved.ToDictionary(i => i.Src, i => File.GetLastWriteTimeUtc(i.Src));
                    var r4 = Organizer.Run(o4, items4, (a, b) => { }, CancellationToken.None);
                    Check(r4.done == 6 && r4.errors.Count == 0, $"다른 드라이브({Path.GetPathRoot(odst)})로 이동 6개 (문제 {r4.errors.Count})");
                    Check(moved.All(i => !File.Exists(i.Src) && File.Exists(i.Dst) && Sha(i.Dst) == hash[i.Src]), "새 자리 파일 내용(SHA-256)이 원본과 똑같고, 그다음에 원본이 지워짐");
                    Check(moved.All(i => File.GetLastWriteTimeUtc(i.Dst) == wt[i.Src]), "파일 날짜(수정한 날짜) 그대로");
                    Check(!Directory.GetFiles(odst, "*.단디복사중", SearchOption.AllDirectories).Any(), "임시 복사 파일이 남지 않음");
                    Check(File.ReadAllText(Organizer.LastLog(odst)).Split('\n').Skip(1).Where(l => l.Trim().Length > 0).All(l => l.StartsWith("이동\t")), "기록에 '이동'으로 남음");
                    var u4 = Organizer.Undo(Organizer.LastLog(odst), odst);
                    Check(u4.ok == 6 && u4.errors.Count == 0 && moved.All(i => File.Exists(i.Src) && !File.Exists(i.Dst) && Sha(i.Src) == hash[i.Src]), "다른 드라이브에서 되돌리기: 원래 자리로 내용 그대로");

                    // 확인이 틀리면(복사본이 망가지면) 원본을 지우지 않음
                    string t1 = exif, t1dst = Path.Combine(odst, "확인실패.jpg"), th = Sha(exif);
                    FileMover.TestAfterCopy = tmp => { using (var fs = new FileStream(tmp, FileMode.Open, FileAccess.ReadWrite)) { fs.Position = 10; int b = fs.ReadByte(); fs.Position = 10; fs.WriteByte((byte)(b ^ 0xFF)); } };
                    bool threw = false; string why = "";
                    try { FileMover.Move(t1, t1dst); } catch (IOException ioe) { threw = true; why = ioe.Message; }
                    FileMover.TestAfterCopy = null;
                    Check(threw && File.Exists(t1) && Sha(t1) == th && !File.Exists(t1dst) && !Directory.GetFiles(odst, "*.단디복사중", SearchOption.AllDirectories).Any(), "복사본 내용이 다르면 원본을 지우지 않고 임시 파일도 치움 — " + why);

                    // 다른 프로그램이 쓰는 중인(잠긴) 파일은 옮기지 않음
                    bool threw2 = false;
                    using (new FileStream(t1, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        try { FileMover.Move(t1, t1dst); } catch (IOException) { threw2 = true; }
                    Check(threw2 && File.Exists(t1) && Sha(t1) == th && !File.Exists(t1dst), "잠긴 파일은 원본 그대로 두고 오류로 알림");
                    Directory.Delete(odst, true);
                }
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
