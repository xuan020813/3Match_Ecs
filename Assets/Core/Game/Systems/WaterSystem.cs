using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 水：格子自己的状态，见 <see cref="Board.HasWater"/>。攻击从有水的格出发就带着水，打到底的格都铺上；「打到底」和地面跟不跟着挨打是同一件事，见 <see cref="AttackSystem.ReachesGround"/>。
    /// <para>匹配是一整组一起消，哪一格有水都算。往两头打的，从中心一格一格往外走，走到有水的格就带上，再往外都铺。别的形状一下打一整片，只看出发的地方。</para>
    /// <para>一次攻击打完才铺，轮到下一次攻击时再看它自己那里有没有水。所以被引爆的不会直接从引爆它的那一次接过水来，只看自己那一格铺上了没有。</para>
    /// </summary>
    sealed class WaterSystem
    {
        readonly List<int> reached = new List<int>();   // 这次攻击打到底的格；地面上有东西的不会有水，也铺不上，不记

        /// <summary>打之前先看清楚哪些格打得到底：刚被这一下打开的不算。</summary>
        public void Look(GameState state, in Attack attack, ReadOnlySpan<int> cells)
        {
            if (state.Board.WaterCount == 0) return;
            for (int i = 0; i < cells.Length - attack.Splash; i++) Look(state, attack, cells[i], attack.Kind);
        }

        /// <summary>同上，只看一格。溅射和自己触发的那一下都不铺，也不带水。</summary>
        public void Look(GameState state, in Attack attack, int cell, DamageKinds kind)
        {
            if (state.Board.WaterCount == 0 || kind == DamageKinds.None || kind != attack.Kind || reached.Contains(cell)) return;
            if (AttackSystem.ReachesGround(state, cell) && state.Board.At(Layer.Ground, cell).IsNone) reached.Add(cell);
        }

        /// <summary>这次攻击打完了，该铺的铺上。</summary>
        public void Spread(GameState state, in Attack attack)
        {
            if (reached.Count == 0) return;
            if (Carries(state, attack)) foreach (int cell in reached) BoardActions.Water(state, attack.Source, cell);
            else SpreadOutwards(state, attack);
            reached.Clear();
        }

        bool Carries(GameState state, in Attack attack)
        {
            if (StartsWet(state, attack.Origin, attack.Start)) return true;
            bool everywhere = attack.Source.IsNone && attack.Start.Width == 0;   // 说不出从哪里出发的，就是匹配。道具从选的那一格出发
            foreach (int cell in reached) if (state.Board.HasWater(cell) && (everywhere || cell == attack.Origin)) return true;
            return false;
        }

        /// <summary>出发的地方有没有水：它自己占的格，和交换的另一格。</summary>
        /// <param name="cell">它在哪一格，占多格的是左上角。</param>
        public static bool StartsWet(GameState state, int cell, in AttackStart start)
        {
            if (start.Wet) return true;
            for (int y = 0; y < start.Height; y++)
                for (int x = 0; x < start.Width; x++)
                    if (state.Board.HasWater(cell + state.Board.Cell(x, y))) return true;
            // 行列十字的每一排各走各的，只看中心；另一格本来就在其中一排上，走到了自然会带上。
            return start.Other >= 0 && start.Area.Shape != AreaShape.LineCross && state.Board.HasWater(start.Other);
        }

        /// <summary>出发时没有带水，一排一排往外走，半路才带上。挡住的格碰不到底，既不带也不铺，后面的照样走。前一排铺上的，后一排走到时已经有水了。</summary>
        void SpreadOutwards(GameState state, in Attack attack)
        {
            var start = attack.Start;
            foreach (var (first, step, count) in start.Area.Arms(state.Board, attack.Origin, Math.Max(1, start.Width), Math.Max(1, start.Height), start.Axis, start.Direction))
            {
                bool wet = false;
                for (int i = 0; i < count; i++)
                {
                    int cell = first + i * step;
                    if (!reached.Contains(cell)) continue;
                    if (wet) BoardActions.Water(state, attack.Source, cell);
                    else wet = state.Board.HasWater(cell);
                }
            }
        }

        /// <summary>还有几格要铺：没有水，地面又不会一直被占着。压在上面的、铺在地上的，只要打得掉就也算，打掉了就铺得上。</summary>
        public static int CountDry(GameState state)
        {
            int count = 0;
            for (int cell = 0; cell < state.Board.CellCount; cell++)
                if (state.Board.Exists(cell) && !state.Board.HasWater(cell) && !IsTaken(state, cell)) count++;
            return count;
        }

        /// <summary>地面一直被占着，永远铺不上：地面上，或者挡着地面的那几层里，有打不掉也不会走开的。</summary>
        static bool IsTaken(GameState state, int cell)
            => Stays(state, state.Board.At(Layer.Ground, cell))
                || (!AttackSystem.ReachesGround(state, cell) && (Stays(state, state.Board.At(Layer.Main, cell)) || Stays(state, state.Board.At(Layer.Cover, cell))));

        /// <summary>永远待在那里：打不掉，不会掉、不能换，也等不到它变成打得掉的或者离场。同一组的可能一起离场，所以有编号的不算；打空了又回满的，有编号也走不掉。</summary>
        public static bool Stays(GameState state, Entity entity)
        {
            var world = state.World;
            if (entity.IsNone || world.Has<Fallable>(entity) || world.Has<Swappable>(entity) || BecomesSystem.MayGo(state, entity)) return false;
            if (Breaks(state.Config.Pieces[world.Get<Unit>(entity).Piece])) return false;
            return !world.Has<PieceGroup>(entity) || (world.TryGet(entity, out Producer producer) && producer.When == ProduceWhen.Emptied);
        }

        /// <summary>打得掉：有血量，会扣，扣光了不会回满。</summary>
        public static bool Breaks(PieceDef piece)
            => piece.Components.TryGet(out Health health) && health.KeepsHealth == YesNo.No && !(piece.Components.TryGet(out Producer producer) && producer.When == ProduceWhen.Emptied);
    }
}
