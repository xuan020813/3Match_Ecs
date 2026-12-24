using System;
using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 每回合第一次下落结束时送一格。先送选了棋子的，再送都送的。整条是一批，空着的位置也跟着往前；
    /// 有一颗动不了，或者送过去放不下，整条这回合都不动。
    /// </summary>
    sealed class BeltSystem : IOnFirstFall
    {
        public void OnFirstFall(GameState state)
        {
            var belts = Look(state);
            if (belts == null) return;
            var lines = BeltLines.Find(belts, state.Board.Width);
            foreach (var line in lines) if (!belts[line[0]].Only.IsNone) Carry(state, line, belts[line[0]].Only);
            foreach (var line in lines) if (belts[line[0]].Only.IsNone) Carry(state, line, default);
        }

        /// <summary>这一格只容得下指定的棋子，棋子层的都进不来。往空格里放棋子以前要先问。</summary>
        public static bool KeepsOut(GameState state, int cell)
        {
            var ground = state.Board.At(Layer.Ground, cell);
            return !ground.IsNone && state.World.TryGet(ground, out Belt belt) && !belt.Only.IsNone;
        }

        /// <summary>一格传送都没有就是 null。</summary>
        static BeltCell[] Look(GameState state)
        {
            BeltCell[] belts = null;
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                var ground = state.Board.At(Layer.Ground, cell);
                if (ground.IsNone || !state.World.TryGet(ground, out Belt belt)) continue;
                state.World.TryGet(ground, out PieceGroup group);
                belts ??= new BeltCell[state.Board.CellCount];
                belts[cell] = new BeltCell(belt.Only, group.Number, state.World.Get<PieceDirection>(ground).Value);
            }
            return belts;
        }

        static void Carry(GameState state, List<int> line, PieceRef only)
        {
            if (line.Count == 1) return;
            var moves = new List<(Entity, int)>();
            for (int i = 0; i < line.Count; i++)
            {
                int from = line[i], to = line[(i + 1) % line.Count];
                if (!(only.IsNone ? Load(state, from, to, moves) : LoadOnly(state, from, to, only, moves))) return;
            }
            if (moves.Count > 0) BoardActions.Move(state, moves.ToArray());
        }

        /// <summary>棋子层的，和盖着它、跟着它走的。返回 false 就是动不了。</summary>
        static bool Load(GameState state, int from, int to, List<(Entity, int)> moves)
        {
            Entity piece = state.Board.At(Layer.Main, from), cover = state.Board.At(Layer.Cover, from);
            if (!cover.IsNone && !state.World.Has<LooseCover>(cover)) return false;   // 压住了
            if (piece.IsNone) return true;
            if (!state.World.Get<Unit>(piece).IsSingleCell || !(state.World.Has<Swappable>(piece) || state.World.Has<Fallable>(piece))) return false;
            moves.Add((piece, to));
            if (!Follows(state, from)) return true;
            moves.Add((cover, to));
            return state.Board.At(Layer.Cover, to).IsNone || Follows(state, to);
        }

        /// <summary>盖在这一格的，会跟着下面那一颗走。</summary>
        static bool Follows(GameState state, int cell)
        {
            var cover = state.Board.At(Layer.Cover, cell);
            return !cover.IsNone && state.World.TryGet(cover, out LooseCover loose) && loose.Itself == CoverMove.Follows && !state.Board.At(Layer.Main, cell).IsNone;
        }

        /// <summary>只送这一种，都在覆盖层。那里盖着的是别的，就动不了。</summary>
        static bool LoadOnly(GameState state, int from, int to, PieceRef only, List<(Entity, int)> moves)
        {
            var cover = state.Board.At(Layer.Cover, from);
            if (cover.IsNone) return true;
            if (state.World.Get<Unit>(cover).Piece != only.Index) return false;
            moves.Add((cover, to));
            return true;
        }
    }
}
