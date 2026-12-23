using System;

namespace Match3.Game
{
    /// <summary>
    /// 棋盘运行器：玩家操作一次，按固定顺序跑各个系统，一口气算到稳定。
    /// 不读时间，不分帧；同样的配置、种子和操作，在哪里跑结果都一样。
    /// <para>它可以先后跑任意多局，但里面有重复使用的临时空间，同一时刻只能给一个线程用。</para>
    /// </summary>
    public sealed class BoardRunner
    {
        /// <summary>规则代码的版本。改动会让同样的操作算出不同结果时加一，旧录像就不再拿来校验。</summary>
        public const int RulesVersion = 1;

        /// <summary>一步里最多消几轮。正常玩不会到，只防配置错误造成停不下来。</summary>
        const int MaxRounds = 1000;

        readonly Lifecycle lifecycle;
        readonly OpeningSystem opening;
        readonly ActionSystem action;
        readonly MatchSystem match = new MatchSystem();
        readonly AttackSystem attack;
        readonly FallSystem fall = new FallSystem();
        readonly RefillSystem refill;

        public BoardRunner()
        {
            var reactions = new Reactions(GameSystems.Reactions);
            lifecycle = new Lifecycle(reactions);
            opening = new OpeningSystem(lifecycle);
            action = new ActionSystem(reactions, match);
            attack = new AttackSystem(lifecycle);
            refill = new RefillSystem(lifecycle);
        }

        /// <summary>开一局。返回时盘面已经稳定。</summary>
        public GameState NewGame(GameConfig config, ulong seed)
        {
            var state = new GameState(config, seed);
            opening.Run(state);
            Settle(state);
            state.Events.Clear();
            return state;
        }

        /// <summary>玩家操作一次，算到盘面稳定。操作不成立时局面不变，也不花步数。</summary>
        public StepResult Step(GameState state, PlayerInput input)
        {
            state.Events.Clear();
            var reject = state.Outcome == Outcome.Playing ? action.Run(state, input) : Reject.GameOver;
            if (reject == Reject.None)
            {
                Settle(state);
                state.StepCount++;
                state.MovesLeft--;
                if (state.MovesLeft == 0) state.Outcome = Outcome.OutOfMoves;
            }
            return new StepResult(reject, state.Events, state.Outcome, state.MovesLeft, state.Checksum());
        }

        /// <summary>凭空放一个棋子，算到盘面稳定。不算一步，只给 <see cref="Sandbox"/> 用。</summary>
        internal void Place(GameState state, int piece, int cell, Colors color)
        {
            state.Events.Clear();
            lifecycle.Spawn(state, piece, cell, color);
            Settle(state);
        }

        /// <summary>连线 → 攻击结算 → 下落 → 补充，反复到没有新的连线。顺序就写死在这里。</summary>
        void Settle(GameState state)
        {
            for (int round = 0; round < MaxRounds; round++)
            {
                match.Run(state);
                if (state.Attacks.Count > 0) attack.Run(state);
                else if (round > 0) return;   // 第一轮没有攻击也往下走：开局时可能有空格要落、要补
                fall.Run(state);
                refill.Run(state);
            }
            throw new InvalidOperationException("消了 " + MaxRounds + " 轮还没有停下来，请检查关卡 " + state.Config.Level.Id + " 的颜色和补充配置。");
        }
    }
}
