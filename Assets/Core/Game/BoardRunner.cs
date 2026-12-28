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
        public const int RulesVersion = 12;

        /// <summary>一步里最多消几轮。正常玩不会到，只防配置错误造成停不下来。</summary>
        const int MaxRounds = 1000;

        /// <summary>连着最多洗几次牌。洗完正好连上的消掉以后可能又走不了，才会再洗；平常一次就好。</summary>
        const int MaxShuffles = 10;

        /// <summary>一次最多买几步，也最多送这么多颗。只防乱写的录像：剩下的步数最后都要在胜利秀里一颗一颗放出来。</summary>
        public const int MostMovesBought = 99;

        readonly Reactions reactions;
        readonly OpeningSystem opening;
        readonly ActionSystem action;
        readonly MatchSystem match;
        readonly MergeSystem merge = new MergeSystem();
        readonly AttackSystem attack = new AttackSystem();
        readonly FallSystem fall = new FallSystem();
        readonly ShuffleSystem shuffle;
        readonly BoosterSystem booster;
        readonly HintSystem hint;

        public BoardRunner() : this(GameSystems.Reactions) { }

        /// <param name="systems">反应系统，平常都是 <see cref="GameSystems.Reactions"/>；测试时可以多加几个。</param>
        internal BoardRunner(IReadOnlyList<IReaction> systems)
        {
            reactions = new Reactions(systems);
            match = new MatchSystem(merge);
            action = new ActionSystem(match, merge);
            opening = new OpeningSystem(fall, action);
            shuffle = new ShuffleSystem(match);
            booster = new BoosterSystem(shuffle);
            hint = new HintSystem(match);
        }

        /// <summary>
        /// 开一局。返回时盘面已经稳定，开局送的放得下的也放好了：<see cref="GameState.Events"/> 里只有放它们的那几条，要让它们晚一点出现的，照着找是哪几颗。
        /// </summary>
        /// <param name="keys">开局带着哪些 key，见 <see cref="BoardRules.Replaces"/>。只在这里用一次，后面全都照换好的配置走。</param>
        public GameState NewGame(GameConfig config, ulong seed, IEnumerable<string> keys = null)
        {
            var state = new GameState(config.With(keys), seed, reactions);
            opening.Run(state);
            Settle(state);
            state.Events.Clear();
            RewardSystem.GiveAtStart(state);
            int given = state.Events.Count;
            Unstick(state);
            state.Events.KeepFirst(given);
            if (state.Outcome == Outcome.Stuck) RewardSystem.Forget(state);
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

        /// <summary>玩家操作一次，算到盘面稳定。操作不成立时局面不变，也不花步数。
        /// 用道具也是一步，成立了也不花步数。买步也是，步数用完了才能买。赢了的那一步，胜利秀也一起算完。</summary>
        public StepResult Step(GameState state, PlayerInput input)
        {
            state.Events.Clear();
            state.Input = input;
            bool used = input.Kind == InputKind.Booster, bought = input.Kind == InputKind.Buy;
            var reject = bought ? CanBuy(state) ? RewardSystem.Buy(state, input) : Reject.CannotBuy : state.Outcome != Outcome.Playing ? Reject.GameOver : used ? booster.Run(state, input) : action.Run(state, input);
            if (reject == Reject.None)
            {
                if (!bought)
                {
                    bool turn = !used || state.Config.BoosterOf(input.Booster).EndsTurn;
                    Settle(state, turn, landing: input.To, other: input.From, falls: true);
                    if (!used) state.MovesLeft--;
                }
                Finish(state);
                state.StepCount++;   // 放在最后：洗牌、胜利秀引起的，也算这一步的
            }
            return new StepResult(reject, state.Events, state.Outcome, state.MovesLeft, state.Checksum());
        }

        /// <summary>盘面稳定了：看输赢，还能接着玩的，放下等着的赠送，走不了就洗牌。</summary>
        void Finish(GameState state)
        {
            if (GoalSystem.AllDone(state)) state.Outcome = Outcome.Won;
            else if (state.MovesLeft == 0) state.Outcome = Outcome.OutOfMoves;
            else
            {
                RewardSystem.GiveWaiting(state);
                Unstick(state);
            }
            if (state.Outcome == Outcome.Won) Show(state);
            if (state.Outcome == Outcome.Won || state.Outcome == Outcome.Stuck) RewardSystem.Forget(state);   // 步数用完的还可以买，所以留着
        }

        /// <summary>
        /// 胜利秀：剩下的一步换一颗，全部放好以后，连同场上现成的一起引爆，只引爆一次，后来又合成的留着。不改 <see cref="GameState.MovesLeft"/>。
        /// 放到一半没有地方了，先引爆一次腾地方；还是没有，剩下的就不放了。没有可放的，场上也没有可引爆的，就什么也不发生。
        /// </summary>
        void Show(GameState state)
        {
            int left = state.MovesLeft;
            if (!RewardSystem.HasShow(state)) return;
            state.Events.Add(GameEvent.ShowStarted(left));
            state.Showing = true;
            for (bool cleared = false; left > 0;)
            {
                if (RewardSystem.Show(state, left - 1))
                {
                    left--;
                    cleared = false;
                }
                else if (cleared || !SetOffAll(state)) break;
                else cleared = true;
            }
            SetOffAll(state);
            state.Showing = false;
        }

        bool SetOffAll(GameState state)
        {
            if (!RewardSystem.SetOffAll(state)) return false;
            Settle(state, falls: true);
            return true;
        }

        /// <summary>
        /// 现在能不能买步：步数用完了，而且买了还有得走。一步都走不了、又洗不出来的，买了也是马上输，所以不卖。只看，不改局面，也不抽随机数。
        /// </summary>
        public bool CanBuy(GameState state)
            => state.Outcome == Outcome.OutOfMoves && (!state.Config.Rules.Shuffles || action.AnyMove(state) || shuffle.Works(state));

        /// <summary>
        /// 提示玩家走哪一步，走不了、已经结束了就是 null。只看，不改局面，也不抽随机数，什么时候问都行。
        /// 先后是：能合成特殊棋子的，特殊棋子的交换，普通消除，点一下特殊棋子；细节写在 HintSystem 里。
        /// </summary>
        public Hint FindHint(GameState state) => state.Outcome == Outcome.Playing ? hint.Find(state) : null;

        /// <summary>现在用不用得了这个道具，用在哪里见 <see cref="PlayerInput.Use"/>。只看，不改局面，也不抽随机数。</summary>
        /// <param name="hits">用得了的话，写下会打到哪几格；换两格的就是那两格，洗牌没有。用不了就是空的。</param>
        public Reject Look(GameState state, PlayerInput input, List<BoosterHit> hits = null)
        {
            hits?.Clear();
            return state.Outcome == Outcome.Playing ? booster.Look(state, input, hits) : Reject.GameOver;
        }

        /// <summary>拿着这个道具，能不能选这一格。「换两格」的，说的是当两格里的一格。</summary>
        public bool CanPick(GameState state, string id, int cell)
            => state.Outcome == Outcome.Playing && state.Config.BoosterOf(id) is BoosterDef one && booster.CanPick(state, one, cell);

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

        /// <summary>一步都走不了就洗牌，正好连上的照常消。消掉的也推进目标，但是不会再来一次「回合结束」。</summary>
        void Unstick(GameState state)
        {
            if (!state.Config.Rules.Shuffles) return;
            for (int time = 0; !action.AnyMove(state); time++)
            {
                if (time == MaxShuffles || !shuffle.Run(state)) { state.Outcome = Outcome.Stuck; return; }
                Settle(state, falls: state.Opened);
                if (state.Opened && GoalSystem.AllDone(state)) { state.Outcome = Outcome.Won; return; }
            }
        }

        /// <summary>匹配 → <see cref="Fight"/> → 下落和补充，反复到没有新的匹配。顺序就写死在这里。</summary>
        /// <param name="turn">是玩家的一次操作，才有「每次下落结束」「第一次下落结束」和「回合结束」。</param>
        /// <param name="falls">不是玩家的操作，也要有「每次下落结束」。</param>
        /// <param name="landing">玩家这一步的终点，<paramref name="other"/> 是起点。只有第一轮的匹配是玩家换出来的，合成时优先放在这里。</param>
        void Settle(GameState state, bool turn = false, int landing = -1, int other = -1, bool falls = false)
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
                changed = (turn || falls) && reactions.Fallen(state);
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
            int before = state.Events.Count;
            fall.Run(state);
            if (state.Showing) ColorSystem.KeepApart(state, before);
        }
    }
}
