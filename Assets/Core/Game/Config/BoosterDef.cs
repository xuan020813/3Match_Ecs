using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>用道具时，玩家要在棋盘上选什么。</summary>
    public enum BoosterPick
    {
        [Label("点一格", "点棋盘上的一格，就用在那里")] Cell,
        [Label("换两格", "拖一下，或者先后点挨着的两格")] Pair,
        [Label("不用选", "点图标就用")] None,
    }

    /// <summary>「点一格」的，能选哪些格。</summary>
    public enum BoosterTargets
    {
        [Label("打得动的都行", "只要用了会有什么挨打，就能选")] Any,
        [Label("只有普通棋子", "有颜色、可匹配，没有被盖住的")] Plain,
    }

    /// <summary>一种道具：怎么用，和用了以后有哪些效果。有几个、花多少，是关卡外面的事，这里不管。</summary>
    public sealed class BoosterDef
    {
        /// <param name="effects">都来自 <see cref="BoosterEffects.All"/>。</param>
        public BoosterDef(string id, string name, BoosterPick pick, Blueprint effects, BoosterTargets targets = BoosterTargets.Any, bool endsTurn = true)
        {
            Id = id;
            Name = name;
            Pick = pick;
            Effects = effects;
            Targets = targets;
            EndsTurn = endsTurn;
        }

        public string Id { get; }
        public string Name { get; }
        public BoosterPick Pick { get; }
        public BoosterTargets Targets { get; }
        /// <summary>用完以后，传送、蔓延这些会跟着走一次，像玩家走了一步。不管算不算，都不花步数。</summary>
        public bool EndsTurn { get; }
        public Blueprint Effects { get; }
    }

    /// <summary>道具的一格会怎样，给界面画框用，见 <see cref="BoardRunner.Look"/>。</summary>
    public readonly struct BoosterHit
    {
        public BoosterHit(int cell, bool passing) { Cell = cell; Passing = passing; }
        public readonly int Cell;
        /// <summary>只是顺带挨一下：受溅射的，和盖在选中的颜色上面、替它挨的。</summary>
        public readonly bool Passing;
    }
}
