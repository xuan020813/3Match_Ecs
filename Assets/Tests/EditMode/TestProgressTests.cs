using System.Linq;
using Match3.Tests.Progress;
using NUnit.Framework;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    /// <summary>「测试进度」面板的记数、估时间和文字。用的都是自己新建的一份，不碰正在记的那一份。</summary>
    public class TestProgressTests
    {
        TestTimes times;
        TestRun run;

        void Pass(string test, double from, double to)
        {
            run.Begin(test, test, from);
            run.End(test, TestOutcome.Passed, null, to, times);
        }

        [SetUp]
        public void Begin() => (times, run) = (new TestTimes(), new TestRun());

        [Test]
        public void It_counts_what_is_finished()
        {
            Assert.AreEqual(("还没有跑过测试", "", "还没跑过"), (ProgressText.Headline("场景测试", run), ProgressText.Clock(run, 5d, times), ProgressText.Result(run)));
            run.Start(new[] { "a", "b", "c", "d" }, 100d);
            Pass("a", 103d, 104d);
            run.Begin("b", "乙", 104.5d);
            Assert.AreEqual((RunState.Running, 1, 4, "乙"), (run.State, run.Finished, run.Total, run.Current));
            Assert.AreEqual((62d, 57.5d), (run.Elapsed(162d), run.CurrentElapsed(162d)));
            Assert.AreEqual("正在跑 场景测试 1 / 4", ProgressText.Headline("场景测试", run));

            run.End("b", TestOutcome.Failed, new FailedTest { name = "乙" }, 162d, times);
            Assert.AreEqual(("", "乙"), (run.Current, run.Failed.Single().name), "一出错就列出来");
            run.End("c", TestOutcome.Skipped, null, 162d, times);
            run.End("c", TestOutcome.Skipped, null, 162d, times);
            run.End("别处的", TestOutcome.Failed, null, 162d, times);
            Assert.AreEqual((3, 1, 1), (run.Finished, run.Skipped, run.Passed), "报两次只算一次，名单外的不算");
            Pass("d", 162d, 163d);
            run.Finish(165d);
            Assert.AreEqual((RunState.Done, 65d), (run.State, run.Elapsed(999d)), "停了以后不再走");
            Assert.AreEqual("场景测试 跑完了，1 项没通过，1 项跳过，2 项通过", ProgressText.Headline("场景测试", run));
            Assert.AreEqual(("用了 1:05", "1 项没过"), (ProgressText.Clock(run, 999d, times), ProgressText.Result(run)));
        }

        [Test]
        public void A_new_round_starts_from_nothing()
        {
            run.Start(new[] { "a" }, 0d);
            run.End("a", TestOutcome.Failed, new FailedTest(), 1d, times);
            run.Finish(1d);
            run.Start(new[] { "a", "a" }, 10d);
            Assert.AreEqual((1, 0, 0, 0d), (run.Total, run.Finished, run.Failed.Count, run.Elapsed(10d)));
            Pass("a", 10d, 11d);
            run.Finish(11d);
            Assert.AreEqual(("编辑模式 跑完了，1 项全部通过", "通过"), (ProgressText.Headline("编辑模式", run), ProgressText.Result(run)));
        }

        [Test]
        public void Stopping_halfway_is_not_a_pass()
        {
            run.Start(new[] { "a", "b" }, 0d);
            Pass("a", 0d, 1d);
            run.Finish(2d);
            Assert.AreEqual(("编辑模式 中途停了，跑了 1 / 2", "中途停了", "用了 0:02"), (ProgressText.Headline("编辑模式", run), ProgressText.Result(run), ProgressText.Clock(run, 9d, times)));
        }

        /// <summary>照上次的时间估，没跑过的照平均；现在这一项已经跑掉的要减去，超了也不会变成负的。</summary>
        [Test]
        public void The_time_left_comes_from_the_last_round()
        {
            run.Start(new[] { "a", "b", "c" }, 0d);
            Assert.IsNull(run.Left(0d, times), "第一次跑，还没有根据");
            Assert.AreEqual("已用 0:03", ProgressText.Clock(run, 3d, times));
            Pass("a", 5d, 7d);
            Pass("b", 8d, 13d);
            Assert.AreEqual((2d, 6d), (times.Of("a").Value, times.Of("b").Value), "进入播放的时间不算第一项的，两项之间的空当算后一项的");
            Assert.AreEqual(4d, run.Left(13d, times));
            run.Begin("c", "c", 13d);
            Assert.AreEqual(3d, run.Left(14d, times));
            Assert.AreEqual(0d, run.Left(50d, times));
            Assert.AreEqual("已用 0:14，大约还要 0:03", ProgressText.Clock(run, 14d, times));
            Assert.AreEqual("已用 0:50", ProgressText.Clock(run, 50d, times), "超了就不写了，免得一直是 0:00");
        }

        /// <summary>进出播放、重新编译时，Unity 会把它存下来再读回来。</summary>
        [Test]
        public void It_survives_a_reload()
        {
            run.Start(new[] { "a", "b" }, 0d);
            Pass("a", 0d, 2d);
            run.Begin("b", "乙", 2d);
            var back = JsonUtility.FromJson<TestRun>(JsonUtility.ToJson(run));
            var known = JsonUtility.FromJson<TestTimes>(JsonUtility.ToJson(times));
            Assert.AreEqual((RunState.Running, 1, 2, "乙"), (back.State, back.Finished, back.Total, back.Current));
            Assert.AreEqual((2d, 1d), (known.Of("a").Value, back.Left(3d, known).Value));
            known.Put("a", 5d);
            Assert.AreEqual(5d, known.Average);
        }

        [Test]
        public void Names_and_messages_fit_on_a_line()
        {
            Assert.AreEqual("BoardRulesTests.Each_card(\"a.b\")", ProgressText.ShortName("Match3.Tests.EditMode.BoardRulesTests.Each_card(\"a.b\")"));
            Assert.AreEqual("Alone", ProgressText.ShortName("Alone"));
            Assert.AreEqual("Expected: 9　But was:  8", ProgressText.OneLine("  Expected: 9\r\n\n  But was:  8\n  At index 3\n"));
            Assert.AreEqual("", ProgressText.OneLine(null));
            Assert.AreEqual(("0:00", "0:59", "1:00", "61:01"), (ProgressText.Minutes(-2d), ProgressText.Minutes(59.4d), ProgressText.Minutes(59.6d), ProgressText.Minutes(3661d)));
        }

        [Test]
        public void A_failure_leads_to_its_line()
        {
            const string Deep = "at Match3.Game.BoardRunner.Step () [0x00001] in G:\\X\\Assets\\Core\\Game\\BoardRunner.cs:77 \n"
                + "at Match3.Tests.EditMode.A.Help () [0x00001] in G:\\X\\Assets\\Tests\\EditMode\\A.Help.cs:12 \nat Match3.Tests.EditMode.A.B () [0x0] in G:\\X\\Assets\\Tests\\EditMode\\A.cs:34 \n";
            Assert.AreEqual(("Assets/Tests/EditMode/A.Help.cs", 12), TestPlace.Find(new FailedTest { name = "A.B", trace = Deep }));
            Assert.AreEqual(("Assets/Tests/PlayMode/C.cs", 5), TestPlace.Find(new FailedTest { name = "C.D", trace = "C:D () (at Assets/Tests/PlayMode/C.cs:5)" }));

            const string Own = "at Match3.Tests.Progress.X.Y () [0x0] in G:\\X\\Assets\\Tests\\Progress\\X.cs:3 \n";
            Assert.AreEqual(("Assets/Tests/EditMode/A.Help.cs", 12), TestPlace.Find(new FailedTest { name = "A.B", trace = Own + Deep }), "这个面板自己的代码不算");

            var found = TestPlace.Find(new FailedTest { name = nameof(TestProgressTests) + "." + nameof(A_failure_leads_to_its_line) + "(1)" });
            Assert.AreEqual("Assets/Tests/EditMode/TestProgressTests.cs", found?.File, "没有调用记录，就找这个方法写在哪里");
            StringAssert.Contains(nameof(A_failure_leads_to_its_line), System.IO.File.ReadAllLines(found.Value.File)[found.Value.Line - 1]);
            Assert.IsNull(TestPlace.Find(new FailedTest { name = "没有.这一项", trace = "" }));
        }
    }
}
