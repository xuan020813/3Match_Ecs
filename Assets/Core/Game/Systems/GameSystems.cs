using System.Collections.Generic;

namespace Match3.Game
{
    /// <summary>
    /// 全部反应系统，同一时刻按这里的先后执行。写了新系统就在末尾加一行。
    /// 匹配、攻击结算、合成、寻路的先后、下落、补充是棋盘的固定流程，不在这里，见 <see cref="BoardRunner"/>。
    /// </summary>
    static class GameSystems
    {
        public static readonly IReadOnlyList<IReaction> Reactions = new IReaction[]
        {
            new ColorSystem(),
            new HealthSystem(),
            new TriggerSystem(),
            new ExplosionSystem(),
            new SeekSystem(),
            new AxisSystem(),
            new ColorBallSystem(),
            new DirectionSystem(),
            new GoalSystem(),
            new ClearTogetherSystem(),
            new ChainSystem(),
            new PieceGoalSystem(),
            new ShieldSystem(),
            new RegenSystem(),
            new ColorHitSystem(),
            new ContainerSystem(),
            // 下面几个在「第一次下落结束」时会动棋盘，先后已经定死：往上走 → 传送 → 蔓延 → 到出口收集。
            new ClimbSystem(),
            new BeltSystem(),
            new SpreadSystem(),
            new ExitSystem(),
            new ProducerSystem(),
            new BecomesSystem(),
            new HidesSystem(),
            new RollUpSystem(),
            new TallySystem(),
        };
    }
}
