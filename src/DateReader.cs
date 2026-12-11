using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Dandi
{
    /// 사진·동영상이 찍힌 날짜를 찾는다. 순서: ① 사진 속 촬영 정보(EXIF) ② 윈도우가 읽은 촬영·녹화 날짜 ③ 파일 이름 속 날짜 ④ 파일 날짜
    static class DateReader
    {
        public static (DateTime when, string from) Read(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".jpg" || ext == ".jpeg" || ext == ".tif" || ext == ".tiff")
            {
                var d = Exif(path);
                if (d.HasValue) return (d.Value, "촬영 정보");
            }
            var s = ShellDate(path);
            if (s.HasValue) return (s.Value, Organizer.IsVideo(ext) ? "녹화 정보" : "촬영 정보");
            var n = FromName(Path.GetFileNameWithoutExtension(path));
            if (n.HasValue) return (n.Value, "파일 이름");
            var fi = new FileInfo(path);
            var t = fi.LastWriteTime < fi.CreationTime ? fi.LastWriteTime : fi.CreationTime;
            return (t, "파일 날짜");
        }

        static bool Sane(DateTime d) => d.Year >= 1990 && d <= DateTime.Now.AddDays(2);

        // ① EXIF: 0x9003 원본 촬영 시각 → 0x9004 → 0x0132
        static DateTime? Exif(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var img = Image.FromStream(fs, false, false))
                {
                    foreach (int id in new[] { 0x9003, 0x9004, 0x0132 })
                    {
                        if (Array.IndexOf(img.PropertyIdList, id) < 0) continue;
                        var p = img.GetPropertyItem(id);
                        string txt = System.Text.Encoding.ASCII.GetString(p.Value).Trim('\0', ' ');
                        if (DateTime.TryParseExact(txt, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && Sane(d)) return d;
                    }
                }
            }
            catch { }
            return null;
        }

        // ③ 파일 이름 속 날짜: IMG_20241205_123456, KakaoTalk_20241205_..., Screenshot_2024-12-05-12-34-56, 스크린샷 2024-12-05 123456 등
        static readonly Regex NameRx = new Regex(@"(?<!\d)(20\d{2}|19\d{2})[-_. ]?(0[1-9]|1[0-2])[-_. ]?(0[1-9]|[12]\d|3[01])(?:[-_ T.]?([01]\d|2[0-3])[-_.:]?([0-5]\d)[-_.:]?([0-5]\d))?", RegexOptions.Compiled);
        public static DateTime? FromName(string name)
        {
            var m = NameRx.Match(name);
            if (!m.Success) return null;
            try
            {
                int y = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), da = int.Parse(m.Groups[3].Value);
                int h = 0, mi = 0, se = 0;
                if (m.Groups[4].Success) { h = int.Parse(m.Groups[4].Value); mi = int.Parse(m.Groups[5].Value); se = int.Parse(m.Groups[6].Value); }
                var d = new DateTime(y, mo, da, h, mi, se);
                return Sane(d) ? d : (DateTime?)null;
            }
            catch { return null; }
        }

        // ② 윈도우 속성(찍은 날짜 / 미디어 만든 날짜) — HEIC·동영상·PNG 등
        static PROPERTYKEY DateTaken = new PROPERTYKEY(new Guid("14B81DA1-0135-4D31-96D9-6CBFC9671A99"), 36867);
        static PROPERTYKEY MediaEncoded = new PROPERTYKEY(new Guid("2E4B640D-5019-4D84-8B16-D7F3A8E08AAD"), 100);

        static DateTime? ShellDate(string path)
        {
            IPropertyStore ps = null;
            try
            {
                var iid = typeof(IPropertyStore).GUID;
                SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, 0, ref iid, out ps);
                foreach (var key in new[] { DateTaken, MediaEncoded })
                {
                    var k = key;
                    var pv = new PROPVARIANT();
                    if (ps.GetValue(ref k, out pv) != 0) continue;
                    try
                    {
                        if (pv.vt == 64) // VT_FILETIME (UTC)
                        {
                            var d = DateTime.FromFileTimeUtc(pv.ft).ToLocalTime();
                            if (Sane(d)) return d;
                        }
                    }
                    finally { PropVariantClear(ref pv); }
                }
            }
            catch { }
            finally { if (ps != null) Marshal.ReleaseComObject(ps); }
            return null;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct PROPERTYKEY { public Guid fmtid; public uint pid; public PROPERTYKEY(Guid g, uint p) { fmtid = g; pid = p; } }

        [StructLayout(LayoutKind.Explicit)]
        struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public long ft;
            [FieldOffset(8)] public IntPtr p;
            [FieldOffset(16)] public IntPtr p2;
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint c);
            [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
            [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
            [PreserveSig] int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
            [PreserveSig] int Commit();
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHGetPropertyStoreFromParsingName(string path, IntPtr pbc, int flags, ref Guid riid, out IPropertyStore ps);

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PROPVARIANT pv);
    }
}
