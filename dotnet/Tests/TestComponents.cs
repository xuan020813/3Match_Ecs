using System.Runtime.CompilerServices;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Tests
{
#pragma warning disable CS0649   // 有的只由读文件来填
    /// <summary>只在测试里有，用来试还没有组件用到的那几种参数和「每颗可配」。</summary>
    [Component("测试装着", "该组件允许在测试里试「选一种棋子」。")]
    struct TestHolder
    {
        [Field("能装")] public PieceSet Allowed;
        [Opening("装着", nameof(Allowed), "空的")] public PieceRef Inside;
    }

    /// <summary>同上，一个组件上有好几项。</summary>
    [Component("测试次数", "该组件允许在测试里试「一串颜色连同次数」和「是或否」。")]
    struct TestCounts
    {
        [Field("能有", Optional = true)] public Colors Options;
        [Field("能换成", Optional = true)] public PieceSet Others;
        [Opening("每色次数", nameof(Options), "没有")] public ColorCounts Counts;
        [Opening("藏着", "没有")] public YesNo Hidden;
    }
#pragma warning restore CS0649

    static class TestComponents
    {
        [ModuleInitializer]
        internal static void Register() => GameComponents.All.Add<TestHolder>().Add<TestCounts>();
    }
}
