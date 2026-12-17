using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Dandi
{
    /// 파일을 안전하게 옮긴다.
    /// · 같은 드라이브: 이름만 바꾸듯 그대로 옮김(내용을 다시 쓰지 않음)
    /// · 다른 드라이브: 복사 → 크기·SHA-256 확인 → 그다음에만 원본 지우기. 확인이 안 되면 원본은 절대 지우지 않음.
    static class FileMover
    {
        public enum Result { Moved, CopiedKeptSource }

        /// 시험용: 복사한 뒤 확인하기 전에 불림(일부러 망가뜨려 확인 실패를 시험)
        internal static Action<string> TestAfterCopy;

        const int ERROR_NOT_SAME_DEVICE = 17;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileEx(string existing, string target, int flags);

        static string Long(string p)
        {
            if (p.Length < 240 || p.StartsWith(@"\\?\")) return p;
            return p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p;
        }

        public static Result Move(string src, string dst)
        {
            src = Path.GetFullPath(src); dst = Path.GetFullPath(dst);
            if (File.Exists(dst)) throw new IOException("같은 이름 파일이 이미 있음");
            // 플래그 0 = 다른 드라이브로는 복사하지 말 것. 같은 드라이브면 이름 바꾸기로 끝난다.
            if (MoveFileEx(Long(src), Long(dst), 0)) return Result.Moved;
            int err = Marshal.GetLastWin32Error();
            if (err != ERROR_NOT_SAME_DEVICE) throw new IOException(new Win32Exception(err).Message);

            CopyVerified(src, dst);
            var attr = File.GetAttributes(src);
            try
            {
                if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(src, attr & ~FileAttributes.ReadOnly);
                File.Delete(src);
                return Result.Moved;
            }
            catch
            {
                try { if (File.Exists(src)) File.SetAttributes(src, attr); } catch { }
                return Result.CopiedKeptSource;
            }
        }

        /// 임시 이름으로 복사 → 크기·SHA-256 비교 → 맞을 때만 진짜 이름으로 바꾼다. 틀리면 임시 파일을 지우고 오류.
        public static void CopyVerified(string src, string dst)
        {
            string dir = Path.GetDirectoryName(dst);
            string tmp = Path.Combine(dir, "~" + Path.GetFileName(dst) + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".단디복사중");
            try
            {
                byte[] h1; long len;
                using (var i = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan))
                using (var o = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
                using (var sha = NewSha256())
                {
                    len = i.Length;
                    var buf = new byte[1 << 20];
                    int n;
                    while ((n = i.Read(buf, 0, buf.Length)) > 0) { sha.TransformBlock(buf, 0, n, null, 0); o.Write(buf, 0, n); }
                    sha.TransformFinalBlock(buf, 0, 0);
                    h1 = sha.Hash;
                    o.Flush(true); // 디스크까지 쓰기
                }
                TestAfterCopy?.Invoke(tmp);
                if (new FileInfo(tmp).Length != len || new FileInfo(src).Length != len) throw new IOException("복사한 파일 크기가 원본과 달라 원본을 지우지 않았습니다");
                if (!h1.SequenceEqual(HashFile(tmp))) throw new IOException("복사한 파일 내용이 원본과 달라 원본을 지우지 않았습니다");
                File.SetCreationTimeUtc(tmp, File.GetCreationTimeUtc(src));
                File.SetLastWriteTimeUtc(tmp, File.GetLastWriteTimeUtc(src));
                File.Move(tmp, dst); // 같은 폴더 안 이름 바꾸기
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
            try
            {
                var a = File.GetAttributes(src) & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive);
                File.SetAttributes(dst, a == 0 ? FileAttributes.Normal : a);
            }
            catch { }
        }

        public static HashAlgorithm NewSha256()
        {
            try { return new SHA256Cng(); } catch { return SHA256.Create(); }
        }

        public static byte[] HashFile(string p)
        {
            using (var s = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20, FileOptions.SequentialScan))
            using (var h = NewSha256()) return h.ComputeHash(s);
        }
    }
}
