using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Match3.Tests.Progress
{
    enum RunState { Never, Running, Done, Stopped }

    enum TestOutcome { Passed, Failed, Skipped }

    /// <summary>没通过的一项。</summary>
    [Serializable]
    sealed class FailedTest
    {
        public string name, message, trace;
    }

    /// <summary>一轮测试跑到哪里了。只记数，不认识测试框架，几点钟由外面告诉它。</summary>
    [Serializable]
    sealed class TestRun
    {
        [SerializeField] RunState state;
        [SerializeField] List<string> waiting = new List<string>();   // 还没跑完的，现在这一项也在里面
        [SerializeField] List<FailedTest> failed = new List<FailedTest>();
        [SerializeField] string key = "", current = "";
        [SerializeField] int total, skipped;
        [SerializeField] double started, ended, began, mark;   // 整轮的开始和结束；现在这一项的开始；上一项的结束

        public RunState State => state;
        public int Total => total;
        public int Finished => total - waiting.Count;
        public int Skipped => skipped;
        public int Passed => Finished - failed.Count - skipped;
        public float Part => total == 0 ? 0f : (float)Finished / total;
        public IReadOnlyList<FailedTest> Failed => failed;
        /// <summary>现在这一项的名字，两项之间是空的。</summary>
        public string Current => current;

        public void Start(IEnumerable<string> keys, double now)
        {
            state = RunState.Running;
            waiting = keys.Distinct().ToList();
            failed = new List<FailedTest>();
            total = waiting.Count;
            skipped = 0;
            key = current = "";
            started = ended = began = mark = now;
        }

        public void Begin(string test, string name, double now)
        {
            key = test;
            current = name;
            began = now;
        }

        /// <summary>跑完一项。不在名单里的不理会。</summary>
        public void End(string test, TestOutcome outcome, FailedTest failure, double now, TestTimes times)
        {
            if (!waiting.Contains(test)) return;
            double from = Finished == 0 || key != test ? began : mark;   // 第一项之前要等进入播放，不算它的；后面的把两项之间的空当也算上
            if (outcome != TestOutcome.Skipped) times.Put(test, now - from);
            waiting.Remove(test);
            if (outcome == TestOutcome.Skipped) skipped++;
            if (outcome == TestOutcome.Failed) failed.Add(failure);
            key = current = "";
            mark = began = now;
        }

        /// <summary>整轮结束。还有没跑到的，就是中途停了。</summary>
        public void Finish(double now)
        {
            if (state != RunState.Running) return;
            state = waiting.Count == 0 ? RunState.Done : RunState.Stopped;
            key = current = "";
            ended = now;
        }

        public double Elapsed(double now) => (state == RunState.Running ? now : ended) - started;
        public double CurrentElapsed(double now) => current.Length == 0 ? 0d : now - began;

        /// <summary>大约还要多少秒：照每一项上次的时间，没跑过的照平均。一点根据都没有就是 null。</summary>
        public double? Left(double now, TestTimes times)
        {
            if (state != RunState.Running) return null;
            if (!(times.Average is double usual)) return null;
            double left = 0d;
            foreach (var test in waiting)
            {
                double cost = times.Of(test) ?? usual;
                left += test == key ? Math.Max(0d, cost - (now - began)) : cost;
            }
            return left;
        }
    }
}
