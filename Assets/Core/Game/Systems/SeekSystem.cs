using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>等着出发的一次寻路。发起的棋子这时已经不在棋盘上了，要用的都抄在这里。</summary>
    readonly struct SeekShot
    {
        public SeekShot(Entity source, int piece, Traits traits, int from, in Seek seek, AttackStart start) { Source = source; Piece = piece; Traits = traits; From = from; Seek = seek; Start = start; }
        public readonly Entity Source;
        public readonly int Piece;
        public readonly Traits Traits;
        public readonly int From;
        public readonly Seek Seek;
        /// <summary>它自己占了几格、和谁交换的，出发时看有没有水。</summary>
        public readonly AttackStart Start;
    }

    /// <summary>带「寻路」的棋子死亡时排上队，等爆炸和连锁都打完，由 <see cref="BoardRunner"/> 一次一次放出去。</summary>
    sealed class SeekSystem : IOnDied
    {
        public void OnDied(GameState state, Entity entity)
        {
            if (!state.World.TryGet(entity, out Seek seek)) return;
            var unit = state.World.Get<Unit>(entity);
            var shot = new SeekShot(entity, unit.Piece, Traits.Of(state.World, entity), unit.Cell, seek,
                new AttackStart(width: unit.Width, height: unit.Height, other: state.OtherCellOf(entity)));
            for (int i = 0; i < seek.Count; i++) state.Seeks.Enqueue(shot, default);
        }

        /// <summary>放出排在最前面的一次：选好终点，对它排上一次攻击。没有能选的终点就跳过，也不抽随机数。全放完了返回 false。</summary>
        public static bool LaunchNext(GameState state)
        {
            while (state.Seeks.TryDequeue(out var shot, out _))
            {
                int to = FindEnd(state, shot);
                if (to < 0) continue;
                state.Events.Add(GameEvent.Flew(shot.Source, shot.Piece, shot.Traits, shot.From, to));
                Span<int> cells = stackalloc int[state.Board.CellCount];
                int count = shot.Seek.Area.Cells(state.Board, to, 1, 1, shot.Traits.Axis, cells);
                var start = new AttackStart(shot.Seek.Area, shot.Traits.Axis, wet: WaterSystem.StartsWet(state, shot.From, shot.Start));
                state.Attacks.Enqueue(new Attack(shot.Source, shot.Seek.Kind, shot.Seek.Damage, to, start: start,
                    victim: shot.Seek.Destroys == YesNo.Yes ? TargetAt(state, shot.Seek, to) : Entity.None), cells.Slice(0, count));
                return true;
            }
            return false;
        }

        /// <summary>
        /// 从每一个能选的格子里挑最好的：照「终点规则」逐项比，前一项分不出才比下一项，都一样就等可能地选。
        /// 一格都没有就是 −1。占多格的棋子，每一格都算一个。
        /// </summary>
        static int FindEnd(GameState state, in SeekShot shot)
        {
            var seek = shot.Seek;
            Span<int> ends = stackalloc int[state.Board.CellCount];
            Span<int> best = stackalloc int[SeekOrder.Length], score = stackalloc int[SeekOrder.Length];
            int count = 0;
            bool stops = BlastLines.AnyStop(state, seek.Area.Shape);
            Span<bool> helpful = stackalloc bool[Asks(seek.Order, SeekRule.Indirect) ? state.Board.CellCount : 0];
            if (helpful.Length > 0)
            {
                ExitRoutes.Mark(state, seek.Kind, helpful);
                PieceGoalSystem.Mark(state, helpful);
            }
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                if (!CanChoose(state, seek, cell)) continue;
                for (int i = 0; i < score.Length; i++) score[i] = Score(state, shot, seek.Order[i], cell, stops, helpful);
                int order = count == 0 ? 1 : score.SequenceCompareTo(best);
                if (order < 0) continue;
                if (order > 0) { score.CopyTo(best); count = 0; }
                ends[count++] = cell;
            }
            return count == 0 ? -1 : ends[state.Rng.Range(count)];
        }

        /// <summary>
        /// 能不能飞到这一格。指定了棋子的只看有没有，别的什么也不问。没有指定的，要最上层的打得动，又不是自己能触发的棋子（特殊棋子留给玩家用）。
        /// 空格有两种能选：地面打得动；或者终点规则里有「关卡目标」，草地还没有铺满，那里又有水。
        /// </summary>
        static bool CanChoose(GameState state, in Seek seek, int cell)
        {
            if (!seek.Pieces.IsEmpty) return !TargetAt(state, seek, cell).IsNone;
            if (!state.Board.Top(cell).IsNone) return CanHit(state, seek.Kind, cell);
            return CanHitGround(state, seek.Kind, cell) || (WaterAdvances(state, cell) && Asks(seek.Order, SeekRule.Goal));
        }

        /// <summary>飞到这一格是冲着谁去的：指定的那一颗，盖着的也算；没有指定就是最上层的，空格就是地面。都没有就是 None。</summary>
        static Entity TargetAt(GameState state, in Seek seek, int cell)
        {
            if (seek.Pieces.IsEmpty) return state.Board.TopOrGround(cell);
            for (var layer = Layer.Cover; layer >= Layer.Ground; layer--)
            {
                var entity = state.Board.At(layer, cell);
                if (!entity.IsNone && seek.Pieces.Has(state.World.Get<Unit>(entity).Piece)) return entity;
            }
            return Entity.None;
        }

        static bool CanHit(GameState state, DamageKinds kind, int cell)
        {
            var entity = state.Board.Top(cell);
            return !entity.IsNone && !state.World.Has<Trigger>(entity) && IsWorthHitting(state, entity, kind);
        }

        static bool Asks(SeekOrder order, SeekRule rule)
        {
            for (int i = 0; i < SeekOrder.Length; i++) if (order[i] == rule) return true;
            return false;
        }

        /// <summary>落在这一格，这一项是多少，越大越好。什么都没有的、没有血量的当成只剩 1 点血。</summary>
        /// <param name="stops">场上有挡得住这种伤害范围的，被它挡在后面的格不算。</param>
        /// <param name="helpful">「间接推进」看的格；没有选这一项就是空的。</param>
        static int Score(GameState state, in SeekShot shot, SeekRule rule, int end, bool stops, ReadOnlySpan<bool> helpful)
        {
            if (rule == SeekRule.None) return 0;
            if (rule == SeekRule.LowestHealth) return TargetAt(state, shot.Seek, end) is var target && !target.IsNone && state.World.TryGet(target, out Health health) ? -health.Current : -1;
            Span<int> cells = stackalloc int[state.Board.CellCount];
            int count = shot.Seek.Area.Cells(state.Board, end, 1, 1, shot.Traits.Axis, cells), fits = 0;
            if (stops) count = BlastLines.Trim(state, end, new AttackStart(shot.Seek.Area, shot.Traits.Axis), cells.Slice(0, count));
            for (int i = 0; i < count; i++)
                if ((CanHit(state, shot.Seek.Kind, cells[i]) && (rule == SeekRule.Indirect ? helpful[cells[i]] : Fits(state, rule, state.Board.Top(cells[i]))))
                    || (rule == SeekRule.Goal && ((CanHitGround(state, shot.Seek.Kind, cells[i]) && GoalSystem.Advances(state, state.Board.At(Layer.Ground, cells[i]))) || WaterAdvances(state, cells[i])))) fits++;
            return fits;
        }

        /// <summary>这一格的地面打得到，也打得动。</summary>
        static bool CanHitGround(GameState state, DamageKinds kind, int cell)
        {
            var ground = state.Board.At(Layer.Ground, cell);
            return !ground.IsNone && AttackSystem.ReachesGround(state, cell) && IsWorthHitting(state, ground, kind);
        }

        /// <summary>
        /// 打得动，打了又有用。不扣血的有两种挨多少下都一样，不去打它：要等收集够了、等同组才离场的；目标已经完成，这一轮打完就走的。
        /// </summary>
        public static bool IsWorthHitting(GameState state, Entity entity, DamageKinds kind)
            => AttackSystem.Accepts(state, entity, kind, Colors.None)
                && (state.World.Get<Health>(entity).KeepsHealth == YesNo.No
                    || !(state.World.Has<PieceGoal>(entity) || state.World.Has<ClearTogether>(entity) || BecomesSystem.IsGoing(state, entity)));

        /// <summary>草地还没有铺满，这一格有水又打得到底：从这里能把水带到旁边去。</summary>
        static bool WaterAdvances(GameState state, int cell)
            => state.Board.WaterCount > 0 && state.Board.HasWater(cell) && AttackSystem.ReachesGround(state, cell) && GoalSystem.WantsWater(state);

        static bool Fits(GameState state, SeekRule rule, Entity entity)
        {
            switch (rule)
            {
                case SeekRule.Cover: return state.World.Get<Unit>(entity).Layer == Layer.Cover;
                case SeekRule.Obstacle: return !state.World.TryGet(entity, out PieceColor color) || color.Matchable == YesNo.No;
                case SeekRule.ExplosionOnly: return state.World.Get<Health>(entity).Takes == DamageKinds.Explosion;
                case SeekRule.Goal: return GoalSystem.Advances(state, entity);
                default: throw new ArgumentOutOfRangeException(nameof(rule));
            }
        }
    }
}
