using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 每一步开播以前，先从头到尾排一遍：每件事什么时候演，都记进 <see cref="agenda"/>，之后到点就演。
    /// <para>一件事只等两样：引起它的那件事演到；它要碰的棋子和格子，前面的事演完。互不相干的同时演，不排队。
    /// 事件里起因总在结果前面，所以从前往后算一遍就够。</para>
    /// <para>下落要等这一轮全部打完，而且自己经过的格子都空出来；下一轮等全部落稳。</para>
    /// </summary>
    public sealed partial class BoardPlayer
    {
        // 整步都用得到的。
        readonly Dictionary<int, int> merges = new Dictionary<int, int>();       // 要合成的实体 → 合到哪一格
        readonly Dictionary<int, int> newcomers = new Dictionary<int, int>();    // 这一步里才出现的实体 → 哪种棋子
        readonly HashSet<int> needed = new HashSet<int>();                       // 死亡以后还要用它放特效的实体：会飞出去的，要炸好几遍的
        readonly HashSet<int> shooters = new HashSet<int>();                     // 要射光线的彩球
        float begin, last;   // 这一轮从什么时候开始；排好的最晚演到什么时候

        // 只管一轮的。一轮是两次下落之间。
        readonly Dictionary<int, float> ready = new Dictionary<int, float>();            // 实体 → 和它有关的上一件事什么时候演完
        readonly Dictionary<int, float> blasts = new Dictionary<int, float>();           // 爆炸过的实体 → 上一遍什么时候
        readonly Dictionary<int, GameEvent> poised = new Dictionary<int, GameEvent>();   // 核心里已经死亡，射完才不见的彩球 → 它的死亡
        readonly HashSet<int> turned = new HashSet<int>();                               // 射中时就演掉的：第几个事件
        float[] cellReady = new float[0], gathered = new float[0];   // 每一格：上一件事什么时候演完；要在这里合成的什么时候到齐
        float settled, landed;   // 什么时候全部打完；上一个寻路的什么时候落地
        int flown;

        void PlanStep(IReadOnlyList<GameEvent> events)
        {
            LookAhead(events);
            begin = last = now;
            for (int i = 0; i < events.Count;)
            {
                int first = i;
                while (i < events.Count && !Falls(events[i])) i++;
                PlanRound(events, first, i);
                i = PlanFalls(events, i);
            }
            last = Mathf.Max(last, holds.Last);
        }

        /// <summary>死亡记在合成、寻路和再炸一遍的前面，排到死亡时就要知道它后来还有什么事。</summary>
        void LookAhead(IReadOnlyList<GameEvent> events)
        {
            merges.Clear();
            newcomers.Clear();
            needed.Clear();
            shooters.Clear();
            blasts.Clear();
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == EventKind.Merged) merges.Add(e.Entity.Id, e.To);
                if (e.Kind == EventKind.Spawned) newcomers.Add(e.Entity.Id, e.Piece);
                if (IsVolley(e)) shooters.Add(e.Entity.Id);
                if (e.Kind == EventKind.Flew || (IsOwnBlast(events, i) && !blasts.TryAdd(e.Entity.Id, 0f))) needed.Add(e.Entity.Id);
            }
        }

        void PlanRound(IReadOnlyList<GameEvent> events, int first, int end)
        {
            if (cellReady.Length != state.Board.CellCount) (cellReady, gathered) = (new float[state.Board.CellCount], new float[state.Board.CellCount]);
            Array.Clear(cellReady, 0, cellReady.Length);
            Array.Clear(gathered, 0, gathered.Length);
            ready.Clear();
            blasts.Clear();
            poised.Clear();
            turned.Clear();
            flown = 0;
            settled = begin;
            float start = begin;   // 正在排的这次攻击，什么时候打出去
            int center = -1;       // 从哪一格往外炸，不是爆炸就是 −1
            for (int i = first; i < end; i++)
            {
                if (turned.Contains(i)) continue;
                var e = events[i];
                float at;
                switch (e.Kind)
                {
                    case EventKind.Swapped:
                        agenda.Add(begin, time => Swap(pieces[e.Entity.Id], pieces[e.Other.Id], e.From, e.To, time));
                        start = settled = begin += timing.Swap;
                        break;
                    case EventKind.Attacked:
                        start = StartOfAttack(events, first, i);
                        center = e.Damage == DamageKinds.Explosion ? e.To : -1;
                        settled = Mathf.Max(settled, start);
                        break;
                    case EventKind.Damaged:
                    case EventKind.Died:
                        // 被爆炸波及的，离得越远越晚。
                        at = Mathf.Max(ReadyOf(e), start + (center < 0 ? 0f : Spread(center, e.To)));
                        Occupy(e.Entity, e.To, at);
                        if (e.Kind == EventKind.Died) PlanDeath(e, at);
                        else if (e.Value > 0)
                        {
                            agenda.Add(at, _ => Hurt(e.Entity, e.Value));
                            last = Mathf.Max(last, at);
                        }
                        break;
                    case EventKind.Left:
                        PlanVanish(e, Mathf.Max(ReadyOf(e), start));
                        break;
                    case EventKind.Flew:
                        PlanFlight(events, i);
                        break;
                    case EventKind.Spawned:
                        at = Mathf.Max(ReadyOf(e), gathered[e.To]);
                        agenda.Add(at, _ => Appear(e, CenterOf(e.Piece, e.To), made: true));
                        Occupy(e.Entity, e.To, at);
                        settled = Mathf.Max(settled, at);
                        break;
                }
            }
            agenda.Add(settled, _ => Release());
        }

        /// <summary>排好从第 <paramref name="i"/> 个事件开始的一批下落，返回排到了哪里。</summary>
        int PlanFalls(IReadOnlyList<GameEvent> events, int i)
        {
            begin = Mathf.Max(settled, last);
            holds.BeginFalls();
            for (; i < events.Count && Falls(events[i]); i++)
            {
                var e = events[i];
                float start = Mathf.Max(settled, holds.StartOf(e));
                float seconds = timing.Fall(state.Board.Y(e.To) - (e.Kind == EventKind.Fell ? state.Board.Y(e.From) : e.From));
                agenda.Add(start, time => Fall(e, time, seconds));
                begin = Mathf.Max(begin, start + seconds);
            }
            last = begin;
            return i;
        }

        /// <summary>第 <paramref name="attack"/> 个事件是一次攻击：它什么时候打出去。来源自己要先演什么，也在这里排好。</summary>
        /// <param name="first">这一轮从第几个事件开始。</param>
        float StartOfAttack(IReadOnlyList<GameEvent> events, int first, int attack)
        {
            var e = events[attack];
            if (attack > first && events[attack - 1].Kind == EventKind.Flew) return landed;
            if (e.Entity.IsNone) return ReadyOf(events, TargetsOf(events, attack), begin);   // 匹配的几个，有一个还没好就一起等
            float start = ReadyOf(e.Entity);
            if (IsVolley(e) && poised.Remove(e.Entity.Id, out var death)) return PlanVolley(events, attack, death, start);
            if (!IsOwnBlast(events, attack)) return start;
            if (blasts.TryGetValue(e.Entity.Id, out float earlier)) start = PlanRepeat(e, earlier);
            blasts[e.Entity.Id] = start;
            return start;
        }

        /// <summary>轮到它死亡：要先演前摇的，演完才算；要射光线的彩球，射完才算。</summary>
        void PlanDeath(GameEvent e, float at)
        {
            var look = LookOf(e.Entity);
            if (shooters.Contains(e.Entity.Id) && look.TryGetComponent(out ColorBallView _))
            {
                poised.Add(e.Entity.Id, e);
                return;
            }
            float seconds = look.SecondsBeforeDying(Fx, state.Config.Pieces[KindOf(e.Entity)]);
            if (seconds > 0f) agenda.Add(at, _ => WindUp(e.Entity));
            PlanVanish(e, at + seconds);
        }

        /// <summary>死亡或离场。格子先占住，等它不见了，上面的才能掉过来；铺在地上的不占位置，不用等。</summary>
        void PlanVanish(GameEvent e, float at)
        {
            agenda.Add(at, time => Vanish(e, time));
            last = Mathf.Max(last, at);
            bool died = e.Kind == EventKind.Died;
            float free = at + (died ? LookOf(e.Entity).HoldSeconds : timing.Shrink);
            if (merges.TryGetValue(e.Entity.Id, out int target))
            {
                free = at + (died ? timing.Merge : timing.Swap);
                gathered[target] = Mathf.Max(gathered[target], free);
            }
            var def = state.Config.Pieces[KindOf(e.Entity)];
            for (int y = 0; y < def.Height; y++)
                for (int x = 0; x < def.Width; x++)
                {
                    int cell = e.To + state.Board.Cell(x, y);
                    Occupy(e.Entity, cell, at);
                    if (def.Layer != Layer.Ground) holds.Hold(cell, free);
                }
        }

        /// <summary>
        /// 彩球一根一根射向这次攻击的目标，射完再等一会儿，它自己才死亡。
        /// 目标死不死由后面的事件演；被转换的，射中时就换上新的，但是全部射完才能触发。
        /// </summary>
        /// <param name="attack">这次攻击是第几个事件。</param>
        /// <param name="death">彩球的死亡，攻击之前就已经发生了。</param>
        /// <returns>什么时候射完。</returns>
        float PlanVolley(IReadOnlyList<GameEvent> events, int attack, GameEvent death, float start)
        {
            var ball = death.Entity;
            var look = LookOf(ball).GetComponent<ColorBallView>();
            var targets = TargetsOf(events, attack);
            var order = ColorBallView.OrderOf(targets.ConvertAll(target => PositionOf(events[target].To) - PositionOf(death.To)));
            start = ReadyOf(events, targets, start);
            float seconds = look.SecondsFor(targets.Count), stop = start + seconds;
            agenda.Add(start, _ => Shoot(ball, seconds));
            for (int shot = 0; shot < order.Count; shot++)
            {
                int index = targets[order[shot]];
                var target = events[index];
                var struck = target.Entity;
                float landing = start + look.LandingOf(shot);
                agenda.Add(start + look.StartOf(shot), time => ShootAt(ball, target.To, time));
                if (target.Kind == EventKind.Left)
                {
                    var made = events[index + 1];
                    struck = made.Entity;
                    agenda.Add(landing, _ => Turn(target, made));
                    turned.Add(index);
                    turned.Add(index + 1);
                    Occupy(struck, made.To, stop);
                }
                agenda.Add(landing, _ => Strike(ball, struck, stop));
                agenda.Add(stop, _ => pieces[struck.Id].Calm());
            }
            PlanVanish(death, stop);
            return stop;
        }

        /// <summary>同一个棋子又炸一遍：等够间隔，在原地再放一次特效。波及的格子先占住，免得空着的一炸就掉。</summary>
        /// <param name="earlier">上一遍什么时候炸的。</param>
        /// <returns>这一遍什么时候炸。</returns>
        float PlanRepeat(GameEvent e, float earlier)
        {
            var look = LookOf(e.Entity);
            float again = earlier + (look.TryGetComponent(out ExplosionView blast) ? blast.Interval : 0f);
            agenda.Add(earlier, _ => WaitToRepeat(e.Entity));
            agenda.Add(again, _ => Repeat(e.Entity));

            var def = state.Config.Pieces[KindOf(e.Entity)];
            if (!def.Components.TryGet(out Explosion explosion)) return again;
            var cells = new int[state.Board.CellCount];
            int count = explosion.Area.Cells(state.Board, e.To, def.Width, def.Height, e.Traits.Axis, cells);
            for (int i = 0; i < count; i++) holds.Hold(cells[i], again + Spread(e.To, cells[i]) + look.HoldSeconds);
            return again;
        }

        /// <summary>
        /// 寻路：它自己死亡以后就起飞，不管别的棋子还在演什么。落地要照事件的先后，隔开一点；
        /// 终点上的还没轮到，就飞慢一点，等到了再落地。
        /// </summary>
        void PlanFlight(IReadOnlyList<GameEvent> events, int flight)
        {
            var e = events[flight];
            var seek = SeekOf(e);
            float start = ReadyOf(e.Entity), seconds = 0f, apart = 0f;
            bool toLeft = flown % 2 == 0;   // 轮着往两边弯；会弯到棋盘外面的，就换另一边
            if (seek != null)
            {
                Vector3 from = CenterOf(e.Piece, e.From), to = PositionOf(e.To);
                if (!OnBoard(seek.CornerOf(from, to, toLeft)) && OnBoard(seek.CornerOf(from, to, !toLeft))) toLeft = !toLeft;
                start += seek.Delay;
                seconds = seek.SecondsFor(e.Traits.Axis, from, to, toLeft);
                apart = seek.Interval;
            }
            float landing = ReadyOf(events, TargetsOf(events, flight + 1), start + seconds);
            if (flown++ > 0) landing = Mathf.Max(landing, landed + apart);
            if (seek != null) agenda.Add(start, _ => Launch(e, seek, toLeft, landing));
            agenda.Add(landing, _ => LandHit(e, seek));
            landed = landing;
        }

        /// <summary>这个棋子什么时候能演下一件事。</summary>
        float ReadyOf(Entity entity) => ready.TryGetValue(entity.Id, out float at) ? Mathf.Max(begin, at) : begin;

        /// <summary>这件事碰到的棋子和格子，什么时候都能演下一件事。</summary>
        float ReadyOf(in GameEvent e) => Mathf.Max(ReadyOf(e.Entity), cellReady[e.To]);

        /// <summary>这几件事碰到的全都能演了，而且不早于 <paramref name="earliest"/>。</summary>
        float ReadyOf(IReadOnlyList<GameEvent> events, List<int> targets, float earliest)
        {
            foreach (int target in targets) earliest = Mathf.Max(earliest, ReadyOf(events[target]));
            return earliest;
        }

        /// <summary>到这个时候为止，这个棋子和这一格都有事在演。</summary>
        void Occupy(Entity entity, int cell, float until)
        {
            ready[entity.Id] = Mathf.Max(ReadyOf(entity), until);
            cellReady[cell] = Mathf.Max(cellReady[cell], until);
        }

        float Spread(int from, int to) => timing.Spread * Vector3.Distance(PositionOf(from), PositionOf(to));

        /// <summary>这一颗的画面；这一步里才出现、还没有上场的，就是它的预制体。</summary>
        PieceView LookOf(Entity entity) => pieces.TryGetValue(entity.Id, out var piece) ? piece : prefabs[newcomers[entity.Id]];

        int KindOf(Entity entity) => pieces.TryGetValue(entity.Id, out var piece) ? kinds[piece] : newcomers[entity.Id];

        SeekView SeekOf(in GameEvent flight) => prefabs[flight.Piece].TryGetComponent(out SeekView seek) ? seek : null;

        /// <summary>要从上面掉下来的：原来就在的往下掉，和从顶上补充的。直接出现在格子里的不算。</summary>
        static bool Falls(in GameEvent e) => e.Kind == EventKind.Fell || (e.Kind == EventKind.Spawned && e.From < 0);

        /// <summary>彩球的攻击：有来源，又选了颜色。</summary>
        static bool IsVolley(in GameEvent e) => e.Kind == EventKind.Attacked && !e.Entity.IsNone && e.Traits.Color != Colors.None;

        /// <summary>棋子在自己那一格爆炸。紧跟在寻路后面的不算，那是飞到终点打的一下。</summary>
        static bool IsOwnBlast(IReadOnlyList<GameEvent> events, int i)
            => events[i].Kind == EventKind.Attacked && events[i].Damage == DamageKinds.Explosion && !events[i].Entity.IsNone && (i == 0 || events[i - 1].Kind != EventKind.Flew);

        /// <summary>这次攻击直接打中的，是第几个事件：挨打的，和被转换的。只受溅射的不算；地面是跟着上面的一起挨打的，也不算。</summary>
        List<int> TargetsOf(IReadOnlyList<GameEvent> events, int attack)
        {
            var targets = new List<int>();
            for (int i = attack + 1; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == EventKind.Left || (e.Kind == EventKind.Damaged && e.Damage != DamageKinds.Splash))
                {
                    if (state.Config.Pieces[KindOf(e.Entity)].Layer != Layer.Ground) targets.Add(i);
                }
                else if (e.Kind != EventKind.Damaged && e.Kind != EventKind.Died && (e.Kind != EventKind.Spawned || Falls(e))) break;
            }
            return targets;
        }
    }
}
