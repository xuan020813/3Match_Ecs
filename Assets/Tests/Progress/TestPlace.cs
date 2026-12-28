using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Match3.Tests.Progress
{
    /// <summary>没通过的那一项在哪个文件的哪一行。</summary>
    static class TestPlace
    {
        const string Folder = "Assets/Tests/", Own = Folder + "Progress/";   // 后一个是这个面板自己
        static readonly Regex Frame = new Regex(@"(?:in |\(at )(?<file>[^\r\n]+?\.cs):(?:line )?(?<line>\d+)");

        /// <summary>先看出错的调用记录里最靠里的那一行测试代码；没有就去找这个方法写在哪里。都没有就是 null。</summary>
        public static (string File, int Line)? Find(FailedTest test)
        {
            foreach (Match match in Frame.Matches(test.trace ?? ""))
            {
                string file = match.Groups["file"].Value.Replace('\\', '/');
                int at = file.IndexOf(Folder, System.StringComparison.Ordinal);
                if (at >= 0 && string.CompareOrdinal(file, at, Own, 0, Own.Length) != 0) return (file.Substring(at), int.Parse(match.Groups["line"].Value));
            }
            return Declared(test.name.Split('(')[0].Split('.').Last());
        }

        static (string, int)? Declared(string method)
        {
            var declared = new Regex(@"\b(void|IEnumerator)\s+" + Regex.Escape(method) + @"\s*\(");
            foreach (var file in Directory.GetFiles(Folder, "*.cs", SearchOption.AllDirectories))
            {
                var lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                    if (declared.IsMatch(lines[i])) return (file.Replace('\\', '/'), i + 1);
            }
            return null;
        }
    }
}
