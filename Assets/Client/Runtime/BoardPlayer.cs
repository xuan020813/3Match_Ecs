using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Match3.Client
{
    /// <summary>棋子在画面上开始做的一件事。</summary>
    public enum PieceAct
    {
        [Label("上场")] Appear,
        [Label("交换")] Swap,
        [Label("换不动")] Blocked,
        [Label("下落")] Drop,
        [Label("落地")] Land,
        /// <summary>死亡之前先演的一段。</summary>
        [Label("前摇")] WindUp,
        [Label("死亡")] Die,
        /// <summary>炸完一遍，等着炸下一遍；这时它自己已经死亡。</summary>
        [Label("间隔")] Between,
        [Label("再炸")] Again,
        [Label("离场")] Leave,
        /// <summary>滑过去和别的合成一个。</summary>
        [Label("合成")] Merge,
        /// <summary>寻路飞出去，这时它自己已经死亡。</summary>
        [Label("飞行")] Fly,
        [Label("命中")] Hit,
        /// <summary>彩球开始射，射完才死亡。</summary>
        [Label("发射")] Shoot,
        [Label("光线")] Ray,
        /// <summary>被彩球射中，亮着等。</summary>
        [Label("射中")] Struck,
        /// <summary>挨了一下，没有死。</summary>
        [Label("挨打")] Hurt,
        /// <summary>被别的放出来，飞过去，或者在原地长出来。</summary>
        [Label("放出")] Release,
        /// <summary>搬到别的格，不是玩家换的，也不是下落。</summary>
        [Label("搬动")] Move,
        [Label("回血")] Heal,
        [Label("换色")] Recolor,
        /// <summary>里面藏着的东西被拿出来了。</summary>
        [Label("拿出")] Find,
        /// <summary>回合结束时重新藏：藏了进去，或者清空了。</summary>
        [Label("重新藏")] Hide,
        /// <summary>里面的跑到挨着的那一颗里去了。</summary>
        [Label("跑走")] Run,
    }

    /// <summary>
    /// 播放棋盘。开局按局面摆一遍，之后只照事件记录播放，不自己推算结果。
    /// 一格是一个单位，(列, −行) 是格子中心，整个棋盘居中。占几格的棋子放在那几格的正中。
    /// <para>时间由外面用 <see cref="Advance"/> 往前推，所以游戏和编辑器里的预览用的是同一份。</para>
    /// <para>这个文件写每件事怎么演，什么时候演在 BoardPlayer.Plan.cs 里排，下落的在 BoardPlayer.Falls.cs。</para>
    /// </summary>
    public sealed partial class BoardPlayer
    {
        /// <summary>格子平常的两种颜色，相间着用。</summary>
        public static readonly Color CellColor = new Color(0.20f, 0.27f, 0.42f), CellColorAlternate = new Color(0.23f, 0.31f, 0.47f);

        readonly Transform root;
        readonly SpriteRenderer cellPrefab;
        readonly BoardGround groundPrefab;
        readonly Color cellColor, cellColorAlternate;
        readonly BoardTiming timing;
        readonly IReadOnlyList<PieceView> prefabs;
        readonly int preparedFx;
        readonly HashSet<int> prepared = new HashSet<int>();   // 哪几种棋子的特效已经备过
        readonly Stack<PieceView>[] spares;
        readonly Action<Transform> land;
        readonly Tweens tweens = new Tweens();
        readonly Agenda agenda = new Agenda();
        readonly Dictionary<int, PieceView> pieces = new Dictionary<int, PieceView>();   // 实体编号 → 画面
        readonly Dictionary<PieceView, int> kinds = new Dictionary<PieceView, int>();    // 画面 → 哪种棋子，包括备用的
        readonly Dictionary<int, PieceView> gone = new Dictionary<int, PieceView>();     // 已经死亡，这一轮里还要用到的实体 → 画面
        readonly Dictionary<int, Traits> cleared = new Dictionary<int, Traits>();        // 消除以后还要飞去叫别的棋子的实体 → 它当时的颜色和方向
        readonly Dictionary<int, (Axes Used, Axes Across)> mixes = new Dictionary<int, (Axes, Axes)>();   // 组合发生在哪一格 → 用掉的是横是竖，左右换还是上下换
        readonly Dictionary<int, int> inside = new Dictionary<int, int>();               // 壳 → 里面看得见的那一颗，都是实体编号
        readonly Dictionary<int, (int Health, bool Full, ColorCounts? Colors)> openings = new Dictionary<int, (int, bool, ColorCounts?)>();   // 开局就装在壳里的实体 → 几点血，里面有没有东西，每种颜色还剩几次：露出来的事件里不写
        readonly List<Flight> flights = new List<Flight>();
        GameState state;
        CellHolds holds;
        Transform cells;
        BoardGround ground;
        Vector3 home;   // 棋盘平常在哪里，抖的时候围着它
        float now;

        /// <param name="root">棋子、格子、特效都放在它下面。</param>
        /// <param name="prefabs">每种棋子的预制体，和内容里的棋子一一对应。</param>
        /// <param name="preparedFx">这一关用得到的棋子，每种特效先备几份。别的第一次用到时再建。</param>
        public BoardPlayer(Transform root, SpriteRenderer cellPrefab, BoardGround groundPrefab, Color cellColor, Color cellColorAlternate, BoardTiming timing, IReadOnlyList<PieceView> prefabs, int preparedFx)
        {
            this.root = root;
            this.cellPrefab = cellPrefab;
            this.groundPrefab = groundPrefab;
            this.cellColor = cellColor;
            this.cellColorAlternate = cellColorAlternate;
            this.timing = timing;
            this.prefabs = prefabs;
            this.preparedFx = preparedFx;
            land = Land;
            Fx = new FxPool(root);
            spares = new Stack<PieceView>[prefabs.Count];
            for (int i = 0; i < prefabs.Count; i++) spares[i] = new Stack<PieceView>();
        }

        /// <summary>有棋子开始做一件事。最后一个参数是移动或缩小要多久，没有就是 0；它自己的动画和特效这时已经开始。</summary>
        public event Action<PieceView, PieceAct, float> Acted;

        public FxPool Fx { get; }
        /// <summary>一步还没有播完。特效可以拖得更久，不算在内。</summary>
        public bool Busy { get; private set; }
        /// <summary>棋盘上的棋子，不包括已经死亡和离场的。</summary>
        public IEnumerable<PieceView> Pieces => pieces.Values;
        /// <summary>画面上看得见的，还有正在离场的，例如正在缩回去的一节。</summary>
        public IEnumerable<PieceView> Seen => kinds.Keys.Where(piece => piece.gameObject.activeSelf);

        public bool TryGetView(Entity entity, out PieceView view) => pieces.TryGetValue(entity.Id, out view);

        /// <summary>换成新的局面，正在播的全部停下。</summary>
        public void Show(GameState newState)
        {
            Busy = false;
            agenda.Clear();
            tweens.Clear();
            Fx.Stop();
            flights.Clear();
            pieces.Clear();
            inside.Clear();
            openings.Clear();
            goals.Clear();
            reveals.Clear();
            cleared.Clear();
            mixes.Clear();
            Release();
            foreach (var piece in kinds.Keys)
                if (piece.gameObject.activeSelf) Retire(piece);

            bool sameCells = state != null && SameCells(state.Board, newState.Board);
            state = newState;
            holds = new CellHolds(state.Board.CellCount);
            now = 0f;
            root.position = home = new Vector3(-(state.Board.Width - 1) / 2f, (state.Board.Height - 1) / 2f, 0f);
            if (!sameCells) BuildCells();
            ground.Show(state);
            if (preparedFx > 0 && state.Board.WaterCount > 0) Fx.Prepare(ground.Laid, 1f, preparedFx);
            if (preparedFx > 0)
                foreach (int piece in UsedIn(state.Config))
                    if (prepared.Add(piece)) prefabs[piece].PrepareFx(Fx, preparedFx);
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                if (!unit.OnBoard) { openings.Add(entity.Id, StateOf(entity)); continue; }
                Appear(entity, unit.Piece, Traits.Of(state.World, entity), StateOf(entity), CenterOf((unit.Width, unit.Height), unit.Cell), made: false);
                AppearInside(entity, CenterOf((unit.Width, unit.Height), unit.Cell));
            }
            ShowGoals();
            ShowLines();
        }

        /// <summary>这一关会出现哪几种棋子：摆的、装在里面的、补充的、匹配生成的，和由它们组合、转换、放出、变成的。</summary>
        static HashSet<int> UsedIn(GameConfig config)
        {
            var used = new HashSet<int>(config.Level.Spawns.Select(spawn => spawn.Piece));
            foreach (var placement in config.Level.Placements)
            {
                used.Add(placement.Piece);
                AddInside(placement.Openings, used);
            }
            foreach (var rule in config.Rules.Matches) if (rule.Product != MatchRule.Nothing) used.Add(rule.Product);
            for (int before = 0; before != used.Count;)   // 组合、放出来的还能再组合、再放，找到不再变多为止
            {
                before = used.Count;
                foreach (var rule in config.Rules.Combines) if (used.Contains(rule.A) && used.Contains(rule.B)) used.Add(rule.Product);
                foreach (int piece in used.ToList()) used.UnionWith(MadeBy(config.Pieces[piece].Components));
            }
            return used;
        }

        /// <summary>它能变出哪几种来。</summary>
        static IEnumerable<int> MadeBy(Blueprint piece)
        {
            var made = new List<PieceRef>();
            if (piece.TryGet(out ColorBall ball)) made.Add(ball.Into);
            if (piece.TryGet(out Becomes becomes)) made.AddRange(new[] { becomes.EachTurn.Into, becomes.GoalDone.Into, becomes.Spent.Into });
            var many = piece.TryGet(out Producer producer) ? producer.Pieces.ToList() : new List<int>();
            if (piece.TryGet(out Container container) && container.Random == YesNo.Yes) many.AddRange(container.Allowed.ToList());
            return made.Where(one => !one.IsNone).Select(one => one.Index).Concat(many);
        }

        static void AddInside(IReadOnlyList<Opening> openings, HashSet<int> used)
        {
            foreach (var opening in openings)
            {
                if (opening.Value is PieceRef inside && !inside.IsNone) used.Add(inside.Index);
                AddInside(opening.Inner, used);
            }
        }

        public void Advance(float deltaTime)
        {
            now += deltaTime;
            for (int i = flights.Count - 1; i >= 0; i--)
                if (!flights[i].Advance(deltaTime)) flights.RemoveAt(i);
            Fx.Advance(deltaTime);
            RunDue();
            root.position = home + Fx.Shaken;
        }

        /// <summary>到点的都做掉。一帧里到点好几件时，做每一件之前，东西都已经移到了那一刻该在的地方。</summary>
        void RunDue()
        {
            while (agenda.TryTake(now, out float at, out var act))
            {
                tweens.Advance(at);
                act(at);
            }
            tweens.Advance(now);
            foreach (var one in inside) Follow(pieces[one.Value], pieces[one.Key]);
            Fx.Follow();
            Join();
            if (!Busy || !agenda.Empty || now < last || tweens.Busy) return;
            Busy = false;
            CheckAgainstState();
        }

        /// <summary>壳里面看得见的那一颗，和壳一起走，一起变大变小。</summary>
        void Follow(PieceView held, PieceView shell)
        {
            held.transform.localPosition = shell.transform.localPosition;
            held.transform.localScale = prefabs[kinds[held]].transform.localScale * (shell.transform.localScale.x / prefabs[kinds[shell]].transform.localScale.x);
        }

        /// <summary>世界坐标落在哪一格；不在棋盘里就是 −1。</summary>
        public int CellAt(Vector3 world)
        {
            var local = world - home;
            int x = Mathf.RoundToInt(local.x), y = Mathf.RoundToInt(-local.y);
            return state.Board.Inside(x, y) && state.Board.Exists(state.Board.Cell(x, y)) ? state.Board.Cell(x, y) : -1;
        }

        /// <summary>播放一步。播完才能走下一步。</summary>
        public void Play(IReadOnlyList<GameEvent> events)
        {
            Busy = true;
            StartPlan(events);
            PlanStep(events);
            NoteMoved(events);
            EndPlan();
            RunDue();
        }

        /// <summary>换了没有效果：换过去再换回来。</summary>
        public void PlaySwapBack(int from, int to)
        {
            Entity one = state.Board.Top(from), other = state.Board.Top(to);
            var a = pieces[one.Id];
            var b = pieces[other.Id];
            Busy = true;
            StartPlan(null);
            var back = Due.Both(Plan(new Due(now), one, from, PieceAct.Swap, start => Swap(a, b, from, to, start), timing.Swap), Note(new Due(now), other, to, PieceAct.Swap, timing.Swap)) + timing.Swap;
            Plan(back, one, to, PieceAct.Swap, start => Swap(a, b, to, from, start), timing.Swap);
            Note(back, other, from, PieceAct.Swap, timing.Swap);
            last = back + timing.Swap;
            NoteFailed((one, from), (other, to));
            EndPlan();
            RunDue();
        }

        /// <summary>对面的棋子换不动：原地顶一下。</summary>
        public void PlayBlocked(int from, int to)
        {
            var entity = state.Board.Top(from);
            if (!pieces.TryGetValue(entity.Id, out var piece)) return;
            StartPlan(null);
            Note(new Due(now), entity, from, PieceAct.Blocked);
            NoteFailed((entity, from));
            EndPlan();
            piece.PlayBlocked(PositionOf(to) - PositionOf(from));
            Acted?.Invoke(piece, PieceAct.Blocked, 0f);
        }

        /// <summary>挨了一下，还剩 <paramref name="left"/> 点血。</summary>
        void Hurt(Entity entity, int left)
        {
            if (!pieces.TryGetValue(entity.Id, out var piece)) return;   // 这一下还没演到，它就先离场了
            piece.PlayHurt(left, Fx);
            Rejoin(entity);
            Acted?.Invoke(piece, PieceAct.Hurt, 0f);
        }

        /// <summary>回了血，现在有 <paramref name="health"/> 点。</summary>
        void Heal(Entity entity, int health)
        {
            if (!pieces.TryGetValue(entity.Id, out var piece)) return;
            piece.PlayHealed(health, Fx);
            Rejoin(entity);
            Acted?.Invoke(piece, PieceAct.Heal, 0f);
        }

        void Recolor(Entity entity, Traits traits)
        {
            if (!pieces.TryGetValue(entity.Id, out var piece)) return;
            piece.PlayRecolored(traits, Fx);
            Rejoin(entity);
            Acted?.Invoke(piece, PieceAct.Recolor, 0f);
        }

        /// <summary>挨的那一下用掉了一次颜色。</summary>
        void SpendColor(Entity entity, Colors color, int left) { if (pieces.TryGetValue(entity.Id, out var piece)) piece.PlayColorSpent(color, left); }

        /// <summary>里面藏了东西，或者空了。</summary>
        /// <param name="way">里面的往哪边跑。</param>
        void Fill(Entity entity, bool full, PieceAct act, float seconds = 0f, Directions way = Directions.None)
        {
            if (!pieces.TryGetValue(entity.Id, out var piece)) return;   // 死亡时才拿出来的
            piece.PlayFilled(full, act == PieceAct.Find ? ChangeKind.Found : act == PieceAct.Run ? ChangeKind.RanOut : full || way != Directions.None ? ChangeKind.Hid : ChangeKind.Cleared, Fx, way);
            Acted?.Invoke(piece, act, seconds);
        }

        /// <param name="hit">挨打的就是它，不是跟着别的一起死亡的。</param>
        void WindUp(Entity entity, bool hit)
        {
            var piece = pieces[entity.Id];
            piece.PlayDying(hit, Fx);
            Acted?.Invoke(piece, PieceAct.WindUp, 0f);
        }

        /// <summary>同一个棋子炸完一遍，等着炸下一遍。</summary>
        void WaitToRepeat(Entity entity)
        {
            var piece = gone[entity.Id];
            if (piece.TryGetComponent(out ExplosionView look)) look.PlayBetween(Fx);
            Acted?.Invoke(piece, PieceAct.Between, 0f);
        }

        void Repeat(Entity entity)
        {
            var piece = gone[entity.Id];
            if (piece.TryGetComponent(out ExplosionView look)) look.PlayAgain(Fx);
            Acted?.Invoke(piece, PieceAct.Again, 0f);
        }

        /// <param name="seconds">从开始射到射完。</param>
        void Shoot(Entity ball, float seconds)
        {
            pieces[ball.Id].GetComponent<ColorBallView>().PlayRun();
            Acted?.Invoke(pieces[ball.Id], PieceAct.Shoot, seconds);
        }

        void ShootAt(Entity ball, int cell, float start)
        {
            pieces[ball.Id].GetComponent<ColorBallView>().Shoot(Fx, tweens, PositionOf(cell), start);
            Acted?.Invoke(pieces[ball.Id], PieceAct.Ray, 0f);
        }

        /// <summary>射中了，亮着等到 <paramref name="until"/>。</summary>
        void Strike(Entity ball, Entity target, float until)
        {
            pieces[ball.Id].GetComponent<ColorBallView>().Strike(Fx, pieces[target.Id]);
            Acted?.Invoke(pieces[target.Id], PieceAct.Struck, until - now);
        }

        void Turning(Entity entity)
        {
            var piece = pieces[entity.Id];
            piece.PlayTurning(Fx);
            Acted?.Invoke(piece, PieceAct.WindUp, 0f);
        }

        /// <summary>原地换成另一种棋子。</summary>
        void Turn(in GameEvent left, in GameEvent spawned)
        {
            var old = pieces[left.Entity.Id];
            pieces.Remove(left.Entity.Id);
            Unsettle(left.Entity);
            Retire(old);
            LoseInside(left);
            Appear(spawned, CenterOf(spawned, spawned.To), made: true);
        }

        /// <summary>寻路的飞出去，到 <paramref name="landing"/> 正好落地。</summary>
        void Launch(in GameEvent e, SeekView seek, bool toLeft, float landing)
        {
            Vector3 from = CenterOf(e, e.From), to = PositionOf(e.To);
            if (landing > now && seek.SecondsFor(e.Traits.Axis, from, to, toLeft) > 0f)
                flights.Add(seek.Launch(Fx, e.Traits.Axis, from, to, toLeft, landing - now));
            Acted?.Invoke(gone[e.Entity.Id], PieceAct.Fly, 0f);
        }

        /// <summary>返回落地的特效，没有就是 null。</summary>
        GameObject LandHit(in GameEvent e, SeekView seek)
        {
            var shown = seek == null ? null : seek.PlayHit(Fx, e.Traits.Axis, PositionOf(e.To));
            Acted?.Invoke(gone[e.Entity.Id], PieceAct.Hit, 0f);
            return shown;
        }

        /// <summary><paramref name="a"/> 从 <paramref name="from"/> 到 <paramref name="to"/>，<paramref name="b"/> 反过来。</summary>
        void Swap(PieceView a, PieceView b, int from, int to, float start)
        {
            var direction = PositionOf(to) - PositionOf(from);
            a.PlaySwap(direction);
            b.PlaySwap(-direction);
            tweens.Move(a.transform, PositionOf(to), start, timing.Swap);
            tweens.Move(b.transform, PositionOf(from), start, timing.Swap);
            Acted?.Invoke(a, PieceAct.Swap, timing.Swap);
            Acted?.Invoke(b, PieceAct.Swap, timing.Swap);
        }

        /// <summary>放出来的怎么到自己那一格。</summary>
        enum Arrival
        {
            /// <summary>从放它的那一格沿抛物线飞过去。</summary>
            Flies,
            /// <summary>就在原地，从小变大。</summary>
            Grows,
            /// <summary>蔓延：从那一格边长大边伸过来。</summary>
            Stretches,
            /// <summary>铺开：从半路上、一半大小，放大到自己那一格。</summary>
            Spreads,
        }

        /// <summary>放出来的都盖在别的上面，到位才放下。壳里早就看得见的，提到平常那一层就行。</summary>
        /// <param name="from">从哪里放出来。</param>
        void Emerge(in GameEvent e, Vector3 from, float start, float seconds, Arrival arrival)
        {
            var to = CenterOf(e, e.To);
            if (pieces.TryGetValue(e.Entity.Id, out var seen))
            {
                seen.Lower();
                seen.transform.localPosition = to;
                AppearInside(e.Entity, to);
                Acted?.Invoke(seen, PieceAct.Release, 0f);
                return;
            }
            bool inPlace = arrival == Arrival.Grows;
            Appear(e, inPlace ? to : arrival == Arrival.Spreads ? (from + to) / 2f : from, made: inPlace);
            var piece = pieces[e.Entity.Id];
            if (seconds > 0f) piece.Raise();
            if (arrival != Arrival.Flies) { if (seconds > 0f) tweens.Grow(piece.transform, start, seconds, _ => piece.Lower(), from: arrival == Arrival.Spreads ? 0.5f : 0f); }
            else tweens.Move(piece.transform, to, start, seconds, height: timing.ReleaseHeight, done: _ =>
            {
                piece.Lower();
                Land(piece.transform);
                piece.PlayReleaseLanded(Fx);
            });
            if (arrival == Arrival.Stretches || arrival == Arrival.Spreads) tweens.Move(piece.transform, to, start, seconds);
            piece.PlayReleased(arrival == Arrival.Flies, seconds, Fx);
            Acted?.Invoke(piece, PieceAct.Release, seconds);
        }

        /// <param name="wait">先在原地演多久才走。</param>
        void Move(in GameEvent e, float start, float wait, float seconds)
        {
            var piece = pieces[e.Entity.Id];
            bool own = piece.TryGetComponent(out MoveView move);
            var entity = e.Entity;
            Settle(entity, kinds[piece], e.To);
            if (own && move.TurnsLate) frozen.Add(entity.Id);
            Join();   // 先朝向新的那一边，再动身
            piece.PlayMove(PositionOf(e.To) - PositionOf(e.From), Fx, own ? Mathf.Max(0f, move.Wait - wait) : 0f);
            Carry(e.From);
            tweens.Move(piece.transform, CenterOf(piece.Size, e.To), start + wait, seconds, _ =>
            {
                piece.PlayArrived(Fx);
                TurnRound(entity, piece, move);
            }, own ? move.Height : 0f, own && move.Steady);
            Acted?.Invoke(piece, PieceAct.Move, wait + seconds);
        }

        /// <summary>从传送的尾巴回到头上，不从中间横穿过去：一个照样往前滑一格出去，另一个同时从头的后面滑进来。</summary>
        void GoRound(in GameEvent e, float start, float seconds)
        {
            var piece = pieces[e.Entity.Id];
            int kind = kinds[piece];
            var (health, full) = piece.Look.State;
            var leaving = Take(kind, piece.Look.Traits, health, piece.transform.localPosition);
            leaving.PlayFilled(full);
            tweens.Move(leaving.transform, leaving.transform.localPosition + WayOf(e.From), start, seconds, _ => Retire(leaving));
            var to = CenterOf(piece.Size, e.To);
            piece.transform.localPosition = to - WayOf(e.To);
            Settle(e.Entity, kind, e.To);
            Carry(e.From);
            tweens.Move(piece.transform, to, start, seconds, _ => piece.PlayArrived(Fx));
            Acted?.Invoke(piece, PieceAct.Move, seconds);
        }

        /// <summary>这一格的传送往哪边送一格。</summary>
        Vector3 WayOf(int cell) => belts.TryGetValue(cell, out var belt) ? Facing.StepOf(belt.Look.Traits.Direction) : Vector3.zero;

        /// <summary>从这一格搬走了。铺着传送的，传送自己也动一下。</summary>
        void Carry(int cell)
        {
            if (belts.TryGetValue(cell, out var belt) && belt.TryGetComponent(out CarryView carry)) carry.Carry(WayOf(cell));
        }

        void Land(Transform faller)
        {
            var piece = faller.GetComponent<PieceView>();
            piece.PlayLand();
            Acted?.Invoke(piece, PieceAct.Land, 0f);
        }

        void Appear(in GameEvent spawned, Vector3 position, bool made)
        {
            Appear(spawned.Entity, spawned.Piece, spawned.Traits, StateOf(spawned), position, made);
            Settle(spawned.Entity, spawned.Piece, spawned.To);
            AppearInside(spawned.Entity, position);
        }

        /// <summary>每种颜色还剩几次；没有次数的是 null。</summary>
        public static ColorCounts? ColorsLeft(World world, Entity entity) => world.TryGet(entity, out ColorHit hit) && hit.Limited == YesNo.Yes ? hit.Counts : (ColorCounts?)null;

        /// <summary>局面里现在还有几点血，里面有没有东西，每种颜色还剩几次。</summary>
        (int Health, bool Full, ColorCounts? Colors) StateOf(Entity entity)
        {
            state.World.TryGet(entity, out Health health);
            state.World.TryGet(entity, out Hides hides);
            return (health.Current, hides.Has == YesNo.Yes, ColorsLeft(state.World, entity));
        }

        /// <summary>这一步里新来的，血都是满的，里面空着；颜色的次数是随机的，照这一步走完时剩的。开局就装在壳里的，照开局时的。</summary>
        (int Health, bool Full, ColorCounts? Colors) StateOf(in GameEvent spawned)
        {
            if (openings.TryGetValue(spawned.Entity.Id, out var opening)) return opening;
            state.Config.Pieces[spawned.Piece].Components.TryGet(out Health health);
            return (health.Max, false, state.World.IsAlive(spawned.Entity) ? ColorsLeft(state.World, spawned.Entity) : null);
        }

        /// <param name="made">直接出现在格子里，例如合成出来的。</param>
        void Appear(Entity entity, int kind, Traits traits, (int Health, bool Full, ColorCounts? Colors) now, Vector3 position, bool made)
        {
            var piece = Take(kind, traits, now.Health, position);
            piece.PlayFilled(now.Full);
            piece.PlayColorsLeft(now.Colors);
            if (made) piece.PlayMade();
            pieces.Add(entity.Id, piece);
            owners[piece] = entity;
            if (Busy) Acted?.Invoke(piece, PieceAct.Appear, 0f);   // 开局摆上去的不算
        }

        /// <summary>拿一个这种棋子的画面摆在这里，用完了要 <see cref="Retire"/>。</summary>
        PieceView Take(int kind, Traits traits, int health, Vector3 position)
        {
            var piece = spares[kind].Count > 0 ? spares[kind].Pop() : Object.Instantiate(prefabs[kind], root);
            piece.Prepare();
            piece.transform.localPosition = position;
            piece.transform.localScale = prefabs[kind].transform.localScale;
            piece.gameObject.SetActive(true);
            piece.Show(state.Config.Pieces[kind], traits, health);
            kinds[piece] = kind;
            return piece;
        }

        /// <summary>消除了的 <paramref name="gone"/> 照原来的样子跳到它叫动的那一颗身上。它自己的死亡已经演过，这是另外的一个。</summary>
        void Call(Entity gone, int kind, Vector3 from, Vector3 to, float start, float landing)
        {
            if (!cleared.Remove(gone.Id, out var traits)) return;
            state.Config.Pieces[kind].Components.TryGet(out Health health);
            var piece = Take(kind, traits, health.Max, from);
            var call = piece.GetComponent<CallView>();
            piece.Raise();
            call.Leave(Fx, landing - start);
            tweens.Move(piece.transform, to, start, landing - start, _ =>
            {
                call.Arrive(Fx);
                Retire(piece);
            }, call.Height);
        }

        /// <summary>
        /// 壳里面看得见的那一颗，跟着壳上场，画在它下面。装了什么没有事件，但是从头到尾不会换：这一步里会碎的，看露出来的那一条；不会碎的，局面里现在还装着。
        /// 都不是就画不出来，它很快要变成别的了。
        /// </summary>
        void AppearInside(Entity shell, Vector3 position)
        {
            if (!IsSeenInside(shell)) return;
            Entity held;
            if (reveals.TryGetValue(shell.Id, out var e)) Appear(held = e.Entity, e.Piece, e.Traits, StateOf(e), position, made: false);
            else
            {
                if (!state.World.IsAlive(shell) || (held = state.World.Get<Container>(shell).Held).IsNone) return;
                Appear(held, state.World.Get<Unit>(held).Piece, Traits.Of(state.World, held), StateOf(held), position, made: false);
            }
            pieces[held.Id].Tuck();
            inside.Add(shell.Id, held.Id);
        }

        /// <summary>壳没了：死亡的，里面的接着就露出来；离场的，里面的跟着没有。</summary>
        void LoseInside(in GameEvent shell)
        {
            if (!inside.Remove(shell.Entity.Id, out int held) || shell.Kind == EventKind.Died) return;
            Retire(pieces[held]);
            pieces.Remove(held);
        }

        /// <summary>
        /// 要合成的滑过去再不见；玩家互换的两个组合时，拖的那个像交换一样移到对方身上，对方不动。
        /// 其余的，不管是死亡、被吃掉还是自己离场，都放死亡特效，棋子立刻不见；没有配特效的，缩小消失。被顶替的当场收走，什么也不放，免得挡住落在它身上的新的那颗。
        /// </summary>
        void Vanish(in GameEvent e, float start)
        {
            var piece = pieces[e.Entity.Id];
            float fold = FoldOf(e.Entity), roll = RollOf(e.Entity);
            pieces.Remove(e.Entity.Id);
            if (called.Contains(e.Entity.Id) && piece.Look != null) cleared[e.Entity.Id] = piece.Look.Traits;
            LoseInside(e);
            if (fold > 0f)
            {
                Acted?.Invoke(piece, e.Kind == EventKind.Died ? PieceAct.Die : PieceAct.Leave, fold);
                Fold(e.Entity, piece, start, fold);
                return;
            }
            if (roll > 0f && spots.ContainsKey(e.Entity.Id))
            {
                Acted?.Invoke(piece, PieceAct.Die, roll);
                Roll(e.Entity, piece, start);
                return;
            }
            Unsettle(e.Entity);
            QuiverAround(kinds[piece], e.To);
            if (needed.Contains(e.Entity.Id)) gone.Add(e.Entity.Id, piece);
            bool died = e.Kind == EventKind.Died;
            if (merges.TryGetValue(e.Entity.Id, out int target))
            {
                if (!died)
                {
                    Combine(piece, e.To, target, start);
                    return;
                }
                tweens.Move(piece.transform, PositionOf(target), start, timing.Merge, done: _ => Retire(piece));
                Acted?.Invoke(piece, PieceAct.Merge, timing.Merge);
                return;
            }
            bool hidden = (died && e.Value != 0) || piece.PlayRemove(Fx);
            if (hidden) Retire(piece);
            else tweens.Shrink(piece.transform, start, timing.Shrink, _ => Retire(piece));
            Acted?.Invoke(piece, died ? PieceAct.Die : PieceAct.Leave, hidden ? 0f : timing.Shrink);
        }

        /// <summary>组合：在 <paramref name="target"/> 上的不动，另一个移过去盖在它上面。到位以后两个一起不见。</summary>
        void Combine(PieceView piece, int from, int target, float start)
        {
            mixes.TryGetValue(target, out var mix);
            if (piece.Look != null && piece.Look.Traits.Axis != Axes.None) mix.Used = piece.Look.Traits.Axis;
            if (from != target) mix.Across = state.Board.Y(from) == state.Board.Y(target) ? Axes.Horizontal : Axes.Vertical;
            mixes[target] = mix;
            if (from == target)
            {
                tweens.Move(piece.transform, PositionOf(target), start, timing.Swap, done: _ => Retire(piece));
                return;
            }
            piece.Raise();
            piece.PlaySwap(PositionOf(target) - PositionOf(from));
            tweens.Move(piece.transform, PositionOf(target), start, timing.Swap, done: _ => Retire(piece));
            Acted?.Invoke(piece, PieceAct.Swap, timing.Swap);
        }

        void Retire(PieceView piece)
        {
            piece.gameObject.SetActive(false);
            if (!gone.ContainsValue(piece)) spares[kinds[piece]].Push(piece);
        }

        /// <summary>死亡以后留着的都用完了，可以拿去当别的棋子。</summary>
        void Release()
        {
            foreach (var piece in gone.Values)
                if (!piece.gameObject.activeSelf) spares[kinds[piece]].Push(piece);
            gone.Clear();
        }

        static bool SameCells(Board a, Board b)
        {
            if (a.Width != b.Width || a.Height != b.Height) return false;
            for (int cell = 0; cell < a.CellCount; cell++) if (a.Exists(cell) != b.Exists(cell)) return false;
            return true;
        }

        void BuildCells()
        {
            if (cells != null) Object.Destroy(cells.gameObject);
            cells = new GameObject("Cells").transform;
            cells.SetParent(root, false);
            ground = Object.Instantiate(groundPrefab, cells);
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                if (!state.Board.Exists(cell)) continue;
                var view = Object.Instantiate(cellPrefab, cells);
                view.transform.localPosition = PositionOf(cell);
                view.color = (state.Board.X(cell) + state.Board.Y(cell)) % 2 == 0 ? cellColor : cellColorAlternate;
            }
        }

        bool OnBoard(Vector3 position)
            => position.x > -0.5f && position.x < state.Board.Width - 0.5f && position.y < 0.5f && position.y > 0.5f - state.Board.Height;

        Vector3 PositionOf(int cell) => new Vector3(state.Board.X(cell), -state.Board.Y(cell), 0f);

        /// <summary>占这么大、左上角在 <paramref name="cell"/> 的，它那块地方的正中。只占一格的就是那一格。</summary>
        Vector3 CenterOf((int Width, int Height) size, int cell) => PositionOf(cell) + new Vector3((size.Width - 1) / 2f, (1 - size.Height) / 2f, 0f);

        /// <summary>同上，事件里写了是哪种棋子、朝哪边的。</summary>
        Vector3 CenterOf(in GameEvent e, int cell) => CenterOf(state.Config.Pieces[e.Piece].SizeFacing(e.Traits.Direction), cell);

        /// <summary>播完以后，画面上的棋子要和局面里的完全一样。不一样说明漏播了事件。</summary>
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        void CheckAgainstState()
        {
            bool same = true;
            int count = inside.Count;
            for (int i = 0; same && i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                if (!unit.OnBoard) continue;
                count++;
                same = pieces.TryGetValue(entity.Id, out var piece) && piece.transform.localPosition == CenterOf((unit.Width, unit.Height), unit.Cell);
            }
            for (int cell = 0; same && cell < state.Board.CellCount; cell++) same = ground.IsGrown(cell) == state.Board.HasWater(cell);
            if (!same || count != pieces.Count) Debug.LogError("画面和核心的局面不一致，第 " + state.StepCount + " 步。");
        }
    }
}
