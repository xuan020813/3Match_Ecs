using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 补充口补什么：先照它的「补充表」挑，一样都没有挑中，就照关卡的「补充」抽。什么时候补、补到哪一格由 <see cref="FallSystem"/> 管。
    /// 三种挑法见 <see cref="RefillPick"/>；先看什么、什么时候抽随机数，都照旧工程的 PieceEmitter。
    /// </summary>
    static class RefillSystem
    {
        /// <summary>补一颗。</summary>
        /// <param name="entrance">补充口在哪一格。补充口上是下落通道时，<paramref name="cell"/> 在它下面。</param>
        /// <param name="from">从第几行、第 <paramref name="step"/> 步起往下走，见 <see cref="EventKind.Spawned"/>。</param>
        public static void Spawn(GameState state, int entrance, int cell, int from, int step)
        {
            var item = Pick(state, entrance);
            if (item == null) { Lifecycle.Spawn(state, BecomesSystem.Refilled(state, PickPiece(state)), cell, from: from, step: step); return; }
            var (piece, openings) = Now(state, item);
            Lifecycle.SpawnAs(state, piece, cell, openings, from, step);
        }

        /// <summary>按「补充」的份数抽一种棋子。</summary>
        public static int PickPiece(GameState state)
        {
            var spawns = state.Config.Level.Spawns;
            if (spawns.Count == 1) return spawns[0].Piece;
            int total = 0;
            for (int i = 0; i < spawns.Count; i++) total += spawns[i].Weight;
            int at = state.Rng.Range(total);
            for (int i = 0; ; i++)
            {
                at -= spawns[i].Weight;
                if (at < 0) return spawns[i].Piece;
            }
        }

        /// <summary>照这个补充口的表挑一样。没有表，或者一样都没有挑中，就是 null。</summary>
        static RefillItem Pick(GameState state, int entrance)
        {
            var level = state.Config.Level;
            for (int i = 0; i < state.Placed.Length; i++)
            {
                if (level.Entrances[i].Cell != entrance) continue;
                int number = level.Entrances[i].Table;
                if (number == Entrance.NoTable) return null;
                var table = level.Tables[number];
                int at = table.Pick == RefillPick.InOrder ? InOrder(table, ref state.Placed[i])
                    : table.Pick == RefillPick.ByShare ? ByShare(state, table, state.Used[number]) : ByChance(state, table);
                return at < 0 ? null : table.Items[at];
            }
            return null;
        }

        static int InOrder(RefillTable table, ref int placed)
        {
            if (placed >= (long)table.RoundLength * table.Rounds) return -1;
            int left = placed++ % table.RoundLength, at = 0;
            while (left >= table.Items[at].Count) left -= table.Items[at++].Count;
            return at;
        }

        static int ByShare(GameState state, RefillTable table, int[] used)
        {
            Span<int> needed = stackalloc int[used.Length], allowed = stackalloc int[used.Length];
            for (int i = 0; i < used.Length; i++)
            {
                var item = table.Items[i];
                int here = item.Count > 0 && used[i] >= item.Count ? int.MaxValue : CountOf(state, item);
                needed[i] = here < item.Fewest ? item.Share : 0;
                allowed[i] = here < item.Most ? item.Share : 0;
            }
            int at = Draw(state, needed);
            if (at < 0) at = Draw(state, allowed);
            if (at >= 0) used[at]++;
            return at;
        }

        /// <summary>照份数抽一个，全是 0 就不抽，返回 −1。</summary>
        static int Draw(GameState state, ReadOnlySpan<int> shares)
        {
            int total = 0;
            foreach (int share in shares) total += share;
            if (total == 0) return -1;
            int left = state.Rng.Range(total), at = 0;
            while (left >= shares[at]) left -= shares[at++];
            return at;
        }

        static int ByChance(GameState state, RefillTable table)
        {
            for (int i = 0; i < table.Items.Count; i++)
            {
                var item = table.Items[i];
                int here = CountOf(state, item);
                if (here < item.Fewest || (here < item.Most && state.Rng.Range(100) < item.Share)) return i;
            }
            return -1;
        }

        /// <summary>
        /// 这一样现在实际补什么。它的目标完成了、要换成别的（见 <see cref="BecomesSystem.Refilled"/>），就当表里写的是换成的那种，设不了的几项去掉；
        /// 数盘面上有几颗也是数换成的，不然原来的再也不会有，就会一直算不到「盘面最少」。
        /// </summary>
        static (int Piece, IReadOnlyList<Opening> Openings) Now(GameState state, RefillItem item)
        {
            int piece = BecomesSystem.Refilled(state, item.Piece);
            return (piece, piece == item.Piece ? item.Openings : item.Openings.Where(state.Config.Pieces[piece].Components.Allows).ToArray());
        }

        /// <summary>
        /// 盘面上有几颗这样的：同一种，单独设的颜色、方向、里面装着的也一样，血量不看。只数看得见的，标准和彩球一样：
        /// 盖着的要吃得下匹配（冰、蜘蛛网），树叶、幕布底下的不算；笼子里的算，木箱里的不算。
        /// </summary>
        static int CountOf(GameState state, RefillItem item)
        {
            var (piece, openings) = Now(state, item);
            int count = 0;
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                Entity entity = state.Board.At(Layer.Main, cell), cover = state.Board.At(Layer.Cover, cell);
                if (entity.IsNone || (!cover.IsNone && !(state.World.TryGet(cover, out Health health) && (health.Takes & DamageKinds.Match) != 0))) continue;
                var held = ContainerSystem.Matching(state.World, entity);
                if (IsLike(state.World, entity, piece, openings)) count++;
                if (IsLike(state.World, held, piece, openings)) count++;
            }
            return count;
        }

        static bool IsLike(World world, Entity entity, int piece, IReadOnlyList<Opening> openings)
        {
            if (entity.IsNone || world.Get<Unit>(entity).Piece != piece) return false;
            var own = Traits.Of(world, entity);
            for (int i = 0; i < openings.Count; i++)
            {
                object wanted = openings[i].Value;
                if ((wanted is Colors color && own.Color != color) || (wanted is Axes axis && own.Axis != axis) || (wanted is Directions direction && own.Direction != direction)
                    || (wanted is PieceRef inside && !IsLike(world, world.Get<Container>(entity).Held, inside.Index, openings[i].Inner))) return false;
            }
            return true;
        }
    }
}
