using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 排一批下落。整批照同一个时钟走，核心说走完第几步，就查 <see cref="BoardTiming.Fall"/> 是多久：一路直落的越来越快，一前一后的始终隔着一格。
    /// <para>自己还有事没演完，或者要经过的格子还被占着、还有攻击没有打到，这一段就推迟到那以后；走进别人让出来的格子的，至少和那一颗推迟得一样多，自己后面的几段也是。
    /// 所以谁也不会撞上谁，没有关系的照常掉。勾了 <see cref="BoardTiming.FallsWaitForAll"/> 的，时钟从这一轮全部打完才开始走。</para>
    /// <para>从顶上补进来的，还没进棋盘就看得见。补充口在棋盘中间的，上面有别的棋子、有洞，所以只画补充口上边以下的那一截。</para>
    /// </summary>
    public sealed partial class BoardPlayer
    {
        /// <summary>一颗棋子这次下落里的一段。</summary>
        sealed class Leg
        {
            public GameEvent Event;
            public PieceDef Piece;
            public (int Width, int Height) Size;
            /// <summary>走完第几步时动身，走完第几步时到。</summary>
            public int From, To;
            /// <summary>从第几行起才算进了棋盘。只有从棋盘中间的补充口进来的不是 0。</summary>
            public int Entry;
            /// <summary>比时钟晚多久。</summary>
            public float Delay;
            /// <summary>推迟是在等哪一格空出来。跟着别的一起推迟的，等的是同一格。</summary>
            public Due Held;
            /// <summary>同一颗的上一段，没有就是 null。</summary>
            public Leg Before;
            /// <summary>这一段演到完的那一刻。</summary>
            public Due Done;
            /// <summary>这一颗在它之后没有别的段。</summary>
            public bool Last;
        }

        Due clock;   // 这一批的时钟从什么时候开始走

        /// <summary>排好从第 <paramref name="i"/> 个事件开始的一批下落，返回排到了哪里。</summary>
        int PlanFalls(IReadOnlyList<GameEvent> events, int i)
        {
            var legs = new List<Leg>();
            for (; i < events.Count && Falls(events[i]); i++) legs.Add(LegOf(events[i]));
            clock = timing.FallsWaitForAll ? settled.As(WaitKind.Rest) : begin;
            var waits = new List<(Leg Before, Leg After)>();   // 后一个至少和前一个推迟得一样多
            Link(legs, waits);
            for (bool changed = true; changed;)
            {
                changed = false;
                foreach (var (before, after) in waits)
                {
                    float delay = after.Delay;
                    if (before.Delay > after.Delay) (after.Delay, after.Held) = (before.Delay, before.Held);
                    if (!WaitsForAll && before.Delay > 0f) Hold(after, before.Held);   // 也不能比那件事还早动身
                    changed |= after.Delay > delay;
                }
            }

            foreach (var leg in legs)
            {
                float start = TimeOf(leg, leg.From), end = TimeOf(leg, leg.To);
                var due = Due.Both(clock.Until(clock + timing.Fall(leg.From)), leg.Held.Until(start));
                if (leg.Before != null) due = Due.Both(due, leg.Before.Done);
                leg.Done = Plan(due.Exactly(start), leg.Event.Entity, leg.Event.Kind == EventKind.Fell ? leg.Event.From : leg.Event.To, PieceAct.Drop, time => Fall(leg, time, end), end - start).Until(end);
            }
            last = Due.Last(settled, last);
            foreach (var leg in legs) last = Due.Last(last, leg.Done);
            if (timing.RoundsWaitForAll) last = begin = last.As(WaitKind.Rest);
            else foreach (var leg in legs)
            {
                latest = leg.Done;
                foreach (var (cell, _) in PathOf(leg))
                {
                    Occupy(leg.Event.Entity, cell, leg.Done);
                    Bar(cell, leg.Done);
                }
            }
            return i;
        }

        Leg LegOf(in GameEvent e)
        {
            bool enters = e.Kind == EventKind.Spawned;
            int row = enters ? e.From : state.Board.Y(e.From);   // 补进来的，From 就是从第几行来，在棋盘上面的是负数
            return new Leg
            {
                Event = e, Piece = state.Config.Pieces[KindOf(e.Entity)], Size = SizeOf(e.Entity), From = e.Value - 1, To = e.Value - 1 + state.Board.Y(e.To) - row,
                Entry = enters ? Mathf.Max(0, row + 1) : 0,   // 从棋盘中间进来的，补充口就在它动身的那一行下面
            };
        }

        /// <summary>前一段到的时间和后一段动身的时间要算得分毫不差，所以都从这里来。</summary>
        float TimeOf(Leg leg, int step) => clock + leg.Delay + timing.Fall(step);

        /// <summary>时钟开始走的时候，前面的全都打完、落稳了，只剩刚消失的还占着格子。</summary>
        bool WaitsForAll => timing.FallsWaitForAll && timing.RoundsWaitForAll;

        /// <summary>到 <paramref name="until"/> 才能动身。</summary>
        void Hold(Leg leg, Due until)
        {
            float delay = until - clock - timing.Fall(leg.From);
            if (delay <= leg.Delay) return;
            (leg.Delay, leg.Held) = (delay, until);
            // 减了再加回来会差一点点。早了一点点也不行：它上一段还没有走完，两段就抢着摆它的位置。
            if (!WaitsForAll) for (float more = 1e-5f; TimeOf(leg, leg.From) < until; more *= 2f) leg.Delay += more;
        }

        /// <summary>到 <paramref name="until"/> 为止，下落的不能进这一格。</summary>
        void Bar(int cell, Due until) => barred[cell] = Due.Last(barred[cell], until);

        /// <summary>看清楚谁跟着谁，和各自经过的格子什么时候空出来。</summary>
        void Link(List<Leg> legs, List<(Leg Before, Leg After)> waits)
        {
            var newest = new Dictionary<int, Leg>();   // 实体 → 它的上一段
            var left = new List<(int Step, Leg Leg)>[state.Board.CellCount];   // 每一格：棋子层的哪几段从这里走开，走完第几步时动身
            foreach (var leg in legs)
            {
                if (newest.TryGetValue(leg.Event.Entity.Id, out var before)) waits.Add((before, leg));
                leg.Before = before;
                newest[leg.Event.Entity.Id] = leg;
                if (!WaitsForAll) Hold(leg, ReadyOf(leg.Event.Entity));
                if (leg.Piece.Layer != Layer.Main) continue;
                foreach (var (cell, step) in PathOf(leg))
                {
                    Hold(leg, holds.Until(cell).As(WaitKind.Cell));
                    if (!WaitsForAll) Hold(leg, barred[cell].As(WaitKind.Cell));
                    if (step < leg.To) (left[cell] ??= new List<(int, Leg)>()).Add((step, leg));
                }
            }
            foreach (var leg in newest.Values) leg.Last = true;

            foreach (var leg in legs)
            {
                if (leg.Piece.Layer != Layer.Main)   // 跟着走的覆盖物，和托着它的那一颗分不开
                {
                    var carrier = left[leg.Event.From].Single(one => one.Step == leg.From).Leg;
                    waits.Add((carrier, leg));
                    if (!WaitsForAll) waits.Add((leg, carrier));   // 它自己还有事没演完，托着它的也要等
                    continue;
                }
                foreach (var (cell, step) in PathOf(leg))
                    if (step > leg.From && left[cell] != null)
                        foreach (var (earlier, other) in left[cell])
                            if (earlier < step && other != leg) waits.Add((other, leg));
            }
        }

        /// <summary>这一段经过哪几格，走完第几步时在那里，从动身的那一格算起。占两格的，每一格各走各的；还没进棋盘的不算。</summary>
        IEnumerable<(int Cell, int Step)> PathOf(Leg leg)
        {
            var board = state.Board;
            var e = leg.Event;
            for (int step = leg.From; step <= leg.To; step++)
            {
                int x = board.X(step == leg.From && e.Kind == EventKind.Fell ? e.From : e.To), y = board.Y(e.To) - (leg.To - step);
                for (int dy = 0; dy < leg.Size.Height; dy++)
                    for (int dx = 0; dx < leg.Size.Width; dx++)
                        if (y + dy >= leg.Entry) yield return (board.Cell(x + dx, y + dy), step);
            }
        }

        /// <summary>掉这一段，到 <paramref name="end"/> 为止。中间停一停的不算落地，最后停下才算。</summary>
        void Fall(Leg leg, float start, float end)
        {
            var e = leg.Event;
            var to = CenterOf(leg.Size, e.To);
            if (e.Kind == EventKind.Spawned) Appear(e, to + Vector3.up * (leg.To - leg.From), made: false);
            var piece = pieces[e.Entity.Id];
            if (leg.Entry > 0) entering.Add((piece, 0.5f - leg.Entry));
            if (leg.Before == null) piece.PlayDrop();
            if (e.Kind == EventKind.Fell) Quiver(e.From);
            Quiver(e.To);
            tweens.Fall(piece.transform, to, start, end, timing.Fall(leg.From), leg.Last ? land : null);
            Acted?.Invoke(piece, PieceAct.Drop, end - start);
        }

        /// <summary>进来的每动一下，都只画补充口上边以下的，整个进了那一格就不用了。</summary>
        void ShowEntering()
        {
            for (int i = entering.Count - 1; i >= 0; i--)
            {
                var (piece, top) = entering[i];
                if (piece.transform.localPosition.y > top - 0.499f) { piece.ShowBelow(top); continue; }
                piece.ShowWhole();
                entering.RemoveAt(i);
            }
        }
    }
}
