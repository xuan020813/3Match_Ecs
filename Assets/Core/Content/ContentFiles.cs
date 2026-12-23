using System.Collections.Generic;
using System.IO;

namespace Match3.Content
{
    /// <summary>从硬盘上的目录读内容文件。Unity 里走 Resources，不用这个。</summary>
    public static class ContentFiles
    {
        /// <summary>名字是相对路径，不带扩展名，例如 <c>pieces/bomb</c>。</summary>
        public static Dictionary<string, string> FromDirectory(string root)
        {
            var files = new Dictionary<string, string>();
            foreach (var path in Directory.GetFiles(root, "*.json", SearchOption.AllDirectories))
            {
                var name = path.Substring(root.Length).Replace('\\', '/').Trim('/');
                files[name.Substring(0, name.Length - ".json".Length)] = File.ReadAllText(path);
            }
            return files;
        }
    }
}
