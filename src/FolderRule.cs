using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Dandi
{
    /// 폴더 이름 규칙: {현장명}_{날짜} 처럼 낱말 자리표시로 폴더 이름을 만든다. / 는 폴더 안의 폴더.
    static class FolderRule
    {
        /// ③ 폴더 나누기 목록에서 '내 규칙대로' 자리
        public const int LayoutIndex = 6;
        public const string DefaultRule = "{현장명}_{날짜}";
        public const string Words = "{현장명} {날짜} {년} {월} {일} {년월} {종류}";
        public const string Help = "쓸 수 있는 낱말:  {현장명}   {날짜}=2026-12-18   {년}=2026   {월}=12   {일}=18   {년월}=2026-12   {종류}=사진·동영상…\n" +
                                   "/ 를 넣으면 그 안에 폴더가 하나 더 생깁니다.   폴더 이름에 못 쓰는 글자( \\ / : * ? \" < > | )는 알아서 바꾸거나 뺍니다.";

        static readonly Regex Word = new Regex(@"\{([^{}]*)\}", RegexOptions.Compiled);
        static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

        static string Key(string w)
        {
            switch ((w ?? "").Trim())
            {
                case "현장명": case "현장": return "site";
                case "날짜": return "date";
                case "년": case "연": case "연도": return "y";
                case "월": return "m";
                case "일": return "d";
                case "년월": case "연월": return "ym";
                case "종류": return "kind";
                default: return null;
            }
        }

        /// 현장명 같은 값에서 폴더 이름에 못 쓰는 글자를 바꾸거나 뺀다. ( \ / | → -,  : * ? " < > → 뺌 )
        public static string CleanName(string s, out bool changed)
        {
            s = s ?? "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c < 32) sb.Append(' ');
                else if (c == '\\' || c == '/' || c == '|') sb.Append('-');
                else if (c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>') { }
                else sb.Append(c);
            }
            string r = sb.ToString().Trim(' ', '-').TrimEnd('.', ' ');
            if (r.Length > 60) r = r.Substring(0, 60).TrimEnd('.', ' ');
            changed = r != s.Trim();
            return r;
        }
        public static string CleanName(string s) => CleanName(s, out _);

        static string CleanSegment(string s)
        {
            s = CleanName(s);
            if (s.Length > 100) s = s.Substring(0, 100).TrimEnd('.', ' ');
            string stem = s.Split('.')[0];
            if (Reserved.Contains(stem)) s += "_";
            return s;
        }

        static string Value(string word, string site, DateTime d, string kind)
        {
            switch (Key(word))
            {
                case "site": return CleanName(site);
                case "date": return d.ToString("yyyy-MM-dd");
                case "y": return d.ToString("yyyy");
                case "m": return d.ToString("MM");
                case "d": return d.ToString("dd");
                case "ym": return d.ToString("yyyy-MM");
                case "kind": return kind ?? "";
                default: return null;
            }
        }

        /// 규칙으로 폴더 경로(넣을 폴더 기준)를 만든다. 예: {년}/{월}/{현장명}_{날짜} → 2026\12\대구 수성구 OO아파트_2026-12-18
        public static string Build(string rule, string site, DateTime date, string kind)
        {
            var parts = new List<string>();
            foreach (var raw in (rule ?? "").Split('/', '\\'))
            {
                string seg = Word.Replace(raw, m => Value(m.Groups[1].Value, site, date, kind) ?? m.Value);
                seg = CleanSegment(seg);
                if (seg.Length > 0) parts.Add(seg);
            }
            return parts.Count == 0 ? "" : Path.Combine(parts.ToArray());
        }

        public static bool UsesSite(string rule) => Word.Matches(rule ?? "").Cast<Match>().Any(m => Key(m.Groups[1].Value) == "site");

        /// 규칙에 문제가 있으면 쉬운 안내 글을, 괜찮으면 null 을 돌려준다.
        public static string Check(string rule, string site)
        {
            rule = (rule ?? "").Trim();
            if (rule.Length == 0) return "폴더 이름 규칙 칸이 비어 있습니다.\n예: " + DefaultRule;
            var unknown = Word.Matches(rule).Cast<Match>().Where(m => Key(m.Groups[1].Value) == null).Select(m => m.Value).Distinct().ToArray();
            if (unknown.Length > 0) return "규칙에 모르는 낱말이 있습니다: " + string.Join(" ", unknown) + "\n쓸 수 있는 낱말: " + Words;
            string rest = Word.Replace(rule, "");
            if (rest.Contains("{") || rest.Contains("}")) return "규칙의 중괄호 { } 짝이 맞지 않습니다.\n예: " + DefaultRule;
            if (UsesSite(rule) && CleanName(site).Length == 0)
                return "현장명 칸을 적어 주세요. (예: 대구 수성구 OO아파트)\n현장명 없이 정리하려면 규칙에서 {현장명} 을 빼세요.";
            if (Build(rule, site, DateTime.Today, "사진").Length == 0) return "이 규칙으로는 폴더 이름이 비게 됩니다. 낱말이나 글자를 넣어 주세요.\n예: " + DefaultRule;
            return null;
        }

        /// 규칙 칸 아래 미리보기 한 줄. warn = 주의 글(주황)로 보여야 하면 true
        public static string Example(string rule, string site, out bool warn)
        {
            warn = false;
            rule = (rule ?? "").Trim();
            if (rule.Length == 0) { warn = true; return "⚠ 규칙을 적어 주세요.  예: " + DefaultRule; }
            string err = Check(rule, "현장명");
            if (err != null) { warn = true; return "⚠ " + err.Split('\n')[0]; }
            bool emptySite = UsesSite(rule) && CleanName(site).Length == 0;
            string shown = emptySite ? "(현장명)" : site;
            string ex = Build(rule, shown, DateTime.Today, "사진").Replace("\\", " \\ ");
            CleanName(site, out bool changed);
            string tail = "";
            if (emptySite) { warn = true; tail = "     ⚠ 현장명 칸이 비어 있어요"; }
            else if (UsesSite(rule) && changed) tail = "     (현장명에서 폴더 이름에 못 쓰는 글자는 바꿨어요)";
            else if (!UsesSite(rule) && CleanName(site).Length > 0) tail = "     (이 규칙에는 {현장명}이 없어 현장명은 안 씁니다)";
            return "예: " + ex + tail;
        }
    }

    /// 이름 붙여 저장한 규칙 하나
    class RulePreset
    {
        public string Name = "", Rule = "", Site = "";
        public override string ToString() => Name + (Site.Length > 0 ? "   (현장명: " + Site + ")" : "");
    }

    /// 저장한 규칙 목록 — %AppData%\DandiPhoto\rules.txt (한 줄에 이름 [탭] 규칙 [탭] 현장명)
    static class RuleStore
    {
        public static string DefaultFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DandiPhoto", "rules.txt");

        public static List<RulePreset> Defaults() => new List<RulePreset> {
            new RulePreset { Name = "현장명_날짜", Rule = "{현장명}_{날짜}" },
            new RulePreset { Name = "날짜_현장명", Rule = "{날짜}_{현장명}" },
            new RulePreset { Name = "년/월/현장명_날짜", Rule = "{년}/{월}/{현장명}_{날짜}" },
        };

        static string One(string s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

        /// 파일이 없으면 기본 규칙 3개. (한 번 저장한 뒤에는 파일 내용 그대로 — 다 지웠으면 빈 목록)
        public static List<RulePreset> Load(string file)
        {
            if (!File.Exists(file)) return Defaults();
            var list = new List<RulePreset>();
            foreach (var line in File.ReadAllLines(file, Encoding.UTF8))
            {
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var a = line.Split('\t');
                if (a.Length < 2 || One(a[0]).Length == 0 || One(a[1]).Length == 0) continue;
                list.Add(new RulePreset { Name = One(a[0]), Rule = One(a[1]), Site = a.Length > 2 ? One(a[2]) : "" });
            }
            return list;
        }

        public static void Save(string file, List<RulePreset> list)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var lines = new List<string> { "# 단디 사진정리 — 저장한 폴더 이름 규칙 (한 줄에: 이름 [탭] 규칙 [탭] 현장명)" };
            lines.AddRange(list.Select(p => One(p.Name) + "\t" + One(p.Rule) + "\t" + One(p.Site)));
            string tmp = file + ".tmp";
            File.WriteAllLines(tmp, lines, new UTF8Encoding(true));
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }
    }
}
