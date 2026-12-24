using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 排一批下落。整批照同一个时钟走，核心说走完第几步，就查 <see cref="BoardTiming.Fall"/> 是多久：一路直落的越来越快，一前一后的始终隔着一格。
    /// <para>要经过的格子还被占着，这一段就推迟到它空出来；走进别人让出来的格子的，至少和那一颗推迟得一样多，自己后面的几段也是。
    /// 所以谁也不会撞上谁，没有关系的照常掉。</para>
    /// </summary>
    public sealed partial class BoardPlayer
    {
        /// <summary>一颗棋子这次下落里的一段。</summary>
        sealed class Leg
        {
            public GameEvent Event;
            public PieceDef Piece;
            /// <summary>走完第几步时动身，走完第几步时到。</summary>
            public int From, To;
            /// <summary>比时钟晚多久。</summary>
            public float Delay;
            /// <summary>这一颗在它之前、之后没有别的段。</summary>
            public bool First, Last;
        }

        /// <summary>排好从第 <paramref name="i"/> 个事件开始的一批下落，返回排到了哪里。</summary>
        int PlanFalls(IReadOnlyList<GameEvent> events, int i)
        {
            var legs = new List<Leg>();
            for (; i < events.Count && Falls(events[i]); i++) legs.Add(LegOf(events[i]));
            var waits = new List<(Leg Before, Leg After)>();   // 后一个至少和前一个推迟得一样多
            Link(legs, waits);
            for (bool changed = true; changed;)
            {
                changed = false;
                foreach (var (before, after) in waits)
                {
                    if (before.Delay <= after.Delay) continue;
                    after.Delay = before.Delay;
                    changed = true;
                }
            }

            begin = Mathf.Max(settled, last);
            foreach (var leg in legs)
            {
                float end = TimeOf(leg, leg.To);
                agenda.Add(TimeOf(leg, leg.From), time => Fall(leg, time, end));
                begin = Mathf.Max(begin, end);
            }
            last = begin;
            return i;
        }

        Leg LegOf(in GameEvent e)
        {
            int rows = state.Board.Y(e.To) - (e.Kind == EventKind.Fell ? state.Board.Y(e.From) : e.From);   // 从顶上进来的，From 就是第几行，是负数
            return new Leg { Event = e, Piece = state.Config.Pieces[KindOf(e.Entity)], From = e.Value - 1, To = e.Value - 1 + rows };
        }

        /// <summary>前一段到的时间和后一段动身的时间要算得分毫不差，所以都从这里来。</summary>
        float TimeOf(Leg leg, int step) => settled + leg.Delay + timing.Fall(step);

        /// <summary>看清楚谁跟着谁，和各自经过的格子什么时候空出来。</summary>
        void Link(List<Leg> legs, List<(Leg Before, Leg After)> waits)
        {
            var latest = new Dictionary<int, Leg>();   // 实体 → 它的上一段
            var left = new List<(int Step, Leg Leg)>[state.Board.CellCount];   // 每一格：棋子层的哪几段从这里走开，走完第几步时动身
            foreach (var leg in legs)
            {
                if (latest.TryGetValue(leg.Event.Entity.Id, out var before)) waits.Add((before, leg));
                leg.First = before == null;
                latest[leg.Event.Entity.Id] = leg;
                if (leg.Piece.Layer != Layer.Main) continue;
                foreach (var (cell, step) in PathOf(leg))
                {
                    leg.Delay = Mathf.Max(leg.Delay, holds.Until(cell) - settled - timing.Fall(leg.From));
                    if (step < leg.To) (left[cell] ??= new List<(int, Leg)>()).Add((step, leg));
                }
            }
            foreach (var leg in latest.Values) leg.Last = true;

            foreach (var leg in legs)
            {
                if (leg.Piece.Layer != Layer.Main)   // 跟着走的覆盖物，和托着它的那一颗分不开
                {
                    waits.Add((left[leg.Event.From].Single(one => one.Step == leg.From).Leg, leg));
                    continue;
                }
                foreach (var (cell, step) in PathOf(leg))
                    if (step > leg.From && left[cell] != null)
                        foreach (var (earlier, other) in left[cell])
                            if (earlier < step && other != leg) waits.Add((other, leg));
            }
        }

        /// <summary>这一段经过哪几格，走完第几步时在那里，从动身的那一格算起。占两格的，每一格各走各的；还在棋盘上面的不算。</summary>
        IEnumerable<(int Cell, int Step)> PathOf(Leg leg)
        {
            var board = state.Board;
            var e = leg.Event;
            for (int step = leg.From; step <= leg.To; step++)
            {
                int x = board.X(step == leg.From && e.Kind == EventKind.Fell ? e.From : e.To), y = board.Y(e.To) - (leg.To - step);
                for (int dy = 0; dy < leg.Piece.Height; dy++)
                    for (int dx = 0; dx < leg.Piece.Width; dx++)
                        if (y + dy >= 0) yield return (board.Cell(x + dx, y + dy), step);
            }
        }

        /// <summary>掉这一段，到 <paramref name="end"/> 为止。中间停一停的不算落地，最后停下才算。</summary>
        void Fall(Leg leg, float start, float end)
        {
            var e = leg.Event;
            var to = CenterOf(leg.Piece, e.To);
            if (e.Kind == EventKind.Spawned) Appear(e, to + Vector3.up * (leg.To - leg.From), made: false);
            var piece = pieces[e.Entity.Id];
            if (leg.First) piece.PlayDrop();
            if (e.Kind == EventKind.Fell) Quiver(e.From);
            Quiver(e.To);
            tweens.Fall(piece.transform, to, start, end, timing.Fall(leg.From), leg.Last ? land : null);
            Acted?.Invoke(piece, PieceAct.Drop, end - start);
        }
    }
}
