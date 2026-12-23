using System.Linq;
using System.Reflection;

namespace Match3.Tests
{
    static class Repo
    {
        static readonly string Root = typeof(Repo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepoRoot").Value;
        public static string Path(string relative) => System.IO.Path.Combine(Root, relative);
    }
}
