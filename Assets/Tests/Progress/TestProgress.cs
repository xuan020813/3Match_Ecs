using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Match3.Tests.Progress
{
    /// <summary>
    /// 听测试框架报进度，记下两种测试最近一次跑得怎么样，同时画在 Unity 右下角的状态栏里。
    /// 从哪里开始跑都听得到。重新编译、进出播放都还在，关掉 Unity 才忘。
    /// </summary>
    sealed class TestProgress : ScriptableSingleton<TestProgress>
    {
        const double LookEvery = 0.25d;
        const int NoBar = -1;

        [SerializeField] TestRun edit = new TestRun(), play = new TestRun();
        [SerializeField] TestTimes editTimes = new TestTimes(), playTimes = new TestTimes();   // 两种快慢差得远，平均分开算
        [SerializeField] bool playLast;   // 最近一次是场景测试
        [SerializeField] int bar = NoBar;

        public TestRun Edit => edit;
        public TestRun Play => play;
        public TestTimes Times => playLast ? playTimes : editTimes;
        /// <summary>正在跑的，或者最后跑的那一种。</summary>
        public TestRun Latest => playLast ? play : edit;
        public string LatestKind => playLast ? "场景测试" : "编辑模式";
        public static double Now => EditorApplication.timeSinceStartup;

        [InitializeOnLoadMethod]
        static void Listen()
        {
            TestRunnerApi.RegisterTestCallback(new Listener());
            double next = 0d;
            EditorApplication.update += () =>
            {
                if (Now < next) return;
                next = Now + LookEvery;
                if (instance.Latest.State != RunState.Running) return;
                if (!StillActive) instance.Close();
                DrawWindow();
            };
        }

        /// <summary>
        /// 测试框架还有没有在跑。中途取消时它不会报「结束」，只能去问；这个问法没有公开，换了版本问不到时就当还在跑，等下一轮开始再盖掉。
        /// </summary>
        static bool StillActive => !(active?.Invoke(null, null) is false);
        static readonly MethodInfo active = typeof(TestRunnerApi).GetMethod("IsRunActive", BindingFlags.Static | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

        /// <summary>编辑模式的测试会占住 Unity，要马上画。播放的时候面板自己会刷新，不去插手，免得打扰正在测鼠标的。</summary>
        static void DrawWindow()
        {
            if (!EditorApplication.isPlaying) TestProgressWindow.DrawNow();
        }

        void Open(ITestAdaptor root)
        {
            var tests = Leaves(root).ToList();
            if (tests.Count == 0) return;
            if (Latest.State == RunState.Running) Close();
            playLast = EditorApplication.isPlaying;   // 场景测试进了播放才报开始，这时每一项上写的种类是空的
            Latest.Start(tests.Select(test => test.UniqueName), Now);
            RemoveBar();
            bar = UnityEditor.Progress.Start(LatestKind);
            Report();
        }

        void Close()
        {
            Latest.Finish(Now);
            if (!UnityEditor.Progress.Exists(bar)) return;
            UnityEditor.Progress.Finish(bar, Latest.State == RunState.Stopped ? UnityEditor.Progress.Status.Canceled
                : Latest.Failed.Count > 0 ? UnityEditor.Progress.Status.Failed : UnityEditor.Progress.Status.Succeeded);
        }

        void RemoveBar()
        {
            if (UnityEditor.Progress.Exists(bar)) UnityEditor.Progress.Remove(bar);
            bar = NoBar;
        }

        void Report()
        {
            if (UnityEditor.Progress.Exists(bar)) UnityEditor.Progress.Report(bar, Latest.Finished, Latest.Total, Latest.Finished + " / " + Latest.Total);
        }

        static IEnumerable<ITestAdaptor> Leaves(ITestAdaptor test) => test.IsSuite ? test.Children.SelectMany(Leaves) : new[] { test };

        void End(ITestResultAdaptor result)
        {
            var outcome = result.TestStatus == TestStatus.Failed ? TestOutcome.Failed : result.TestStatus == TestStatus.Passed ? TestOutcome.Passed : TestOutcome.Skipped;
            var failure = new FailedTest { name = ProgressText.ShortName(result.Test.FullName), message = ProgressText.OneLine(result.Message), trace = result.StackTrace };
            Latest.End(result.Test.UniqueName, outcome, failure, Now, Times);
        }

        /// <summary>一组的准备工作出错时，里面的每一项不会单独报，结束时一起补上。</summary>
        void EndRest(ITestResultAdaptor result)
        {
            if (result.Test.IsSuite) foreach (var child in result.Children) EndRest(child);
            else End(result);
        }

        sealed class Listener : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) => instance.Open(testsToRun);

            public void TestStarted(ITestAdaptor test)
            {
                if (test.IsSuite) return;
                instance.Latest.Begin(test.UniqueName, test.Name, Now);
                DrawWindow();
            }

            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.Test.IsSuite) return;
                instance.End(result);
                instance.Report();
            }

            public void RunFinished(ITestResultAdaptor result)
            {
                if (instance.Latest.State != RunState.Running) return;
                instance.EndRest(result);
                instance.Report();
                instance.Close();
            }
        }
    }
}
