using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 棋子和旁边的怎么连着：同一种、同一组挨着的连成一片，链条从头到尾连成一条。开局认一遍，以后有来的、走的、搬动的再认一遍。
    /// </summary>
    public sealed partial class BoardPlayer
    {
        sealed class Line
        {
            public ChainKind Kind;
            public List<Entity> Members;   // 从头到尾，没了的就去掉
        }

        readonly Dictionary<int, Line> lines = new Dictionary<int, Line>();                             // 实体 → 它在哪一条里
        readonly Dictionary<int, (int Cell, int Group)> spots = new Dictionary<int, (int, int)>();      // 要看旁边的那几颗：在哪一格，哪一组
        readonly Dictionary<int, bool> joining = new Dictionary<int, bool>();                           // 哪种棋子的外观要看旁边
        readonly HashSet<(int Cell, int Kind, int Group)> spotted = new HashSet<(int, int, int)>();
        bool unjoined;

        void ShowLines()
        {
            lines.Clear();
            spots.Clear();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                if (!unit.OnBoard) continue;
                int group = state.World.TryGet(entity, out PieceGroup number) ? number.Number : 0;
                if (Joins(unit.Piece)) spots[entity.Id] = (unit.Cell, group);
                if (!state.World.TryGet(entity, out Chain chain) || lines.ContainsKey(entity.Id)) continue;
                var members = ChainOrder.In(state, chain.Kind, group);
                if (members == null) continue;
                var line = new Line { Kind = chain.Kind, Members = members };
                foreach (var member in members)
                {
                    lines[member.Id] = line;
                    spots[member.Id] = (state.World.Get<Unit>(member).Cell, group);
                }
            }
            unjoined = true;
            Join();
        }

        bool Joins(int kind)
        {
            if (!joining.TryGetValue(kind, out bool joins)) joining.Add(kind, joins = prefabs[kind].TryGetComponent(out LookView look) && look.Joins);
            return joins;
        }

        /// <summary>来了，或者搬到了 <paramref name="cell"/>。</summary>
        void Settle(Entity entity, int kind, int cell)
        {
            if (spots.TryGetValue(entity.Id, out var spot)) spots[entity.Id] = (cell, spot.Group);
            else if (Joins(kind)) spots.Add(entity.Id, (cell, 0));
            else return;
            unjoined = true;
        }

        void Unsettle(Entity entity)
        {
            if (lines.Remove(entity.Id, out var line)) line.Members.Remove(entity);
            unjoined |= spots.Remove(entity.Id);
        }

        /// <summary>有变动，就把每一颗和旁边的重新连一遍。</summary>
        void Join()
        {
            if (!unjoined) return;
            unjoined = false;
            spotted.Clear();
            foreach (var one in spots) if (pieces.TryGetValue(one.Key, out var piece)) spotted.Add((one.Value.Cell, kinds[piece], one.Value.Group));
            foreach (var one in spots)
            {
                if (!pieces.TryGetValue(one.Key, out var piece)) continue;
                piece.PlayJoined(lines.TryGetValue(one.Key, out var line) ? InLine(line, one.Key) : InPatch(one.Value.Cell, kinds[piece], one.Value.Group));
            }
        }

        Joined InLine(Line line, int id)
        {
            int at = line.Members.FindIndex(one => one.Id == id), last = line.Members.Count - 1;
            var sides = Directions.None;
            if (at > 0) sides |= Toward(line.Members[at], line.Members[at - 1]);
            if (at < last) sides |= Toward(line.Members[at], line.Members[at + 1]);
            return new Joined(sides, 0, at == 0 || (at == last && line.Kind == ChainKind.BothEnds) ? ChainPart.Head : at == last ? ChainPart.Tail : ChainPart.Middle);
        }

        Joined InPatch(int cell, int kind, int group)
        {
            int x = state.Board.X(cell), y = state.Board.Y(cell), corners = 0;
            bool Same(int right, int down) => state.Board.Inside(x + right, y + down) && spotted.Contains((state.Board.Cell(x + right, y + down), kind, group));
            var sides = (Same(0, -1) ? Directions.Up : 0) | (Same(0, 1) ? Directions.Down : 0) | (Same(-1, 0) ? Directions.Left : 0) | (Same(1, 0) ? Directions.Right : 0);
            if (Same(1, -1)) corners |= 1;
            if (Same(1, 1)) corners |= 2;
            if (Same(-1, 1)) corners |= 4;
            if (Same(-1, -1)) corners |= 8;
            return new Joined(sides, corners);
        }

        /// <summary>从 <paramref name="from"/> 看，<paramref name="to"/> 在哪一边。</summary>
        Directions Toward(Entity from, Entity to)
        {
            var way = PositionOf(spots[to.Id].Cell) - PositionOf(spots[from.Id].Cell);
            return Mathf.Abs(way.x) > Mathf.Abs(way.y) ? way.x > 0f ? Directions.Right : Directions.Left : way.y > 0f ? Directions.Up : Directions.Down;
        }

        /// <summary>从尾巴往回收的链条，最末一节往前一节缩回去，要多久；不是这样没的就是 0。</summary>
        float FoldOf(Entity entity)
            => lines.TryGetValue(entity.Id, out var line) && line.Kind == ChainKind.TailRetracts && line.Members[0] != entity && LookOf(entity).TryGetComponent(out ChainView chain) ? chain.Seconds : 0f;

        /// <summary>最末一节往前一节缩回去，头跟着动。</summary>
        void Fold(Entity entity, PieceView piece, float start, float seconds)
        {
            var line = lines[entity.Id];
            var ahead = line.Members[line.Members.IndexOf(entity) - 1];
            var way = PositionOf(spots[ahead.Id].Cell) - PositionOf(spots[entity.Id].Cell);
            var size = piece.transform.localScale;
            var at = piece.transform.localPosition;
            if (pieces.TryGetValue(line.Members[0].Id, out var head)) head.PlayShortened(Fx);
            var chain = piece.GetComponent<ChainView>();
            tweens.Move(piece.transform, at + way / 2f, start, seconds);
            tweens.Resize(piece.transform, new Vector3(way.x == 0f ? size.x : 0f, way.y == 0f ? size.y : 0f, size.z), start, seconds, _ =>
            {
                Unsettle(entity);
                chain.PlayFolded(Fx, at + way / 2f);
                Retire(piece);
            });
        }
    }
}
