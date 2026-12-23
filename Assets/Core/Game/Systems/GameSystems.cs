using System.Collections.Generic;

namespace Match3.Game
{
    /// <summary>
    /// 全部反应系统，同一时刻按这里的先后执行。写了新系统就在末尾加一行。
    /// 连线、攻击结算、下落、补充是棋盘的固定流程，不在这里，见 <see cref="BoardRunner"/>。
    /// </summary>
    static class GameSystems
    {
        public static readonly IReadOnlyList<IReaction> Reactions = new IReaction[]
        {
            new ColorSystem(),
            new HealthSystem(),
            new DetonationSystem(),
            new AttackOnDeathSystem(),
        };
    }
}
