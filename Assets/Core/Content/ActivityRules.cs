using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>收集活动要收集什么。活动表里填的就是这个数，和 Legacy 的 <c>GlobalCollectTargetType</c> 一样，用开了就不能改。</summary>
    public enum ActivityTarget
    {
        [Label("红色水果")] RedFruit = 1,
        [Label("合成的无人机")] Drone = 2,
    }

    /// <summary>
    /// 收集活动的规则：一种目标一个类，写死在这里。加一种，就在 <see cref="ActivityTarget"/> 里加一个值，在这里写一个类，再登记到 <see cref="Rules"/>。
    /// </summary>
    public static class ActivityRules
    {
        static readonly Tally[] Rules = { new RedFruit(), new Drone() };

        /// <summary>被消除的红色水果，怎么消的都算。</summary>
        sealed class RedFruit : Tally
        {
            public RedFruit() : base((int)ActivityTarget.RedFruit) { }
            public override int OfCleared(PieceDef piece, Colors color) => piece.Id == "fruit" && (color & Colors.Red) != 0 ? 1 : 0;
        }

        /// <summary>匹配合成出来的无人机。</summary>
        sealed class Drone : Tally
        {
            public Drone() : base((int)ActivityTarget.Drone) { }
            public override int OfMerged(PieceDef piece) => piece.Id == "drone" ? 1 : 0;
        }

        /// <summary>有没有写这种目标的规则。活动表比客户端新的时候，会有没有的。</summary>
        public static bool Has(ActivityTarget target) => Rules.Any(rule => rule.Id == (int)target);

        /// <summary>
        /// 开着收集活动：这一局里数这几种目标。返回新的一份，原来的不动；开局以前叫，再把返回的交给 <see cref="BoardRunner.NewGame"/>。
        /// 盘面、校验码、录像都和没有活动时一样，所以录像里也不写，后端重算时自己再给一次。
        /// </summary>
        /// <exception cref="ArgumentException">有没写规则的目标，见 <see cref="Has"/>。</exception>
        public static GameConfig WithActivity(this GameConfig config, params ActivityTarget[] targets)
            => config.WithTallies(targets.Distinct().Select(target => Array.Find(Rules, rule => rule.Id == (int)target)
                ?? throw new ArgumentException("没有第 " + (int)target + " 种收集目标的规则。")).ToArray());

        /// <summary>每种目标这一局收集到了几个。只有 <see cref="WithActivity"/> 里写了的。</summary>
        public static IReadOnlyDictionary<ActivityTarget, int> Activity(this GameState state)
            => state.Config.Tallies.ToDictionary(tally => (ActivityTarget)tally.Id, tally => state.Tallies[tally.Id]);
    }
}
