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

        /// <summary>要看旁边的一颗。</summary>
        struct Spot
        {
            public Entity Entity;
            public int Cell, Group;
            public Directions Carries;   // 传送往哪边送，不是传送的就是 None
        }

        readonly Dictionary<int, Line> lines = new Dictionary<int, Line>();       // 实体 → 它在哪一条里
        readonly Dictionary<int, Spot> spots = new Dictionary<int, Spot>();       // 要看旁边的，和有组号的
        readonly Dictionary<int, bool> joining = new Dictionary<int, bool>();     // 哪种棋子要看旁边
        readonly Dictionary<(int Cell, int Kind, int Group), (PieceLook Look, Directions Carries)> spotted = new Dictionary<(int, int, int), (PieceLook, Directions)>();
        readonly Dictionary<(int Cell, int Group), int> stacks = new Dictionary<(int, int), int>();
        readonly Dictionary<(int Cell, int Kind, int Group), (int First, int Count, Vector3 Center, Vector3 Crown)> patches = new Dictionary<(int, int, int), (int, int, Vector3, Vector3)>();
        readonly HashSet<int> frozen = new HashSet<int>();                        // 先不重新连的：正在路上、走到了才转身的，正在卷的那一片
        bool unjoined;

        void ShowLines()
        {
            lines.Clear();
            spots.Clear();
            frozen.Clear();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                if (!unit.OnBoard) continue;
                int group = state.World.TryGet(entity, out PieceGroup number) ? number.Number : 0;
                if (group != 0 || Joins(unit.Piece)) spots[entity.Id] = new Spot { Entity = entity, Cell = unit.Cell, Group = group, Carries = state.World.Has<Belt>(entity) ? state.World.Get<PieceDirection>(entity).Value : Directions.None };
                if (!state.World.TryGet(entity, out Chain chain) || lines.ContainsKey(entity.Id)) continue;
                var members = ChainOrder.In(state, chain.Kind, group);
                if (members == null) continue;
                var line = new Line { Kind = chain.Kind, Members = members };
                foreach (var member in members) lines[member.Id] = line;
            }
            unjoined = true;
            Join();
        }

        bool Joins(int kind)
        {
            if (!joining.TryGetValue(kind, out bool joins)) joining.Add(kind, joins = (prefabs[kind].TryGetComponent(out LookView look) && look.Joins) || prefabs[kind].TryGetComponent<QuiverView>(out _));
            return joins;
        }

        // ---- 跟着抖 ----

        /// <summary>有棋子从这一格掉走，或者掉进来。</summary>
        void Quiver(int cell)
        {
            foreach (var spot in spots.Values)
                if (spot.Cell == cell && pieces.TryGetValue(spot.Entity.Id, out var piece) && piece.TryGetComponent(out QuiverView quiver)) quiver.Quiver(fallen: true);
        }

        /// <summary>它没了，周围 8 格里同一种的抖一下。</summary>
        void QuiverAround(int kind, int cell)
        {
            if (!prefabs[kind].TryGetComponent<QuiverView>(out _)) return;
            foreach (var spot in spots.Values)
            {
                if (spot.Cell == cell || Mathf.Abs(state.Board.X(spot.Cell) - state.Board.X(cell)) > 1 || Mathf.Abs(state.Board.Y(spot.Cell) - state.Board.Y(cell)) > 1) continue;
                if (pieces.TryGetValue(spot.Entity.Id, out var piece) && kinds[piece] == kind) piece.GetComponent<QuiverView>().Quiver(fallen: false);
            }
        }

        // ---- 连起来 ----

        /// <summary>来了，或者搬到了 <paramref name="cell"/>。</summary>
        void Settle(Entity entity, int kind, int cell)
        {
            if (spots.TryGetValue(entity.Id, out var spot))
            {
                spot.Cell = cell;
                spots[entity.Id] = spot;
            }
            else if (Joins(kind)) spots.Add(entity.Id, new Spot { Entity = entity, Cell = cell });
            else return;
            unjoined = true;
        }

        void Unsettle(Entity entity)
        {
            if (lines.Remove(entity.Id, out var line)) line.Members.Remove(entity);
            unjoined |= spots.Remove(entity.Id);
        }

        /// <summary>它换了样子，旁边只和一样的连的，要重新看。</summary>
        void Rejoin(Entity entity) => unjoined |= spots.ContainsKey(entity.Id);

        /// <summary>有变动，就把每一颗和旁边的重新连一遍。</summary>
        void Join()
        {
            if (!unjoined) return;
            unjoined = false;
            spotted.Clear();
            stacks.Clear();
            patches.Clear();
            foreach (var one in spots)
            {
                if (!pieces.TryGetValue(one.Key, out var piece)) continue;
                spotted[(one.Value.Cell, kinds[piece], one.Value.Group)] = (piece.Look == null ? null : piece.Look.Shown, one.Value.Carries);
                stacks.TryGetValue((one.Value.Cell, one.Value.Group), out int stacked);
                stacks[(one.Value.Cell, one.Value.Group)] = stacked + 1;
            }
            foreach (var one in spots)
            {
                if (frozen.Contains(one.Key) || !pieces.TryGetValue(one.Key, out var piece)) continue;
                piece.PlayJoined(lines.TryGetValue(one.Key, out var line) ? InLine(line, one.Key) : InPatch(one.Value, kinds[piece]));
            }
        }

        /// <summary>走到了，这时才朝向新的那一边。</summary>
        void TurnRound(Entity entity, PieceView piece, MoveView move)
        {
            if (!frozen.Remove(entity.Id) || !pieces.TryGetValue(entity.Id, out var now) || now != piece) return;   // 路上就没了
            var from = piece.Look.Facing;
            unjoined = true;
            Join();
            if (piece.Look.Facing != from) move.Turned(from, piece.Look.Facing, Fx);
        }

        Joined InLine(Line line, int id)
        {
            int at = line.Members.FindIndex(one => one.Id == id), last = line.Members.Count - 1;
            var sides = Directions.None;
            if (at > 0) sides |= Toward(line.Members[at], line.Members[at - 1]);
            if (at < last) sides |= Toward(line.Members[at], line.Members[at + 1]);
            return new Joined(new Links(sides, 0), at: AtOf(spots[id].Cell), part: at == 0 || (at == last && line.Kind == ChainKind.BothEnds) ? ChainPart.Head : at == last ? ChainPart.Tail : ChainPart.Middle, count: last + 1);
        }

        static readonly (Directions Side, int Right, int Down)[] Around = { (Directions.Up, 0, -1), (Directions.Down, 0, 1), (Directions.Left, -1, 0), (Directions.Right, 1, 0) };

        Joined InPatch(in Spot spot, int kind)
        {
            var key = (spot.Cell, kind, spot.Group);
            var look = spotted[key].Look;
            bool Same(in Spot from, int right, int down, bool alike)
                => Beside(from.Cell, right, down, out int cell) && spotted.TryGetValue((cell, kind, from.Group), out var other) && (!alike || other.Look == look);
            var here = spot;
            Links LinksOf(bool alike)
            {
                var sides = Directions.None;
                foreach (var (side, right, down) in Around) if (Same(here, right, down, alike) && Connects(here, kind, side, right, down)) sides |= side;
                int corners = here.Carries != Directions.None ? 0 : (Same(here, 1, -1, alike) ? 1 : 0) | (Same(here, 1, 1, alike) ? 2 : 0) | (Same(here, -1, 1, alike) ? 4 : 0) | (Same(here, -1, -1, alike) ? 8 : 0);
                return new Links(sides, corners);
            }

            var all = LinksOf(false);
            var part = spot.Carries == Directions.None ? 0 : (all.Sides & ~spot.Carries) == 0 ? ChainPart.Head : (all.Sides & spot.Carries) == 0 ? ChainPart.Tail : ChainPart.Middle;
            if (!patches.TryGetValue(key, out var patch)) patch = Survey(spot, kind);
            int above = 0;
            for (int cell = spot.Cell; Beside(cell, 0, -1, out cell) && spotted.ContainsKey((cell, kind, spot.Group));) above++;
            return new Joined(all, LinksOf(true), AtOf(spot.Cell), part, patch.Count, patch.First == spot.Cell ? patch.Center - PositionOf(spot.Cell) : (Vector3?)null, spot.Group != 0 && stacks[(spot.Cell, spot.Group)] == 1, above, patch.Crown - PositionOf(spot.Cell));
        }

        /// <summary>挨着的都算连着；传送的，要一格送到另一格才算。</summary>
        bool Connects(in Spot from, int kind, Directions side, int right, int down)
        {
            if (from.Carries == Directions.None || from.Carries == side) return true;
            Beside(from.Cell, right, down, out int cell);
            return spotted[(cell, kind, from.Group)].Carries == Opposite(side);
        }

        Vector2Int AtOf(int cell) => new Vector2Int(state.Board.X(cell), state.Board.Y(cell));

        static Directions Opposite(Directions side) => side == Directions.Up ? Directions.Down : side == Directions.Down ? Directions.Up : side == Directions.Left ? Directions.Right : Directions.Left;

        bool Beside(int cell, int right, int down, out int beside)
        {
            int x = state.Board.X(cell) + right, y = state.Board.Y(cell) + down;
            bool inside = state.Board.Inside(x, y);
            beside = inside ? state.Board.Cell(x, y) : -1;
            return inside;
        }

        /// <summary>从这一格走一遍它所在的那一片：第一格是哪一格，一共几格，正中在哪里，最上面一排的正中在哪里。</summary>
        (int First, int Count, Vector3 Center, Vector3 Crown) Survey(in Spot spot, int kind)
        {
            var found = new List<int> { spot.Cell };
            for (int i = 0; i < found.Count; i++)
                foreach (var (_, right, down) in Around)
                    if (Beside(found[i], right, down, out int cell) && !found.Contains(cell) && spotted.ContainsKey((cell, kind, spot.Group))) found.Add(cell);
            var low = PositionOf(found[0]);
            var high = low;
            foreach (int cell in found) (low, high) = (Vector3.Min(low, PositionOf(cell)), Vector3.Max(high, PositionOf(cell)));
            int first = found.Min(), last = found.Where(cell => state.Board.Y(cell) == state.Board.Y(first)).Max();
            var patch = (first, found.Count, (low + high) / 2f, (PositionOf(first) + PositionOf(last)) / 2f);
            foreach (int cell in found) patches[(cell, kind, spot.Group)] = patch;
            return patch;
        }

        /// <summary>从 <paramref name="from"/> 看，<paramref name="to"/> 在哪一边。</summary>
        Directions Toward(Entity from, Entity to)
        {
            return SideOf(PositionOf(spots[to.Id].Cell) - PositionOf(spots[from.Id].Cell));
        }

        /// <param name="way">y 向上。</param>
        static Directions SideOf(Vector3 way) => Mathf.Abs(way.x) > Mathf.Abs(way.y) ? way.x > 0f ? Directions.Right : Directions.Left : way.y > 0f ? Directions.Up : Directions.Down;

        /// <summary>从尾巴往回收的链条，最末一节往前一节缩回去，要多久；不是这样没的就是 0。</summary>
        float FoldOf(Entity entity)
            => lines.TryGetValue(entity.Id, out var line) && line.Kind == ChainKind.TailRetracts && line.Members[0] != entity && LookOf(entity).TryGetComponent(out ChainView chain) ? chain.Seconds : 0f;

        /// <summary>从尾巴往回收的链条，东西都从头那里出来；别的就是 <paramref name="cell"/>。</summary>
        int HeadOf(Entity entity, int cell)
            => lines.TryGetValue(entity.Id, out var line) && line.Kind == ChainKind.TailRetracts && spots.TryGetValue(line.Members[0].Id, out var head) ? head.Cell : cell;

        /// <summary>链条只剩这一节了，挨打就没了，没有哪一节可以缩。</summary>
        bool IsLastLink(Entity entity) => lines.TryGetValue(entity.Id, out var line) && line.Kind == ChainKind.TailRetracts && line.Members.Count == 1;

        /// <summary>最末一节往前一节缩回去，头跟着动。</summary>
        void Fold(Entity entity, PieceView piece, float start, float seconds)
        {
            var line = lines[entity.Id];
            int place = line.Members.IndexOf(entity);
            var ahead = line.Members[place - 1];
            var way = PositionOf(spots[ahead.Id].Cell) - PositionOf(spots[entity.Id].Cell);
            var size = piece.transform.localScale;
            var at = piece.transform.localPosition;
            if (pieces.TryGetValue(line.Members[0].Id, out var head)) head.PlayShortened(Fx);
            var chain = piece.GetComponent<ChainView>();
            foreach (var member in line.Members) if (member != line.Members[0]) (member == entity ? piece : pieces.TryGetValue(member.Id, out var one) ? one : null)?.GetComponent<ChainView>().PlayAlong();
            void Done(Transform _)
            {
                Unsettle(entity);
                chain.PlayFolded(Fx, at + way / 2f);
                Retire(piece);
            }
            // 前一节是弯头，直直地滑过去接不上，还是压扁
            bool straight = place > 1 && Toward(ahead, line.Members[place - 2]) == Toward(entity, ahead);
            if (chain.Slides && straight)
            {
                piece.Lift();
                tweens.Move(piece.transform, at + way, start, seconds, Done);
                return;
            }
            tweens.Move(piece.transform, at + way / 2f, start, seconds);
            tweens.Resize(piece.transform, new Vector3(way.x == 0f ? size.x : 0f, way.y == 0f ? size.y : 0f, size.z), start, seconds, Done);
        }

        /// <summary>整片卷起来的，卷掉一排要多久；不是就是 0。</summary>
        float RollOf(Entity entity) => LookOf(entity).TryGetComponent(out RollView roll) ? roll.Seconds : 0f;

        /// <summary>最下面一排的这一颗和它上面整列一起往上卷，卷完它就没了，上面的回到原位。</summary>
        void Roll(Entity entity, PieceView piece, float start)
        {
            var spot = spots[entity.Id];
            var patch = spots.Where(one => one.Value.Group == spot.Group && pieces.TryGetValue(one.Key, out var other) && kinds[other] == kinds[piece]).Select(one => one.Key).ToList();
            frozen.UnionWith(patch);   // 卷完才重新拼
            for (int cell = spot.Cell; Beside(cell, 0, -1, out cell);)
            {
                var above = Entity.None;
                foreach (var one in spots) if (one.Value.Cell == cell && one.Value.Group == spot.Group && pieces.TryGetValue(one.Key, out var other) && kinds[other] == kinds[piece]) above = one.Value.Entity;
                if (above.IsNone) break;
                pieces[above.Id].GetComponent<RollView>().Roll(tweens, start);
            }
            piece.GetComponent<RollView>().Roll(tweens, start, () =>
            {
                Unsettle(entity);
                frozen.ExceptWith(patch);
                piece.PlayRemove(Fx);
                Retire(piece);
            });
        }
    }
}
