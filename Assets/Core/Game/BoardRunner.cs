using System;
using System.Collections.Generic;
using Match3.Ecs;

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
        public const int RulesVersion = 11;

        /// <summary>一步里最多消几轮。正常玩不会到，只防配置错误造成停不下来。</summary>
        const int MaxRounds = 1000;

        readonly Reactions reactions;
        readonly OpeningSystem opening;
        readonly ActionSystem action;
        readonly MatchSystem match;
        readonly MergeSystem merge = new MergeSystem();
        readonly AttackSystem attack = new AttackSystem();
        readonly FallSystem fall = new FallSystem();

        public BoardRunner() : this(GameSystems.Reactions) { }

        /// <param name="systems">反应系统，平常都是 <see cref="GameSystems.Reactions"/>；测试时可以多加几个。</param>
        internal BoardRunner(IReadOnlyList<IReaction> systems)
        {
            reactions = new Reactions(systems);
            match = new MatchSystem(merge);
            action = new ActionSystem(match, merge);
            opening = new OpeningSystem(fall, action);
        }

        /// <summary>开一局。返回时盘面已经稳定。</summary>
        /// <param name="keys">开局带着哪些 key，见 <see cref="BoardRules.Replaces"/>。只在这里用一次，后面全都照换好的配置走。</param>
        public GameState NewGame(GameConfig config, ulong seed, IEnumerable<string> keys = null)
        {
            var state = new GameState(config.With(keys), seed, reactions);
            opening.Run(state);
            Settle(state);
            state.Events.Clear();
            state.ColorsSet.Clear();
            state.Opened = true;
            GoalSystem.Open(state);
            return state;
        }

        /// <summary>只把关卡里指定的棋子摆上，随机的格子空着，也不往下算。编辑关卡时看的就是这个样子，见 <see cref="Sandbox.Lay"/>。</summary>
        internal GameState Lay(GameConfig config)
        {
            var state = new GameState(config, 1, reactions);
            opening.Lay(state);
            state.Events.Clear();
            return state;
        }

        /// <summary>玩家操作一次，算到盘面稳定。操作不成立时局面不变，也不花步数。</summary>
        public StepResult Step(GameState state, PlayerInput input)
        {
            state.Events.Clear();
            state.Input = input;
            var reject = state.Outcome == Outcome.Playing ? action.Run(state, input) : Reject.GameOver;
            if (reject == Reject.None)
            {
                Settle(state, turn: true, landing: input.To, other: input.From);
                state.StepCount++;
                state.MovesLeft--;
                if (GoalSystem.AllDone(state)) state.Outcome = Outcome.Won;
                else if (state.MovesLeft == 0) state.Outcome = Outcome.OutOfMoves;
            }
            return new StepResult(reject, state.Events, state.Outcome, state.MovesLeft, state.Checksum());
        }

        /// <summary>凭空放一个棋子，算到盘面稳定。不算一步，只给 <see cref="Sandbox"/> 用。</summary>
        internal void Place(GameState state, int piece, int cell, Traits traits)
        {
            state.Events.Clear();
            Lifecycle.Spawn(state, piece, cell, traits);
            Settle(state);
        }

        /// <summary>凭空对一格造成一次伤害，算到盘面稳定。不算一步，只给 <see cref="Sandbox"/> 用。</summary>
        internal void Hit(GameState state, int cell, DamageKinds kind, int damage)
        {
            state.Events.Clear();
            state.Attacks.Enqueue(new Attack(Entity.None, kind, damage, cell), stackalloc int[] { cell });
            Settle(state);
        }

        /// <summary>玩家还有没有能做的操作。</summary>
        internal bool AnyMove(GameState state) => action.AnyMove(state);

        /// <summary>匹配 → <see cref="Fight"/> → 下落和补充，反复到没有新的匹配。顺序就写死在这里。</summary>
        /// <param name="turn">是玩家的一次操作，才有「每次下落结束」「第一次下落结束」和「回合结束」。</param>
        /// <param name="landing">玩家这一步的终点，<paramref name="other"/> 是起点。只有第一轮的匹配是玩家换出来的，合成时优先放在这里。</param>
        void Settle(GameState state, bool turn = false, int landing = -1, int other = -1)
        {
            bool firstFall = turn, turnEnd = turn;   // 还没有轮到
            bool changed = false;         // 上一次下落结束时有系统动了棋盘，还要接着算
            int reports = state.Reports;  // 到这一笔为止，都已经有过「一轮打完」
            for (int round = 0; round < MaxRounds; round++)
            {
                match.Run(state, landing, other);
                landing = other = -1;
                if (state.Attacks.Count == 0 && !changed && round > 0)   // 第一轮没有攻击也往下走：开局时可能有空格要落、要补
                {
                    if (!GoalSystem.Settle(state))   // 有目标刚完成，先把它引起的算完
                    {
                        if (!turnEnd || !reactions.TurnEnd(state)) return;
                        turnEnd = false;
                    }
                }
                FightAndDrop();
                if (!firstFall) continue;
                firstFall = false;
                if (reactions.FirstFall(state)) FightAndDrop();
            }
            throw new InvalidOperationException("消了 " + MaxRounds + " 轮还没有停下来，请检查关卡 " + state.Config.Level.Id + " 的颜色和补充配置。");

            void FightAndDrop()
            {
                if (state.Attacks.Count > 0 || state.Reports != reports) Fight(state);
                reports = state.Reports;
                Drop(state);
                changed = turn && reactions.Fallen(state);
            }
        }

        /// <summary>这一轮的攻击全部打完：匹配 → 合成 → 爆炸和连锁 → 寻路。没有攻击也能来：只是刚报了数，要让听的人在「一轮打完」时处理。</summary>
        void Fight(GameState state)
        {
            int reports;
            bool Busy() => state.Attacks.Count > 0 || state.Seeks.Count > 0 || state.Reports != reports;
            attack.Run(state, state.Attacks.Count);   // 只有匹配，和玩家直接触发的那一下；它们引起的爆炸排在后面
            merge.Run(state);
            do
            {
                attack.Run(state);
                while (SeekSystem.LaunchNext(state)) attack.Run(state);
                reports = state.Reports;
                reactions.AttacksDone(state);
                if (!Busy()) GoalSystem.Settle(state);
            }
            while (Busy());
        }

        void Drop(GameState state)
        {
            state.JustMade.Clear();
            state.SetOffBySwap.Clear();
            fall.Run(state);
        }
    }
}
