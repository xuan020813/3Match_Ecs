using System;
using System.Collections.Generic;
using System.Linq;

namespace Match3.Tests.Progress
{
    /// <summary>面板上的字。</summary>
    static class ProgressText
    {
        public static string Headline(string kind, TestRun run)
        {
            switch (run.State)
            {
                case RunState.Running: return "正在跑 " + kind + " " + run.Finished + " / " + run.Total;
                case RunState.Stopped: return kind + " 中途停了，跑了 " + run.Finished + " / " + run.Total;
                case RunState.Done: return kind + " 跑完了，" + Counts(run);
                default: return "还没有跑过测试";
            }
        }

        static string Counts(TestRun run)
        {
            if (run.Passed == run.Total) return run.Total + " 项全部通过";
            var parts = new List<string>();
            if (run.Failed.Count > 0) parts.Add(run.Failed.Count + " 项没通过");
            if (run.Skipped > 0) parts.Add(run.Skipped + " 项跳过");
            parts.Add(run.Passed + " 项通过");
            return string.Join("，", parts);
        }

        public static string Clock(TestRun run, double now, TestTimes times)
        {
            if (run.State == RunState.Never) return "";
            string spent = Minutes(run.Elapsed(now));
            if (run.State != RunState.Running) return "用了 " + spent;
            return "已用 " + spent + (run.Left(now, times) is double left && left >= 1d ? "，大约还要 " + Minutes(left) : "");
        }

        public static string Result(TestRun run)
        {
            switch (run.State)
            {
                case RunState.Running: return "正在跑";
                case RunState.Stopped: return "中途停了";
                case RunState.Done: return run.Failed.Count > 0 ? run.Failed.Count + " 项没过" : "通过";
                default: return "还没跑过";
            }
        }

        /// <summary>几分几秒，例如「1:02」。</summary>
        public static string Minutes(double seconds)
        {
            int all = (int)Math.Round(Math.Max(0d, seconds));
            return all / 60 + ":" + (all % 60).ToString("00");
        }

        /// <summary>去掉命名空间，只留类名和方法名；括号里的参数照原样。</summary>
        public static string ShortName(string fullName)
        {
            int bracket = fullName.IndexOf('(');
            string path = bracket < 0 ? fullName : fullName.Substring(0, bracket);
            return string.Join(".", path.Split('.').Reverse().Take(2).Reverse()) + (bracket < 0 ? "" : fullName.Substring(bracket));
        }

        /// <summary>出错的话压成一行，只取前两行。</summary>
        public static string OneLine(string message)
            => string.Join("　", (message ?? "").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).Take(2));
    }
}
