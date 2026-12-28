using System;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 奖励：把场上一颗普通棋子原地换成指定的，什么算普通棋子见 <see cref="BoardActions.CanBeReplaced"/>。原来那颗是离场，不算收集到。
    /// 胜利秀、连胜奖励、备战道具和买步送的都是它。胜利秀什么时候放、什么时候引爆，写在 <see cref="BoardRunner"/> 里。
    /// <para>地方不够的，每走完一步再试一次：连胜奖励要全部放得下才一起放；备战道具和买步送的，放得下几颗先放几颗。</para>
    /// </summary>
    static class RewardSystem
    {
        /// <summary>不是胜利秀里的，没有「还剩几步」。</summary>
        const int NotShow = -1;

        // ---- 胜利秀 ----

        /// <summary>有没有东西可演：剩了步数又有地方放，或者场上有可以引爆的。</summary>
        public static bool HasShow(GameState state)
        {
            if (state.Config.Rules.Show.Count == 0) return false;
            for (int cell = 0; cell < state.Board.CellCount; cell++)
                if (TriggerSystem.IsLoaded(state, cell) || (state.MovesLeft > 0 && BoardActions.CanBeReplaced(state, cell))) return true;
            return false;
        }

        /// <summary>拿一步换一颗：先挑格子，再照份数抽一种。没有地方放就返回 false，局面不变，也没有抽随机数。</summary>
        /// <param name="left">放完这一颗还剩几步。</param>
        public static bool Show(GameState state, int left)
        {
            int cell = PickCell(state);
            if (cell < 0) return false;
            var rules = state.Config.Rules.Show;
            int total = 0;
            for (int i = 0; i < rules.Count; i++) total += rules[i].Share;
            int at = state.Rng.Range(total), picked = 0;
            while (at >= rules[picked].Share) at -= rules[picked++].Share;
            Put(state, cell, rules[picked].Piece, rules[picked].Axis, left);
            return true;
        }

        /// <summary>场上没有被盖住、能触发又能换位置的，一起触发。一颗都没有就返回 false。</summary>
        public static bool SetOffAll(GameState state)
        {
            bool any = false;
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                if (!TriggerSystem.IsLoaded(state, cell)) continue;
                if (!any) state.Events.Add(GameEvent.AllSetOff());
                any = true;
                TriggerSystem.SetOff(state, state.Board.Top(cell));
            }
            return any;
        }

        // ---- 开局 ----

        /// <summary>开局送的，盘面摆稳以后放。</summary>
        public static void GiveAtStart(GameState state)
        {
            foreach (int piece in state.Config.Level.StreakGifts) state.Streak.Add(Drawn(state, piece));
            foreach (int piece in state.Config.Level.PreBoosts) state.Gifts.Enqueue(Drawn(state, piece));
            GiveWaiting(state);
        }

        // ---- 买步 ----

        /// <summary>加上步数，记下要送的。能不能买由 <see cref="BoardRunner.CanBuy"/> 先看过。只送这一局里本来就会有的特殊棋子，别的画面没有备着。是横是竖这时就抽好，后面等多久都不变。放不放得下，见 <see cref="GiveWaiting"/>。</summary>
        public static Reject Buy(GameState state, PlayerInput input)
        {
            if (input.Moves < 1 || input.Moves > BoardRunner.MostMovesBought || input.Gifts.Count > BoardRunner.MostMovesBought) return Reject.CannotBuy;
            var gifts = input.Gifts.Select(id => Find(state.Config, id)).ToArray();
            if (gifts.Length > 0 && !gifts.All(PiecesInPlay.Of(state.Config).Contains)) return Reject.NoGift;
            state.Outcome = Outcome.Playing;
            state.MovesLeft += input.Moves;
            state.Events.Add(GameEvent.Bought(input.Moves));
            foreach (int piece in gifts) state.Gifts.Enqueue(Drawn(state, piece));
            return Reject.None;
        }

        /// <summary>送的棋子在这一局里是哪一种，该换的照「替换」换好。没有的、不是特殊棋子的，都是 −1。</summary>
        static int Find(GameConfig config, string id)
            => config.IndexOfPiece(id) is int at && at >= 0 && BoardRules.CanReward(config.Pieces[config.Replaced(at)]) ? config.Replaced(at) : -1;

        // ---- 等着放的 ----

        /// <summary>先看连胜奖励，全部放得下才放；其余的照先后放，放到没有地方为止。连胜奖励还放不下，其余的不等它。</summary>
        public static void GiveWaiting(GameState state)
        {
            if (state.Streak.Count > 0 && Places(state, stackalloc int[state.Board.CellCount]) >= state.Streak.Count)
            {
                state.Events.Add(GameEvent.StreakGiven(state.Streak.Count));
                foreach (var (piece, axis) in state.Streak) Put(state, PickCell(state), piece, axis, NotShow);
                state.Streak.Clear();
            }
            while (state.Gifts.Count > 0)
            {
                int cell = PickCell(state);
                if (cell < 0) return;
                var (piece, axis) = state.Gifts.Dequeue();
                Put(state, cell, piece, axis, NotShow);
            }
        }

        /// <summary>不会再有机会放了。</summary>
        public static void Forget(GameState state)
        {
            state.Streak.Clear();
            state.Gifts.Clear();
        }

        /// <summary>送的是横是竖，先抽好。</summary>
        static (int Piece, Axes Axis) Drawn(GameState state, int piece)
        {
            state.Config.Pieces[piece].Components.TryGet(out PieceAxis axis);
            return (piece, (Axes)state.Rng.PickBit((int)axis.Options));
        }

        // ---- 都要用的 ----

        /// <summary>随便挑一颗普通棋子，返回它在哪一格。一颗都没有就是 −1，也不抽随机数。</summary>
        static int PickCell(GameState state)
        {
            Span<int> cells = stackalloc int[state.Board.CellCount];
            int count = Places(state, cells);
            return count == 0 ? -1 : cells[state.Rng.Range(count)];
        }

        /// <summary>哪几格能放，返回有几格。放一颗正好少一格。</summary>
        static int Places(GameState state, Span<int> cells)
        {
            int count = 0;
            for (int cell = 0; cell < state.Board.CellCount; cell++) if (BoardActions.CanBeReplaced(state, cell)) cells[count++] = cell;
            return count;
        }

        static void Put(GameState state, int cell, int piece, Axes axis, int left)
        {
            state.Events.Add(GameEvent.Rewarded(cell, piece, left));
            BoardActions.Turn(state, state.Board.Top(cell), piece, axis);
        }
    }
}
