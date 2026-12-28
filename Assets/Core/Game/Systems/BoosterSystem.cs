using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 用道具。成不成立和玩家的操作是同一条标准：用了以后有没有引起什么。用不了的，局面原样不动，也没有抽随机数。
    /// 效果都只是排上攻击、洗牌或者换位置，后面照平常结算，所以消掉的照样推进目标。
    /// </summary>
    sealed class BoosterSystem
    {
        readonly ShuffleSystem shuffle;

        public BoosterSystem(ShuffleSystem shuffle) { this.shuffle = shuffle; }

        // ---- 只看 ----

        /// <summary>用在这里行不行。</summary>
        /// <param name="hits">行的话，会打到哪几格；不给就不写。爆炸写范围里的全部，挨着的只写「敲一下」的四格。</param>
        public Reject Look(GameState state, PlayerInput input, List<BoosterHit> hits = null)
        {
            hits?.Clear();
            var booster = state.Config.BoosterOf(input.Booster);
            if (booster == null) return Reject.NoBooster;
            int cell = input.From, to = input.To;
            if (booster.Pick == BoosterPick.None) return cell >= 0 || to >= 0 ? Reject.NoCell : shuffle.Works(state) ? Reject.None : Reject.NotUsable;
            if (!state.Board.Exists(cell) || !state.Board.Exists(to)) return Reject.NoCell;
            if (booster.Pick == BoosterPick.Pair)
            {
                if (!state.Board.Adjacent(cell, to)) return Reject.NotAdjacent;
                if (!ActionSystem.CanSwap(state, state.Board.Top(cell)) || !ActionSystem.CanSwap(state, state.Board.Top(to))) return Reject.NotSwappable;
                Add(hits, cell);
                Add(hits, to);
                return Reject.None;
            }
            if (cell != to) return Reject.NoCell;
            if (booster.Targets == BoosterTargets.Plain && PlainAt(state, cell) == Colors.None) return Reject.NotUsable;
            bool works = false;
            if (booster.Effects.TryGet(out Knock _)) works |= LookKnock(state, cell, hits);
            if (booster.Effects.TryGet(out Explosion explosion)) works |= LookExplosion(state, cell, explosion, hits);
            if (booster.Effects.TryGet(out ColorBall _)) works |= LookBall(state, cell, hits);
            return works ? Reject.None : Reject.NotUsable;
        }

        /// <summary>玩家拿着它，能不能选这一格。「换两格」的，旁边有能换的才行。</summary>
        public bool CanPick(GameState state, BoosterDef booster, int cell)
        {
            if (booster.Pick == BoosterPick.None) return false;
            if (booster.Pick == BoosterPick.Cell) return Look(state, PlayerInput.Use(booster.Id, cell)) == Reject.None;
            foreach (int other in new[] { cell - 1, cell + 1, cell - state.Board.Width, cell + state.Board.Width })
                if (Look(state, PlayerInput.Use(booster.Id, cell, other)) == Reject.None) return true;
            return false;
        }

        static bool LookKnock(GameState state, int cell, List<BoosterHit> hits)
        {
            bool plain = PlainAt(state, cell) != Colors.None;
            if (!plain && !GoesOff(state, cell) && !AttackSystem.Hurts(state, cell, DamageKinds.Explosion)) return false;
            Add(hits, cell);
            if (hits == null || !plain) return true;
            Span<int> cells = stackalloc int[5];
            cells[0] = cell;
            int count = state.Board.AddNeighbours(cells, 1);
            foreach (int beside in cells.Slice(1, count - 1)) Add(hits, beside, passing: true);
            return true;
        }

        static bool LookExplosion(GameState state, int cell, in Explosion explosion, List<BoosterHit> hits)
        {
            Span<int> cells = stackalloc int[state.Board.CellCount];
            int count = explosion.Area.Cells(state.Board, cell, 1, 1, Axes.None, cells);
            var start = StartAt(explosion.Area);
            if (BlastLines.AnyStop(state, explosion.Area.Shape)) count = BlastLines.Trim(state, cell, start, cells.Slice(0, count));
            bool works = false;
            foreach (int at in cells.Slice(0, count)) works |= AttackSystem.Hurts(state, at, DamageKinds.Explosion);
            if (works) foreach (int at in cells.Slice(0, count)) Add(hits, at);
            return works;
        }

        static bool LookBall(GameState state, int cell, List<BoosterHit> hits)
        {
            var color = PlainAt(state, cell);
            if (color == Colors.None) return false;
            for (int at = 0; hits != null && at < state.Board.CellCount; at++)
                if (InTheOpen(state, at, color)) Add(hits, at);
                else if (Covered(state, at, color)) Add(hits, at, passing: true);
            return true;
        }

        /// <summary>两种效果都打到的，算打中，不算顺带。</summary>
        static void Add(List<BoosterHit> hits, int cell, bool passing = false)
        {
            if (hits == null) return;
            int at = hits.FindIndex(hit => hit.Cell == cell);
            if (at < 0) hits.Add(new BoosterHit(cell, passing));
            else if (!passing) hits[at] = new BoosterHit(cell, false);
        }

        // ---- 真的用 ----

        public Reject Run(GameState state, PlayerInput input)
        {
            var reject = Look(state, input);
            if (reject != Reject.None) return reject;
            var booster = state.Config.BoosterOf(input.Booster);
            int cell = input.From;
            state.Events.Add(GameEvent.Used(state.Config.IndexOfBooster(input.Booster), cell, input.To));
            if (booster.Effects.TryGet(out Knock _)) Knock(state, cell);
            if (booster.Effects.TryGet(out Explosion explosion)) Explode(state, cell, explosion);
            if (booster.Effects.TryGet(out ColorBall ball)) ClearColor(state, cell, ball);
            if (booster.Effects.TryGet(out Reshuffle _)) shuffle.Run(state);
            if (booster.Effects.TryGet(out FreeSwap _)) ActionSystem.Swap(state, cell, input.To);
            return Reject.None;
        }

        static void Knock(GameState state, int cell)
        {
            var color = PlainAt(state, cell);
            if (GoesOff(state, cell)) TriggerSystem.SetOff(state, state.Board.Top(cell));
            else if (color == Colors.None) state.Attacks.Enqueue(new Attack(Entity.None, DamageKinds.Explosion, 1, cell), stackalloc int[] { cell });
            else
            {
                Span<int> cells = stackalloc int[5];
                cells[0] = cell;
                int count = state.Board.AddNeighbours(cells, 1);
                state.Attacks.Enqueue(new Attack(Entity.None, DamageKinds.Match, 1, cell, color, splash: count - 1), cells.Slice(0, count));
            }
        }

        static void Explode(GameState state, int cell, in Explosion explosion)
        {
            Span<int> cells = stackalloc int[state.Board.CellCount];
            int count = explosion.Area.Cells(state.Board, cell, 1, 1, Axes.None, cells);
            var attack = new Attack(Entity.None, DamageKinds.Explosion, explosion.Damage, cell, start: StartAt(explosion.Area), untilEmpty: explosion.UntilEmpty == YesNo.Yes);
            for (int i = 0; i < explosion.Count; i++) state.Attacks.Enqueue(attack, cells.Slice(0, count));
        }

        /// <summary>
        /// 露在外面的和彩球一样，消掉或者转换。被盖住的，盖着它的吃一次爆炸伤害；这几格不再受溅射，每一格只挨一下。
        /// </summary>
        static void ClearColor(GameState state, int cell, ColorBall ball)
        {
            ball.Target = PlainAt(state, cell);
            var color = ColorBallSystem.Pick(state, ball);
            Span<int> cells = stackalloc int[state.Board.CellCount], covers = stackalloc int[state.Board.CellCount];
            int open = 0, covered = 0;
            for (int at = 0; at < state.Board.CellCount; at++)
                if (InTheOpen(state, at, color)) cells[open++] = at;
                else if (Covered(state, at, color)) covers[covered++] = at;
            int count = open;
            if (ball.Into.IsNone)
            {
                int all = state.Board.AddNeighbours(cells, open);
                for (int i = open; i < all; i++) if (covers.Slice(0, covered).IndexOf(cells[i]) < 0) cells[count++] = cells[i];
            }
            state.Attacks.Enqueue(new Attack(Entity.None, DamageKinds.Match, 1, cell, color, splash: count - open, into: ball.Into, start: StartAt(default)), cells.Slice(0, count));
            if (covered > 0) state.Attacks.Enqueue(new Attack(Entity.None, DamageKinds.Explosion, 1, cell), covers.Slice(0, covered));
        }

        /// <summary>从选的那一格出发，带不带水看那一格。</summary>
        static AttackStart StartAt(Area area) => new AttackStart(area, width: 1, height: 1);

        // ---- 那一格是什么 ----

        /// <summary>没有被盖住的普通棋子是什么颜色；不是普通棋子就是 None。装着东西的壳不算。</summary>
        static Colors PlainAt(GameState state, int cell)
        {
            var top = state.Board.Top(cell);
            return !top.IsNone && state.World.TryGet(top, out PieceColor color) && color.Matchable == YesNo.Yes ? MatchSystem.ColorAt(state, cell) : Colors.None;
        }

        /// <summary>没有被盖住、能触发的。</summary>
        static bool GoesOff(GameState state, int cell)
        {
            var top = state.Board.Top(cell);
            return !top.IsNone && state.World.Has<Trigger>(top) && state.World.Has<Health>(top);
        }

        /// <summary>没有被盖住，能匹配这种颜色，和彩球的标准一样。</summary>
        static bool InTheOpen(GameState state, int cell, Colors color)
            => state.Board.Top(cell) == state.Board.At(Layer.Main, cell) && (MatchSystem.ColorAt(state, cell) & color) != 0;

        /// <summary>这种颜色的普通棋子被盖住了，盖着它的又打得动。</summary>
        static bool Covered(GameState state, int cell, Colors color)
        {
            Entity top = state.Board.Top(cell), under = state.Board.At(Layer.Main, cell);
            return !under.IsNone && top != under && state.World.TryGet(under, out PieceColor own) && own.Matchable == YesNo.Yes && (own.Value & color) != 0
                && AttackSystem.Accepts(state, top, DamageKinds.Explosion, Colors.None);
        }
    }
}
