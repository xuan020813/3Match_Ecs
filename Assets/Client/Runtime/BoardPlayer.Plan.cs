using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 每一步开播以前，先从头到尾排一遍：每件事什么时候演，都记进 <see cref="agenda"/>，之后到点就演。
    /// <para>一件事只等两样：引起它的那件事演到；它要碰的棋子和格子，前面的事演完。互不相干的同时演，不排队。
    /// 事件里起因总在结果前面，所以从前往后算一遍就够。</para>
    /// <para>下落要等自己经过的格子都打完、都空出来，在 BoardPlayer.Falls.cs 里排；下一轮要打的那几颗落稳了，就接着打。</para>
    /// <para>有三处可以改成等整个棋盘，都在 <see cref="BoardTiming"/> 里，平常不等：下落等这一轮全部打完，下一轮等全部落稳，说不出起因的等前面全部打完。
    /// 玩家走下一步总是等全部演完，见 <see cref="Busy"/>：播放时要看局面，局面不能先往前走。</para>
    /// </summary>
    public sealed partial class BoardPlayer
    {
        // 整步都用得到的。
        readonly Dictionary<int, int> merges = new Dictionary<int, int>();       // 要合成的实体 → 合到哪一格
        readonly Dictionary<int, (int Kind, Directions Facing)> newcomers = new Dictionary<int, (int, Directions)>();    // 这一步里才出现的实体 → 哪种棋子，朝哪边
        readonly HashSet<int> struck = new HashSet<int>();                       // 正在排的这次攻击，已经打中的实体
        readonly Dictionary<int, GameEvent> calls = new Dictionary<int, GameEvent>();   // 第几个事件是被叫动的 → 叫它的那一颗的死亡
        readonly HashSet<int> called = new HashSet<int>();                       // 死亡以后要飞去叫别的棋子的实体
        readonly HashSet<int> needed = new HashSet<int>();                       // 死亡以后还要用它放特效的实体：会飞出去的，要炸好几遍的，光束会被挡住的
        readonly HashSet<int> shooters = new HashSet<int>();                     // 要射光线的彩球
        readonly Dictionary<int, GameEvent> reveals = new Dictionary<int, GameEvent>();   // 会碎的壳 → 里面那一颗露出来
        readonly Dictionary<int, float> arrived = new Dictionary<int, float>();  // 搬动过的实体 → 上一次什么时候到的
        readonly Dictionary<int, (int Cell, float Until)> perches = new Dictionary<int, (int, float)>();   // 被叫动的实体 → 上次动身前待在哪一格、待到什么时候
        readonly Dictionary<int, PieceView> belts = new Dictionary<int, PieceView>();   // 铺着传送的格子 → 那一格传送
        readonly Dictionary<int, int> blows = new Dictionary<int, int>();        // 自己会爆炸的实体 → 第一遍是第几个事件
        Due begin, last;       // 最早从什么时候开始；排好的最晚演到什么时候
        Due latest, reached;   // 记录里上一件说得出起因的是什么时候；上一条目标是什么时候完成的
        Due[] barred = new Due[0];   // 每一格：攻击还没有扫到，搬动的、上一批下落的还没有过去，到这时为止下落的不能进来

        // 到现在为止的。下一轮要等全部落稳的，一轮一清：那时前面的都演完了。
        readonly Dictionary<int, Due> ready = new Dictionary<int, Due>();                // 实体 → 和它有关的上一件事什么时候演完
        Due[] cellReady = new Due[0], gathered = new Due[0];   // 每一格：上一件事什么时候演完；要在这里合成的什么时候到齐
        readonly Dictionary<int, Due> readyBefore = new Dictionary<int, Due>();          // 同上，到这一轮开始以前为止的
        Due[] cellReadyBefore = new Due[0];

        // 只管一轮的。一轮是两次下落之间。
        readonly HashSet<int> acted = new HashSet<int>();                                // 演过什么的实体
        readonly Dictionary<int, Due> blasts = new Dictionary<int, Due>();               // 爆炸过的实体 → 上一遍什么时候
        readonly Dictionary<int, GameEvent> poised = new Dictionary<int, GameEvent>();   // 核心里已经死亡，射完才不见的彩球 → 它的死亡
        readonly HashSet<int> planned = new HashSet<int>();                              // 射中时就演掉的，和跟着同一批排过的：第几个事件
        Due settled, landed;   // 什么时候全部打完；上一个寻路的什么时候落地
        int flown;

        BoosterDef used;   // 这一步用的道具，不是用道具就是 null

        void PlanStep(IReadOnlyList<GameEvent> events)
        {
            LookAhead(events);
            begin = last = latest = reached = new Due(now);
            Forget();
            Array.Clear(barred, 0, barred.Length);
            used = events.Count > 0 && events[0].Kind == EventKind.Used ? state.Config.Boosters[events[0].Piece] : null;
            for (int i = 0; i < events.Count; round++)
            {
                int first = i;
                while (i < events.Count && !Falls(events[i])) i++;
                PlanRound(events, first, i);
                i = PlanFalls(events, i);
            }
            last = Due.Last(last, holds.Last);
            if (!timing.RoundsWaitForAll) agenda.Add(last, _ => Release());
        }

        /// <summary>前面的都演完了，不用再记着。</summary>
        void Forget()
        {
            int count = state.Board.CellCount;
            if (cellReady.Length != count) (cellReady, gathered, cellReadyBefore, barred) = (new Due[count], new Due[count], new Due[count], new Due[count]);
            Array.Clear(cellReady, 0, count);
            Array.Clear(gathered, 0, count);
            ready.Clear();
        }

        /// <summary>死亡记在合成、寻路和再炸一遍的前面，排到死亡时就要知道它后来还有什么事。</summary>
        void LookAhead(IReadOnlyList<GameEvent> events)
        {
            merges.Clear();
            newcomers.Clear();
            calls.Clear();
            called.Clear();
            var waiting = new List<GameEvent>();   // 这一轮里消除了、还没有叫动谁的
            needed.Clear();
            shooters.Clear();
            reveals.Clear();
            arrived.Clear();
            perches.Clear();
            belts.Clear();
            blows.Clear();
            foreach (var piece in pieces.Values) if (state.Config.Pieces[kinds[piece]].Components.TryGet(out Belt _)) belts[CellAt(piece.transform.position)] = piece;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == EventKind.Merged) merges.Add(e.Entity.Id, e.To);
                if (e.Kind == EventKind.Spawned || e.Kind == EventKind.Released) newcomers.Add(e.Entity.Id, (e.Piece, e.Traits.Direction));
                if (e.Kind == EventKind.Released && !e.Other.IsNone && e.From == e.To && state.Config.Pieces[KindOf(e.Other)].Components.TryGet(out Container _)) reveals.TryAdd(e.Other.Id, e);
                if (IsVolley(e)) shooters.Add(e.Entity.Id);
                if (Falls(e)) waiting.Clear();
                if (e.Kind == EventKind.Died && prefabs[KindOf(e.Entity)].TryGetComponent(out CallView _)) waiting.Add(e);
                if (e.Kind == EventKind.Moved && state.Config.Pieces[KindOf(e.Entity)].Components.TryGet(out Climb climb) && climb.When == ClimbTime.EachCleared)
                {
                    int one = waiting.FindIndex(gone => KindOf(gone.Entity) == climb.Cleared.Index);
                    if (one >= 0)
                    {
                        calls.Add(i, waiting[one]);
                        called.Add(waiting[one].Entity.Id);
                        waiting.RemoveAt(one);
                    }
                }
                if (e.Kind == EventKind.Flew || (IsOwnBlast(events, i) && !blows.TryAdd(e.Entity.Id, i))) needed.Add(e.Entity.Id);
            }
            for (int i = 0; i < events.Count; i++) if (IsOwnBlast(events, i) && StopsOf(events, i).Count > 0) needed.Add(events[i].Entity.Id);
        }

        void PlanRound(IReadOnlyList<GameEvent> events, int first, int end)
        {
            if (timing.RoundsWaitForAll)
            {
                Forget();
                latest = begin;
            }
            else
            {
                Array.Copy(cellReady, cellReadyBefore, cellReady.Length);
                readyBefore.Clear();
                foreach (var one in ready) readyBefore.Add(one.Key, one.Value);
            }
            acted.Clear();
            blasts.Clear();
            poised.Clear();
            planned.Clear();
            flown = 0;
            settled = begin;
            Due start = begin;     // 正在排的这次攻击，什么时候打出去
            int center = -1;       // 从哪一格往外炸，不是爆炸就是 −1
            bool oneByOne = false; // 是「打到空」
            Due hit = begin;       // 它刚刚打中的那一下是什么时候，打在哪一格
            int hitCell = -1;
            for (int i = first; i < end; i++)
            {
                if (planned.Contains(i)) continue;
                var e = events[i];
                Due at;
                switch (e.Kind)
                {
                    case EventKind.Used:
                        start = settled = begin = latest = last = PlanUse(e);
                        break;
                    case EventKind.ShowStarted:
                    case EventKind.AllSetOff:
                        // 都演完了才开始放，都放好了才一起引爆，谁也不先炸。
                        start = begin = latest = settled = Due.Last(latest, Due.Last(settled, last)).As(WaitKind.Rest);
                        if (e.Kind == EventKind.ShowStarted) agenda.Add(begin, _ => ShowCounted?.Invoke(e.Value));
                        break;
                    case EventKind.Rewarded:
                        // 一颗接一颗；头一颗等前面的都演完，例如送的要等这一步算完，放满了引爆过的要等补下来的落稳。
                        if (i < 3 || events[i - 3].Kind != EventKind.Rewarded) start = begin = latest = settled = Due.Last(settled, last).As(WaitKind.Rest);
                        if (e.Value >= 0) agenda.Add(latest, _ => ShowCounted?.Invoke(e.Value));
                        break;
                    case EventKind.Swapped:
                        at = Due.Both(Plan(begin, e.Entity, e.From, PieceAct.Swap, time => Swap(pieces[e.Entity.Id], pieces[e.Other.Id], e.From, e.To, time), timing.Swap), Note(begin, e.Other, e.To, PieceAct.Swap, timing.Swap));
                        start = settled = begin = latest = at + timing.Swap;
                        break;
                    case EventKind.Attacked:
                        start = StartOfAttack(events, first, i);
                        center = e.Damage != DamageKinds.Explosion || (e.Entity.IsNone && BlastOfUsed == null) ? -1 : IsOwnBlast(events, i) ? CenterOfBlast(e) : e.To;
                        settled = Due.Last(settled, start);
                        BarArea(events, i, start);
                        oneByOne = IsOwnBlast(events, i) && state.Config.Pieces[KindOf(e.Entity)].Components.TryGet(out Explosion explosion) && explosion.UntilEmpty == YesNo.Yes;
                        (hit, hitCell) = (start, -1);
                        struck.Clear();
                        break;
                    case EventKind.Released:
                    case EventKind.Moved:
                    case EventKind.Died when e.Value != 0:
                        PlanBatch(events, i, end);
                        break;
                    case EventKind.Healed:
                    case EventKind.Recolored:
                        at = Due.Both(CausedAt(e.Entity), cellReady[e.To].As(WaitKind.Cell));
                        at = e.Kind == EventKind.Healed ? Plan(at, e.Entity, e.To, PieceAct.Heal, _ => Heal(e.Entity, e.Value)) : Plan(at, e.Entity, e.To, PieceAct.Recolor, _ => Recolor(e.Entity, e.Traits));
                        Occupy(e.Entity, e.To, at);
                        last = Due.Last(last, at);
                        break;
                    case EventKind.Damaged:
                    case EventKind.Died:
                        // 被爆炸波及的，离得越远越晚。「打到空」的一下接一下。自己没有挨打的，是跟着刚才挨打的那一颗死亡的。
                        at = start + (center < 0 ? 0f : Spread(center, e.To));
                        if (e.Kind == EventKind.Died && !struck.Contains(e.Entity.Id)) at = hit;
                        else if (e.Kind == EventKind.Damaged && oneByOne) at = Due.Both(at, hit + (e.To == hitCell ? timing.Spread : 0f));
                        at = Due.Both(ReadyOf(e), at);
                        if (e.Kind == EventKind.Died)
                        {
                            at = Due.Both(Due.Both(at, MetAt(e.Entity)), BlowReady(events, e.Entity));
                            Occupy(e.Entity, e.To, at);
                            PlanDeath(e, at);
                            latest = ReadyOf(e.Entity);
                            break;
                        }
                        if (e.Value > 0 || !DiesNext(events, i))   // 血扣光了，也可以还留着
                        {
                            at = Plan(at, e.Entity, e.To, PieceAct.Hurt, _ => Hurt(e.Entity, e.Value));
                            last = Due.Last(last, at);
                        }
                        struck.Add(e.Entity.Id);
                        (hit, hitCell) = (at, e.To);
                        Occupy(e.Entity, e.To, at);
                        latest = at;
                        break;
                    case EventKind.Watered:
                        PlanGrass(events, i, end, start);
                        break;
                    case EventKind.Found:
                        at = ReadyOf(e.Entity);
                        agenda.Add(at, _ => Fill(e.Entity, false, PieceAct.Find));
                        if (planning != null && !HasDied(events, i)) at = Note(at, e.Entity, e.To, PieceAct.Find);
                        last = Due.Last(last, at);
                        break;
                    case EventKind.ColorSpent:
                        agenda.Add(ReadyOf(e.Entity), _ => SpendColor(e.Entity, e.Traits.Color, e.Value));
                        break;
                    case EventKind.Collected:
                        PlanCollected(e);
                        break;
                    case EventKind.GoalChanged:
                        if (e.Value == 0) reached = Due.Last(reached, e.Entity.IsNone ? latest : ReadyOf(e.Entity));
                        break;
                    case EventKind.Exited:
                        if (!timing.OthersWaitForAll) acted.Add(e.Entity.Id);   // 是它自己走到出口的
                        break;
                    case EventKind.Hid:
                    case EventKind.Ran:
                        PlanHiding(events, i, end);
                        break;
                    case EventKind.Left:
                        PlanLeaving(events, i, end, start);
                        if (i > first && events[i - 1].Kind == EventKind.Rewarded) begin = latest = ReadyOf(events[i + 1].Entity) + timing.Reward;
                        break;
                    case EventKind.Flew:
                        PlanFlight(events, i);
                        break;
                    case EventKind.Spawned:
                        at = Plan(Due.Both(ReadyOf(e), gathered[e.To]), e.Entity, e.To, PieceAct.Appear, _ => Make(e));
                        Occupy(e.Entity, e.To, at);
                        settled = Due.Last(settled, at);
                        latest = at;
                        break;
                }
            }
            if (timing.RoundsWaitForAll) agenda.Add(settled, _ => Release());
        }

        /// <summary>道具先敲下去，棋盘上的事都从敲到的那一刻开始。</summary>
        /// <returns>什么时候敲到。</returns>
        Due PlanUse(GameEvent e)
        {
            var look = Boosters.FirstOrDefault(one => one.name == used.Id);
            float seconds = look == null ? 0f : look.HitAt;
            return Plan(begin, Entity.None, e.From, PieceAct.Use, _ => { if (look != null && look.Fx != null && e.From >= 0) Fx.Play(look.Fx, 1f, PositionOf(e.From)); }, seconds) + seconds;
        }

        /// <summary>这一步用的道具自己会爆炸，就是它的爆炸。</summary>
        Explosion? BlastOfUsed => used != null && used.Effects.TryGet(out Explosion explosion) ? explosion : (Explosion?)null;

        /// <summary>第 <paramref name="attack"/> 个事件是一次攻击：它什么时候打出去。来源自己要先演什么，也在这里排好。</summary>
        /// <param name="first">这一轮从第几个事件开始。</param>
        Due StartOfAttack(IReadOnlyList<GameEvent> events, int first, int attack)
        {
            var e = events[attack];
            if (attack > first && events[attack - 1].Kind == EventKind.Flew) return landed;
            var before = ReadyBefore(events, attack);
            if (e.Entity.IsNone) return ReadyOf(events, TargetsOf(events, attack), Due.Both(begin, before));   // 匹配的几个，有一个还没好就一起等
            var start = Due.Both(ReadyOf(e.Entity), before);
            if (IsVolley(e) && poised.Remove(e.Entity.Id, out var death)) return PlanVolley(events, attack, death, start);
            if (!IsOwnBlast(events, attack)) return start;
            if (blasts.TryGetValue(e.Entity.Id, out var earlier)) start = PlanRepeat(e, Due.Both(earlier, before));
            blasts[e.Entity.Id] = start;
            PlanStops(events, attack, start, () => gone[e.Entity.Id].TryGetComponent(out ExplosionView blast) ? blast.Played : null);
            return start;
        }

        /// <summary>这次攻击打到的，上一轮的事都演完了没有，例如还在往下掉。等全部落稳才有下一轮的，早就演完了。</summary>
        Due ReadyBefore(IReadOnlyList<GameEvent> events, int attack)
        {
            Due due = default;
            if (timing.RoundsWaitForAll) return due;
            for (int i = attack + 1; i < events.Count && !Falls(events[i]) && events[i].Kind != EventKind.Attacked && events[i].Kind != EventKind.Flew; i++)
            {
                var e = events[i];
                if (e.Kind != EventKind.Damaged && !(e.Kind == EventKind.Died && i == attack + 1) && !IsConverted(events, attack, i)) continue;
                if (readyBefore.TryGetValue(e.Entity.Id, out var at)) due = Due.Both(due, at.As(WaitKind.Together));
                due = Due.Both(due, cellReadyBefore[e.To].As(WaitKind.Together));
            }
            return due;
        }

        /// <summary>它一死亡就要爆炸：炸到的都落稳了，它才能死。不会爆炸的不用等。</summary>
        Due BlowReady(IReadOnlyList<GameEvent> events, Entity entity) => blows.TryGetValue(entity.Id, out int blow) ? ReadyBefore(events, blow) : default;

        /// <summary>攻击要扫过的格子，扫到以前，下落的都不能进来，空着的格子也一样；不然刚掉进来，爆炸才到，却打不到它。</summary>
        void BarArea(IReadOnlyList<GameEvent> events, int attack, Due start)
        {
            var e = events[attack];
            if (e.Damage != DamageKinds.Explosion) return;
            if (e.Entity.IsNone)
            {
                if (BlastOfUsed is Explosion blast) foreach (int cell in CellsIn(blast.Area, e.To, (1, 1), default)) Bar(cell, start + Spread(e.To, cell));
                return;
            }
            bool own = IsOwnBlast(events, attack);
            var source = state.Config.Pieces[KindOf(e.Entity)].Components;
            Area area;
            if (own && source.TryGet(out Explosion explosion)) area = explosion.Area;
            else if (!own && source.TryGet(out Seek seek)) area = seek.Area;
            else return;
            int center = own ? CenterOfBlast(e) : e.To;
            var traits = own ? e.Traits : events[attack - 1].Traits;   // 飞过去打的，横竖记在寻路那一条里
            foreach (int cell in CellsIn(area, e.To, own ? SizeOf(e.Entity) : (1, 1), traits)) Bar(cell, start + Spread(center, cell));
        }

        /// <summary>从 <paramref name="cell"/> 打出去，范围盖住哪几格。</summary>
        /// <param name="size">来源在那里占多大。</param>
        int[] CellsIn(Area area, int cell, (int Width, int Height) size, Traits traits)
        {
            var cells = new int[state.Board.CellCount];
            int count = area.Cells(state.Board, cell, size.Width, size.Height, traits.Axis, cells, traits.Direction);
            Array.Resize(ref cells, count);
            return cells;
        }

        /// <summary>轮到它死亡：要先演前摇的，演完才算；要射光线的彩球，射完才算。</summary>
        void PlanDeath(GameEvent e, Due at)
        {
            var look = LookOf(e.Entity);
            if (shooters.Contains(e.Entity.Id) && look.TryGetComponent(out ColorBallView _))
            {
                poised.Add(e.Entity.Id, e);
                return;
            }
            float seconds = look.SecondsBeforeDying(Fx, state.Config.Pieces[KindOf(e.Entity)]);
            bool hit = struck.Contains(e.Entity.Id);
            if (seconds > 0f) at = Plan(at, e.Entity, e.To, PieceAct.WindUp, _ => WindUp(e.Entity, hit), seconds);
            PlanVanish(e, at + seconds, look.TryGetComponent(out DeathView death) && death.Frees ? at : (Due?)null);
        }

        /// <summary>合成的，和打出去的那一下同时；被吃掉的，等吃它的那颗动身；别的都是自己走的，等这之前的都演完。</summary>
        void PlanLeaving(IReadOnlyList<GameEvent> events, int i, int end, Due attacked)
        {
            var e = events[i];
            if (merges.ContainsKey(e.Entity.Id)) { PlanVanish(e, Due.Both(ReadyOf(e), attacked)); return; }
            if (IsEaten(events, i, end)) { PlanVanish(e, Due.Both(ReadyOf(e), ReadyOf(events[i + 1].Entity))); return; }
            if (IsTurned(events, i)) { PlanTurning(events, i, end); return; }
            bool known = acted.Contains(e.Entity.Id);
            var at = PlanVanish(e, Due.Both(CausedAt(e.Entity), cellReady[e.To].As(WaitKind.Cell)));
            if (known) latest = at;
            Occupy(e.Entity, e.To, at + timing.Shrink);
        }

        /// <summary>原地变成别的。连着的几颗是同一时候的，等最慢的那颗也能变了，一起变。</summary>
        /// <param name="first">头一颗的离场是第几个事件，后面紧跟着它变成的那一颗。中间会夹着目标进度。</param>
        void PlanTurning(IReadOnlyList<GameEvent> events, int first, int end)
        {
            var turns = new List<int>();
            var start = begin;
            for (int i = first; i < end; i++)
            {
                var e = events[i];
                if (e.Kind == EventKind.GoalChanged) continue;
                if (e.Kind != EventKind.Left || planned.Contains(i) || merges.ContainsKey(e.Entity.Id) || !IsTurned(events, i)) break;
                turns.Add(i++);
                start = Due.Both(start, Due.Both(CausedAt(e.Entity).As(WaitKind.Together), cellReady[e.To].As(WaitKind.Cell)));
            }
            foreach (int i in turns)
            {
                GameEvent e = events[i], made = events[i + 1];
                var at = start;
                if (LookOf(e.Entity).TryGetComponent(out TurnView turn) && turn.Seconds > 0f)
                {
                    at = Plan(start, e.Entity, e.To, PieceAct.WindUp, _ => Turning(e.Entity), turn.Seconds) + turn.Seconds;
                    var center = CenterOf(SizeOf(e.Entity), e.To);
                    foreach (var cue in turn.Cues) if (cue.Fx != null) agenda.Add(start + cue.At, _ => Fx.Play(cue.Fx, 1f, center));
                }
                planned.Add(i);
                planned.Add(i + 1);
                at = Plan(at, made.Entity, e.To, PieceAct.Appear, _ => Turn(e, made));
                Occupy(e.Entity, e.To, at);
                Occupy(made.Entity, e.To, at);
                settled = Due.Last(settled, at);
            }
        }

        /// <summary>重新藏的一起变；同一轮跑的一起跑，跑出来的那颗先空，到了以后那一颗里才有。接着又从那里跑走的，中间不露脸。</summary>
        /// <param name="first">头一件是第几个事件，后面连着的都是同时的。</param>
        void PlanHiding(IReadOnlyList<GameEvent> events, int first, int end)
        {
            var together = new List<GameEvent>();
            var start = Uncaused;
            int next = first;
            for (int i = first; i < end && events[i].Kind == events[first].Kind && (events[i].Kind == EventKind.Hid || events[i].Value == events[first].Value); i++)
            {
                planned.Add(i);
                together.Add(events[i]);
                start = Due.Both(start, ReadyOf(events[i]).As(WaitKind.Together));
                next = i + 1;
            }
            var onward = new HashSet<int>();   // 下一轮还要从这里跑走
            for (int i = next; i < end && events[i].Kind == EventKind.Ran && events[i].Value == events[next].Value; i++) onward.Add(events[i].Entity.Id);
            foreach (var e in together)
            {
                if (e.Kind == EventKind.Hid)
                {
                    var hid = Plan(start, e.Entity, e.To, PieceAct.Hide, _ => Fill(e.Entity, e.Value == 1, PieceAct.Hide));
                    Occupy(e.Entity, e.To, hid);
                    settled = Due.Last(settled, hid);
                }
                else
                {
                    var way = SideOf(PositionOf(e.To) - PositionOf(e.From));
                    var ran = Plan(start, e.Entity, e.From, PieceAct.Run, _ => Fill(e.Entity, false, PieceAct.Run, timing.Move, way), timing.Move);
                    var hid = Plan(ran + timing.Move, e.Other, e.To, PieceAct.Hide, _ => Fill(e.Other, !onward.Contains(e.Other.Id), PieceAct.Hide, way: way));
                    Occupy(e.Entity, e.From, ran + timing.Move);
                    Occupy(e.Other, e.To, hid);
                    settled = Due.Last(settled, hid);
                }
            }
            last = Due.Last(last, settled);
        }

        /// <summary>死亡或离场。格子先占住，等它不见了，上面的才能掉过来；铺在地上的不占位置，不用等。</summary>
        /// <param name="empties">从什么时候算起，再占一会儿就空出来。不写就是从不见的时候。</param>
        Due PlanVanish(GameEvent e, Due at, Due? empties = null)
        {
            agenda.Add(at, time => Vanish(e, time));
            at = NoteVanish(e, at);
            last = Due.Last(last, at);
            bool died = e.Kind == EventKind.Died;
            float busy = Mathf.Max(FoldOf(e.Entity), RollOf(e.Entity));
            var free = (empties ?? at) + (busy > 0f ? busy : died ? LookOf(e.Entity).HoldSeconds : timing.Shrink);
            if (merges.TryGetValue(e.Entity.Id, out int target))
            {
                free = at + (died ? timing.Merge : timing.Swap);
                gathered[target] = Due.Last(gathered[target], free);
            }
            bool holdsCell = state.Config.Pieces[KindOf(e.Entity)].Layer != Layer.Ground;
            foreach (int cell in CellsOf(e.Entity, e.To))
            {
                Occupy(e.Entity, cell, at);
                if (holdsCell) holds.Hold(cell, free);
            }
            if (!timing.RoundsWaitForAll) foreach (var one in BodyOf(e.Entity)) Occupy(one, at);
            return at;
        }

        /// <summary>照 <see cref="Vanish"/> 会怎么演来记。组合时原地不动的那一个，看不出它在演什么，不记。</summary>
        Due NoteVanish(GameEvent e, Due at)
        {
            if (planning == null) return at;
            bool died = e.Kind == EventKind.Died;
            float fold = FoldOf(e.Entity), roll = spots.ContainsKey(e.Entity.Id) ? RollOf(e.Entity) : 0f;
            if (fold > 0f || roll > 0f || !merges.TryGetValue(e.Entity.Id, out int target)) return Note(at, e.Entity, e.To, died || roll > 0f && fold <= 0f ? PieceAct.Die : PieceAct.Leave, fold > 0f ? fold : roll);
            if (died) return Note(at, e.Entity, e.To, PieceAct.Merge, timing.Merge);
            return target == e.To ? at : Note(at, e.Entity, e.To, PieceAct.Swap, timing.Swap);
        }

        /// <summary>
        /// 同一批放出来的、搬动的一起动身：谁放的、动的那几颗，和要去的格子，都演完前面的事才动。
        /// 被顶替的留在原地，等新的那颗落到它身上再不见。
        /// </summary>
        /// <param name="first">这一批的头一件是第几个事件。</param>
        void PlanBatch(IReadOnlyList<GameEvent> events, int first, int end)
        {
            var batch = new List<GameEvent>();
            var sources = new HashSet<int>();   // 动身时已经演过的
            var callers = new List<(GameEvent Gone, Entity Called, int To)>();
            bool known = true;   // 都说得出起因
            bool shuffled = first > 0 && events[first - 1].Kind == EventKind.Shuffled;
            var start = shuffled ? Due.Last(settled, last).As(WaitKind.Rest) : begin;   // 洗牌动的是整个棋盘，前面的都演完才洗
            for (int i = first; i < end && events[i].Kind != EventKind.Attacked && events[i].Kind != EventKind.Flew; i++)
            {
                var e = events[i];
                if (IsReveal(e) && batch.Exists(one => one.Kind == EventKind.Died && one.Entity == e.Other))
                {
                    planned.Add(i);   // 连着壳一起被顶替的，跟着壳一起演
                    continue;
                }
                if (e.Value != events[first].Value || (e.Kind != EventKind.Released && e.Kind != EventKind.Moved && e.Kind != EventKind.Died)) continue;
                planned.Add(i);
                batch.Add(e);
                if (calls.TryGetValue(i, out var caller)) callers.Add((caller, e.Entity, e.From));
                known &= calls.ContainsKey(i) || acted.Contains((e.Kind == EventKind.Released ? e.Other : e.Entity).Id);
                if (e.Kind == EventKind.Died) start = Due.Both(start, BlowReady(events, e.Entity));
                if (e.Kind == EventKind.Released) start = Due.Both(start, CausedAt(e.Other));
                else start = Due.Both(start, (e.Kind == EventKind.Died ? ReadyOf(e.Entity) : CausedAt(e.Entity)).As(WaitKind.Together));
                if (e.Kind != EventKind.Died) start = Due.Both(start, cellReady[e.From].As(WaitKind.Cell));
                foreach (int cell in CellsOf(e.Entity, e.To)) start = Due.Both(start, cellReady[cell].As(WaitKind.Cell));
            }
            foreach (var (caller, called, cell) in callers)   // 叫它的飞到了，再等一下，才动身。几个一起飞来的，都到它还没动身时待的那一格
            {
                int kind = KindOf(caller.Entity);
                var call = prefabs[kind].GetComponent<CallView>();
                Vector3 from = CenterOf(SizeOf(caller.Entity), caller.To), to = PositionOf(cell);
                Due leave = ReadyOf(caller.Entity), arrive = leave + call.SecondsFor(from, to);
                bool moving = perches.TryGetValue(called.Id, out var perch), early = false;
                if (moving)
                {
                    var at = PositionOf(perch.Cell);
                    var there = leave + call.SecondsFor(from, at);
                    early = there <= perch.Until;
                    (to, arrive) = early ? (at, there) : (to, Due.Both(arrive, start));   // 赶不上的，等它飞到下一格
                }
                agenda.Add(leave, time => Call(caller.Entity, kind, from, to, time, arrive));
                start = Due.Both(start, arrive + call.Wait);
                if (!early) perches[called.Id] = (cell, start);
            }
            if (shuffled) agenda.Add(start, _ => Shuffling?.Invoke(timing.Shuffle));
            var landed = new List<(int Id, float At)>();   // 换位置的两颗要互相看上一次是什么时候到的，所以整批排完再记
            foreach (var e in batch)
            {
                if (e.Kind == EventKind.Died) continue;
                bool released = e.Kind == EventKind.Released;
                var (wait, moves) = released ? (0f, 0f) : shuffled ? (0f, timing.Shuffle) : MoveSecondsOf(e, batch, start);
                var source = released && !IsReveal(e) ? EmitterOf(e.Other) : null;
                var leave = start + (source != null && !IsLastLink(e.Other) ? source.Wait : wait);
                var arrival = !released || (e.From != e.To && !IsStretch(e)) ? source != null && source.SpreadSeconds > 0f ? Arrival.Spreads : Arrival.Flies : e.From == e.To ? Arrival.Grows : Arrival.Stretches;
                float seconds = !released ? moves : arrival == Arrival.Spreads ? source.SpreadSeconds : arrival == Arrival.Flies ? timing.Release : IsReveal(e) && IsSeenInside(e.Other) ? 0f : timing.Grow;
                if (source != null && source.Fx != null && sources.Add(e.Other.Id))
                {
                    var center = CenterOf(SizeOf(e.Other), HeadOf(e.Other, e.From));
                    agenda.Add(leave, _ => Fx.Play(source.Fx, 1f, center));
                }
                var origin = PositionOf(released ? HeadOf(e.Other, e.From) : e.From);
                Due landing;
                if (released) landing = Plan(leave, e.Entity, e.To, PieceAct.Release, time => Emerge(e, origin, time, seconds, arrival), seconds) + seconds;
                else
                {
                    bool wrap = !shuffled && IsWrap(e);
                    var moved = Plan(start, e.Entity, e.From, shuffled ? PieceAct.Shuffle : PieceAct.Move, time => { if (shuffled) Shuffle(e, time); else if (wrap) GoRound(e, time, seconds); else Move(e, time, wait, seconds); }, wrap ? seconds : wait + seconds);
                    landing = moved + wait + seconds;
                    foreach (int cell in CellsOf(e.Entity, e.From))
                    {
                        Occupy(e.Entity, cell, moved);
                        Bar(cell, landing);
                    }
                    landed.Add((e.Entity.Id, landing));
                }
                foreach (int cell in CellsOf(e.Entity, e.To))
                {
                    Occupy(e.Entity, cell, landing);
                    Bar(cell, landing);
                }
                settled = Due.Last(settled, landing);
                if (known) latest = landing;
            }
            foreach (var (id, at) in landed) arrived[id] = at;
            foreach (var e in batch)
            {
                if (e.Kind != EventKind.Died) continue;
                var landing = start;
                foreach (int cell in CellsOf(e.Entity, e.To)) landing = Due.Both(landing, cellReady[cell]);
                agenda.Add(landing, time => Vanish(e, time));
                landing = NoteVanish(e, landing);
                Occupy(e.Entity, e.To, landing);
                if (reveals.TryGetValue(e.Entity.Id, out var inner)) Plan(landing, inner.Entity, inner.To, PieceAct.Release, time => Emerge(inner, PositionOf(inner.From), time, 0f, Arrival.Grows));   // 露出来的同时又被顶替，只看得见它发动的效果
            }
            last = Due.Last(last, settled);
        }

        /// <summary>
        /// 这一颗搬一次：动身前先等多久，路上用多久。和它互换位置的那一颗同走同到，用慢的那一颗的。
        /// 刚到就接着走的，不用再等。
        /// </summary>
        (float Wait, float Seconds) MoveSecondsOf(GameEvent e, List<GameEvent> batch, float start)
        {
            var (wait, seconds) = Own(e);
            foreach (var other in batch)
            {
                if (other.Kind != EventKind.Moved || other.From != e.To || other.To != e.From || other.Entity == e.Entity) continue;
                var (longer, slower) = Own(other);
                (wait, seconds) = (Mathf.Max(wait, longer), Mathf.Max(seconds, slower));
            }
            return (wait, seconds);

            (float, float) Own(GameEvent one)
            {
                if (!LookOf(one.Entity).TryGetComponent(out MoveView move)) return (0f, timing.Move);
                bool still = !arrived.TryGetValue(one.Entity.Id, out float before) || start > before;
                return (still ? move.Wait : 0f, move.Seconds > 0f ? move.Seconds : timing.Move);
            }
        }

        /// <summary>连着铺上的草地一起长出来：等铺它的那次攻击、铺它的那一颗，和这几格上的都演完。</summary>
        /// <param name="first">头一格是第几个事件。中间会夹着目标进度。</param>
        void PlanGrass(IReadOnlyList<GameEvent> events, int first, int end, Due start)
        {
            var laid = new List<int>();
            for (int i = first; i < end && (events[i].Kind == EventKind.Watered || events[i].Kind == EventKind.GoalChanged); i++)
            {
                if (events[i].Kind != EventKind.Watered) continue;
                planned.Add(i);
                laid.Add(events[i].To);
                start = Due.Both(start, ReadyOf(events[i]));
            }
            var emit = EmitterOf(events[first].Entity);
            agenda.Add(start, time =>
            {
                foreach (int cell in laid) LayGrass(cell, laid, emit, time);
            });
            var seen = Note(start, Entity.None, laid[0], null, ground.LaidDelay) + ground.LaidDelay;
            agenda.Add(seen, _ => laid.ForEach(ground.Grow));
            last = Due.Last(last, seen);
        }

        /// <summary>铺草的特效。放出它的那一颗写了「铺开多久」的，外面一圈从正中铺出来：先在一半远的地方，等一下再放大着过去，正好赶上草长出来。</summary>
        void LayGrass(int cell, List<int> laid, EmitView emit, float time)
        {
            var to = PositionOf(cell);
            var fx = Fx.Play(ground.Laid, 1f, to).transform;
            if (emit == null || emit.SpreadSeconds <= 0f) return;
            var middle = Vector3.zero;
            foreach (int one in laid) middle += PositionOf(one) / laid.Count;
            if ((to - middle).magnitude < 1f) return;
            float moves = Mathf.Min(emit.SpreadSeconds, ground.LaidDelay), start = time + ground.LaidDelay - moves;
            fx.localPosition = (to + middle) / 2f;
            tweens.Move(fx, to, start, moves);
            tweens.Grow(fx, start, moves, from: 0.5f);
        }

        /// <summary>
        /// 彩球一根一根射向这次攻击的目标，射完再等一会儿，它自己才死亡。
        /// 目标死不死由后面的事件演；被转换的，射中时就换上新的，但是全部射完才能触发。
        /// </summary>
        /// <param name="attack">这次攻击是第几个事件。</param>
        /// <param name="death">彩球的死亡，攻击之前就已经发生了。</param>
        /// <returns>什么时候射完。</returns>
        Due PlanVolley(IReadOnlyList<GameEvent> events, int attack, GameEvent death, Due start)
        {
            var ball = death.Entity;
            var look = LookOf(ball).GetComponent<ColorBallView>();
            var targets = TargetsOf(events, attack);
            var order = ColorBallView.OrderOf(targets.ConvertAll(target => PositionOf(events[target].To) - PositionOf(death.To)));
            start = ReadyOf(events, targets, start);
            float seconds = look.SecondsFor(targets.Count);
            start = Plan(start, ball, death.To, PieceAct.Shoot, _ => Shoot(ball, seconds), seconds);
            var stop = start + seconds;
            for (int shot = 0; shot < order.Count; shot++)
            {
                int index = targets[order[shot]];
                var target = events[index];
                var struck = target.Entity;
                var landing = start + look.LandingOf(shot);
                Plan(start + look.StartOf(shot), ball, death.To, PieceAct.Ray, time => ShootAt(ball, target.To, time));
                if (target.Kind == EventKind.Left)   // 被转换的
                {
                    var made = events[index + 1];
                    struck = made.Entity;
                    landing = Plan(landing, made.Entity, made.To, PieceAct.Appear, _ => Turn(target, made));
                    planned.Add(index);
                    planned.Add(index + 1);
                    Occupy(struck, made.To, stop);
                }
                Plan(landing, struck, target.To, PieceAct.Struck, _ => Strike(ball, struck, stop), stop - landing);
                agenda.Add(stop, _ => pieces[struck.Id].Calm());
            }
            PlanVanish(death, stop);
            return stop;
        }

        /// <summary>同一个棋子又炸一遍：等够间隔，在原地再放一次特效。波及的格子先占住，免得空着的一炸就掉。</summary>
        /// <param name="earlier">上一遍什么时候炸的。</param>
        /// <returns>这一遍什么时候炸。</returns>
        Due PlanRepeat(GameEvent e, Due earlier)
        {
            var look = LookOf(e.Entity);
            float interval = look.TryGetComponent(out ExplosionView blast) ? blast.Interval : 0f;
            var again = Plan(earlier, e.Entity, e.To, PieceAct.Between, _ => WaitToRepeat(e.Entity), interval) + interval;
            again = Plan(again, e.Entity, e.To, PieceAct.Again, _ => Repeat(e.Entity));

            if (!state.Config.Pieces[KindOf(e.Entity)].Components.TryGet(out Explosion explosion)) return again;
            int center = CenterOfBlast(e);
            foreach (int cell in CellsIn(explosion.Area, e.To, SizeOf(e.Entity), e.Traits)) holds.Hold(cell, again + Spread(center, cell) + look.HoldSeconds);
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
            var start = ReadyOf(e.Entity);
            float seconds = 0f, apart = 0f;
            bool toLeft = flown % 2 == 0;   // 轮着往两边弯；会弯到棋盘外面的，就换另一边
            if (seek != null)
            {
                Vector3 from = CenterOf(e, e.From), to = PositionOf(e.To);
                if (!OnBoard(seek.CornerOf(from, to, toLeft)) && OnBoard(seek.CornerOf(from, to, !toLeft))) toLeft = !toLeft;
                start += seek.Delay;
                seconds = seek.SecondsFor(e.Traits.Axis, from, to, toLeft);
                apart = seek.Interval;
            }
            Due landing = default;
            if (seek != null) start = Plan(start, e.Entity, e.From, PieceAct.Fly, _ => Launch(e, seek, toLeft, landing), seconds);
            landing = Due.Both(ReadyOf(events, TargetsOf(events, flight + 1), start + seconds), ReadyBefore(events, flight + 1));
            if (flown++ > 0) landing = Due.Both(landing, (landed + apart).As(WaitKind.Together));
            GameObject shown = null;
            latest = landed = Plan(landing, e.Entity, e.To, PieceAct.Hit, _ => shown = LandHit(e, seek));
            PlanStops(events, flight + 1, landing, () => shown);
        }

        /// <summary>光束射到挡得住它的那一格就停。</summary>
        /// <param name="start">这次攻击什么时候打出去。</param>
        /// <param name="played">那时候问，放出来的是哪个特效；没有就是 null。</param>
        void PlanStops(IReadOnlyList<GameEvent> events, int attack, float start, Func<GameObject> played)
        {
            var stops = StopsOf(events, attack);
            if (stops.Count == 0) return;
            GameObject shown = null;
            agenda.Add(start, _ => shown = played());
            foreach (int cell in stops)
                agenda.Add(start + Spread(events[attack].To, cell), _ =>
                {
                    var blocked = shown == null ? null : BlastView.StopAt(shown, PositionOf(cell));
                    if (blocked != null) Fx.Play(blocked, 1f, PositionOf(cell));
                });
        }

        /// <summary>这次攻击的光束停在哪几格：挨了打，又挡得住这种范围的。</summary>
        List<int> StopsOf(IReadOnlyList<GameEvent> events, int attack)
        {
            var stops = new List<int>();
            var source = state.Config.Pieces[KindOf(events[attack].Entity)].Components;
            var shape = !IsOwnBlast(events, attack) ? source.TryGet(out Seek seek) ? seek.Area.Shape : AreaShape.Cell : source.TryGet(out Explosion explosion) ? explosion.Area.Shape : AreaShape.Cell;
            var stopped = shape == AreaShape.Line ? BlastShapes.Line : shape == AreaShape.LineCross ? BlastShapes.LineCross : 0;
            if (stopped == 0) return stops;
            foreach (int target in TargetsOf(events, attack))
                if (state.Config.Pieces[KindOf(events[target].Entity)].Components.TryGet(out BlastStop stop) && (stop.Shapes & stopped) != 0) stops.Add(events[target].To);
            return stops;
        }

        /// <summary>这个棋子什么时候能演下一件事。</summary>
        Due ReadyOf(Entity entity) => ready.TryGetValue(entity.Id, out var at) ? Due.Last(begin, at) : begin;

        /// <summary>由它引起的事最早什么时候演：等它这一轮里演过的。它这一轮什么也没有演过，或者不知道是谁引起的，见 <see cref="Uncaused"/>。</summary>
        Due CausedAt(Entity entity) => acted.Contains(entity.Id) ? ReadyOf(entity) : Due.Both(ready.TryGetValue(entity.Id, out var at) ? at : default, Uncaused);

        /// <summary>
        /// 说不出是谁引起的，例如回合结束时的，最早什么时候演。记录里起因总在前面，所以就跟着前一件；因为目标完成的，也不能比目标完成还早。
        /// 要等整个棋盘的，等前面的都打出去。
        /// </summary>
        Due Uncaused => !timing.OthersWaitForAll ? Due.Both(latest, reached) : (timing.RoundsWaitForAll ? settled : Due.Last(settled, last)).As(WaitKind.Rest);

        /// <summary>两头往中间走的，两头都走到了才算碰上；别的不用等。</summary>
        Due MetAt(Entity entity) => lines.TryGetValue(entity.Id, out var line) && line.Kind == ChainKind.BothEnds ? line.Members.Aggregate(begin, (met, member) => Due.Both(met, ReadyOf(member).As(WaitKind.Together))) : begin;

        /// <summary>这件事碰到的棋子和格子，什么时候都能演下一件事。</summary>
        Due ReadyOf(in GameEvent e) => Due.Both(ReadyOf(e.Entity), cellReady[e.To].As(WaitKind.Cell));

        /// <summary>这几件事碰到的全都能演了，而且不早于 <paramref name="earliest"/>。</summary>
        Due ReadyOf(IReadOnlyList<GameEvent> events, List<int> targets, Due earliest)
        {
            foreach (int target in targets) earliest = Due.Both(earliest, ReadyOf(events[target]).As(WaitKind.Together));
            return earliest;
        }

        /// <summary>到这个时候为止，这个棋子和这一格都有事在演。</summary>
        void Occupy(Entity entity, int cell, Due until)
        {
            Occupy(entity, until);
            cellReady[cell] = Due.Last(cellReady[cell], until);
        }

        void Occupy(Entity entity, Due until)
        {
            ready[entity.Id] = Due.Last(ReadyOf(entity), until);
            acted.Add(entity.Id);
        }

        /// <summary>和它是一体的，要一节一节、一排一排地没：同一条链条里的，一起往上卷的一片。别的一个也没有。</summary>
        IEnumerable<Entity> BodyOf(Entity entity)
        {
            if (lines.TryGetValue(entity.Id, out var line)) return line.Members;
            if (RollOf(entity) <= 0f || !spots.TryGetValue(entity.Id, out var spot)) return Enumerable.Empty<Entity>();
            return spots.Values.Where(one => one.Group == spot.Group && KindOf(one.Entity) == KindOf(entity)).Select(one => one.Entity);
        }

        /// <summary>自己的爆炸从哪一格往外波及：「向前一排」的是最前面那一格，别的是左上角那一格。</summary>
        int CenterOfBlast(in GameEvent e)
        {
            if (!state.Config.Pieces[KindOf(e.Entity)].Components.TryGet(out Explosion explosion) || !explosion.Area.NeedsDirection) return e.To;
            var (right, down) = e.Traits.Direction.Step();
            var (width, height) = SizeOf(e.Entity);
            return e.To + state.Board.Cell(right > 0 ? width - 1 : 0, down > 0 ? height - 1 : 0);
        }

        float Spread(int from, int to) => timing.Spread * Vector3.Distance(PositionOf(from), PositionOf(to));

        /// <summary>这一颗的画面；这一步里才出现、还没有上场的，就是它的预制体。</summary>
        PieceView LookOf(Entity entity) => pieces.TryGetValue(entity.Id, out var piece) ? piece : prefabs[newcomers[entity.Id].Kind];

        int KindOf(Entity entity) => pieces.TryGetValue(entity.Id, out var piece) ? kinds[piece] : newcomers[entity.Id].Kind;

        /// <summary>这一颗占几格宽、几格高。</summary>
        (int Width, int Height) SizeOf(Entity entity)
            => pieces.TryGetValue(entity.Id, out var piece) ? piece.Size : state.Config.Pieces[newcomers[entity.Id].Kind].SizeFacing(newcomers[entity.Id].Facing);

        /// <summary>这一颗左上角在 <paramref name="at"/> 时，占着哪几格。</summary>
        IEnumerable<int> CellsOf(Entity entity, int at)
        {
            var (width, height) = SizeOf(entity);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) yield return at + state.Board.Cell(x, y);
        }

        /// <summary>放出它的那一颗怎么演；没有配，或者不知道是谁放的，就是 null。</summary>
        EmitView EmitterOf(Entity source)
            => !source.IsNone && (pieces.ContainsKey(source.Id) || newcomers.ContainsKey(source.Id)) && LookOf(source).TryGetComponent(out EmitView emit) ? emit : null;

        /// <summary>直接出现在格子里。是组合出来的，告诉它是怎么换的。</summary>
        void Make(in GameEvent e)
        {
            Appear(e, CenterOf(e, e.To), made: true);
            if (mixes.Remove(e.To, out var mix)) pieces[e.Entity.Id].PlayCombined(mix.Used, mix.Across);
        }

        SeekView SeekOf(in GameEvent flight) => prefabs[flight.Piece].TryGetComponent(out SeekView seek) ? seek : null;

        /// <summary>要从上面掉下来的：原来就在的往下掉，和从补充口进来的。直接出现在格子里的不算，它没有从第几步开始走。</summary>
        static bool Falls(in GameEvent e) => e.Kind == EventKind.Fell || (e.Kind == EventKind.Spawned && e.Value > 0);

        /// <summary>彩球的攻击：有来源，又选了颜色。</summary>
        static bool IsVolley(in GameEvent e) => e.Kind == EventKind.Attacked && !e.Entity.IsNone && e.Traits.Color != Colors.None;

        /// <summary>是壳碎了，里面的露出来，不是它自己又放出了别的。</summary>
        bool IsReveal(in GameEvent e) => e.Kind == EventKind.Released && reveals.TryGetValue(e.Other.Id, out var first) && first.Entity == e.Entity;

        /// <summary>壳没碎的时候，里面那一颗也看得见。</summary>
        bool IsSeenInside(Entity shell) => state.Config.Pieces[KindOf(shell)].Components.TryGet(out Container container) && container.Matches == YesNo.Yes;

        /// <summary>蔓延：从挨着的同类长过来，不是扔过来的。</summary>
        bool IsStretch(in GameEvent e) => e.Kind == EventKind.Released && e.From != e.To && state.Config.Pieces[e.Piece].Components.TryGet(out Spread _) && KindOf(e.Other) == e.Piece;

        /// <summary>直的一条传送，尾巴上的那一颗回到头上，中间隔着整条。</summary>
        bool IsWrap(in GameEvent e) => belts.ContainsKey(e.From) && !state.Board.Adjacent(e.From, e.To);

        /// <summary>这个离场的，是被紧接着走进来的头吃掉的。</summary>
        bool IsEaten(IReadOnlyList<GameEvent> events, int i, int end)
            => i + 1 < end && events[i + 1].Kind == EventKind.Moved && events[i + 1].To == events[i].To && state.Config.Pieces[KindOf(events[i + 1].Entity)].Components.TryGet(out Chain _);

        /// <summary>离场的紧接着在同一格出现了新的，就是原地变成了它。</summary>
        static bool IsTurned(IReadOnlyList<GameEvent> events, int i)
            => i + 1 < events.Count && events[i + 1].Kind == EventKind.Spawned && !Falls(events[i + 1]) && events[i + 1].To == events[i].To;

        /// <summary>打空了的这一颗，这一下就死亡，不是留着等什么。</summary>
        static bool DiesNext(IReadOnlyList<GameEvent> events, int hit)
        {
            for (int i = hit + 1; i < events.Count && events[i].Kind != EventKind.Damaged && events[i].Kind != EventKind.Attacked && !Falls(events[i]); i++)
                if (events[i].Kind == EventKind.Died && events[i].Entity == events[hit].Entity) return true;
            return false;
        }

        /// <summary>棋子在自己那一格爆炸。紧跟在寻路后面的不算，那是飞到终点打的一下。</summary>
        static bool IsOwnBlast(IReadOnlyList<GameEvent> events, int i)
            => events[i].Kind == EventKind.Attacked && events[i].Damage == DamageKinds.Explosion && !events[i].Entity.IsNone && (i == 0 || events[i - 1].Kind != EventKind.Flew);

        /// <summary>
        /// 这次攻击直接打中的，是第几个事件：挨打的，和被转换的。只受溅射的不算；地面是跟着上面的一起挨打的，也不算。
        /// 结果中间会夹着目标进度、放出、回血这些，跳过去接着找，到下一件不是它引起的事为止。一上来就死亡的，是寻路直接消除的。
        /// </summary>
        List<int> TargetsOf(IReadOnlyList<GameEvent> events, int attack)
        {
            var targets = new List<int>();
            for (int i = attack + 1; i < events.Count && !Falls(events[i]); i++)
            {
                var e = events[i];
                if (e.Kind == EventKind.Attacked || e.Kind == EventKind.Flew || e.Kind == EventKind.Merged) break;
                if (IsConverted(events, attack, i) || (e.Kind == EventKind.Died && i == attack + 1) || (e.Kind == EventKind.Damaged && e.Damage != DamageKinds.Splash && state.Config.Pieces[KindOf(e.Entity)].Layer != Layer.Ground)) targets.Add(i);
            }
            return targets;
        }

        /// <summary>第 <paramref name="i"/> 个事件是不是被这次攻击转换掉的：彩球选了「转换为」，紧接着出现的又正好是那一种。自己变成别的不算。</summary>
        bool IsConverted(IReadOnlyList<GameEvent> events, int attack, int i)
            => events[i].Kind == EventKind.Left && IsVolley(events[attack]) && IsTurned(events, i)
                && state.Config.Pieces[KindOf(events[attack].Entity)].Components.TryGet(out ColorBall ball) && ball.Into.Index == events[i + 1].Piece;
    }
}
