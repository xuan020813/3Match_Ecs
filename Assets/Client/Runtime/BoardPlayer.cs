using System;
using System.Collections;
using System.Collections.Generic;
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
    }

    /// <summary>
    /// 播放棋盘。开局按局面摆一遍，之后只照事件记录播放，不自己推算结果。
    /// 一格是一个单位，(列, −行) 是格子中心，整个棋盘居中。
    /// <para>时间由外面用 <see cref="Advance"/> 往前推，所以游戏和编辑器里的预览用的是同一份。</para>
    /// </summary>
    public sealed class BoardPlayer
    {
        /// <summary>格子平常的两种颜色，相间着用。</summary>
        public static readonly Color CellColor = new Color(0.20f, 0.27f, 0.42f), CellColorAlternate = new Color(0.23f, 0.31f, 0.47f);

        readonly Transform root;
        readonly SpriteRenderer cellPrefab;
        readonly Color cellColor, cellColorAlternate;
        readonly BoardTiming timing;
        readonly IReadOnlyList<PieceView> prefabs;
        readonly Stack<PieceView>[] spares;
        readonly Action<Transform> land;
        readonly Tweens tweens = new Tweens();
        readonly List<(GameEvent Event, float Start)> falls = new List<(GameEvent, float)>();
        readonly Dictionary<int, PieceView> pieces = new Dictionary<int, PieceView>();   // 实体编号 → 画面
        readonly Dictionary<PieceView, int> kinds = new Dictionary<PieceView, int>();    // 画面 → 哪种棋子，包括备用的
        readonly Dictionary<int, int> merges = new Dictionary<int, int>();               // 这一步里要合成的实体 → 合到哪一格
        readonly Dictionary<int, PieceView> seekers = new Dictionary<int, PieceView>();  // 这一步里会寻路的实体 → 它死亡时的画面
        readonly Dictionary<int, float> arrivals = new Dictionary<int, float>();         // 已经飞出去的：第几个事件 → 什么时候落地
        readonly HashSet<int> shooters = new HashSet<int>();                             // 这一步里要射光线的彩球
        readonly Dictionary<int, GameEvent> poised = new Dictionary<int, GameEvent>();   // 核心里已经死亡，等着射的彩球 → 它的死亡
        readonly HashSet<int> played = new HashSet<int>();                               // 射中的时候就已经演过的：第几个事件
        readonly HashSet<int> repeats = new HashSet<int>();                              // 第几个事件，是同一个棋子又炸了一遍
        readonly Dictionary<int, PieceView> repeaters = new Dictionary<int, PieceView>();   // 要炸好几遍的，死亡以后还要用它放特效
        readonly List<Flight> flights = new List<Flight>();
        readonly List<Death> deaths = new List<Death>();   // 核心里已经死亡，画面上还没有轮到的
        GameState state;
        CellHolds holds;
        Transform cells;
        IEnumerator steps;
        int blast;           // 正在播的这次爆炸从哪一格开始，不是爆炸就是 −1
        float now, merged;   // merged：滑过去合成的，最晚什么时候到

        struct Death
        {
            public GameEvent Event;
            public float At;
            public bool WoundUp;   // 前摇已经演过，或者没有
        }

        /// <param name="root">棋子、格子、特效都放在它下面。</param>
        /// <param name="prefabs">每种棋子的预制体，和内容里的棋子一一对应。</param>
        /// <param name="preparedFx">每种死亡特效先备几份。</param>
        public BoardPlayer(Transform root, SpriteRenderer cellPrefab, Color cellColor, Color cellColorAlternate, BoardTiming timing, IReadOnlyList<PieceView> prefabs, int preparedFx)
        {
            this.root = root;
            this.cellPrefab = cellPrefab;
            this.cellColor = cellColor;
            this.cellColorAlternate = cellColorAlternate;
            this.timing = timing;
            this.prefabs = prefabs;
            land = Land;
            Fx = new FxPool(root);
            spares = new Stack<PieceView>[prefabs.Count];
            for (int i = 0; i < prefabs.Count; i++)
            {
                spares[i] = new Stack<PieceView>();
                if (preparedFx > 0) prefabs[i].PrepareFx(Fx, preparedFx);
            }
        }

        /// <summary>有棋子开始做一件事。最后一个参数是移动或缩小要多久，没有就是 0；它自己的动画和特效这时已经开始。</summary>
        public event Action<PieceView, PieceAct, float> Acted;

        public FxPool Fx { get; }
        /// <summary>一步还没有播完。特效可以拖得更久，不算在内。</summary>
        public bool Busy => steps != null;
        /// <summary>棋盘上的棋子，不包括已经死亡和离场的。</summary>
        public IEnumerable<PieceView> Pieces => pieces.Values;

        public bool TryGetView(Entity entity, out PieceView view) => pieces.TryGetValue(entity.Id, out view);

        /// <summary>换成新的局面，正在播的全部停下。</summary>
        public void Show(GameState newState)
        {
            steps = null;
            tweens.Clear();
            Fx.Stop();
            flights.Clear();
            deaths.Clear();
            falls.Clear();
            pieces.Clear();
            foreach (var piece in kinds.Keys)
                if (piece.gameObject.activeSelf) Retire(piece);

            bool sameCells = state != null && SameCells(state.Board, newState.Board);
            state = newState;
            holds = new CellHolds(state.Board);
            now = merged = 0f;
            root.position = new Vector3(-(state.Board.Width - 1) / 2f, (state.Board.Height - 1) / 2f, 0f);
            if (!sameCells) BuildCells();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                Appear(entity, unit.Piece, Traits.Of(state.World, entity), PositionOf(unit.Cell), made: false);
            }
        }

        public void Advance(float deltaTime)
        {
            now += deltaTime;
            tweens.Advance(deltaTime);
            for (int i = flights.Count - 1; i >= 0; i--)
                if (!flights[i].Advance(deltaTime)) flights.RemoveAt(i);
            Fx.Advance(deltaTime);
            StartDeaths();
            Continue();
        }

        /// <summary>世界坐标落在哪一格；不在棋盘里就是 −1。</summary>
        public int CellAt(Vector3 world)
        {
            var local = world - root.position;
            int x = Mathf.RoundToInt(local.x), y = Mathf.RoundToInt(-local.y);
            return state.Board.Inside(x, y) && state.Board.Exists(state.Board.Cell(x, y)) ? state.Board.Cell(x, y) : -1;
        }

        /// <summary>播放一步。事件记录要在播完之前保持不变，所以播完才能走下一步。</summary>
        public void Play(IReadOnlyList<GameEvent> events) => Begin(PlayEvents(events));

        /// <summary>换了没有效果：换过去再换回来。</summary>
        public void PlaySwapBack(int from, int to) => Begin(SwapBack(from, to));

        /// <summary>对面的棋子换不动：原地顶一下。</summary>
        public void PlayBlocked(int from, int to)
        {
            if (!pieces.TryGetValue(state.Board.Top(from).Id, out var piece)) return;
            piece.PlayBlocked(PositionOf(to) - PositionOf(from));
            Acted?.Invoke(piece, PieceAct.Blocked, 0f);
        }

        void Begin(IEnumerator newSteps)
        {
            steps = newSteps;
            Continue();
        }

        /// <summary>往下演，直到又要等下一帧，或者演完。</summary>
        void Continue()
        {
            if (steps != null && !steps.MoveNext()) steps = null;
        }

        IEnumerator PlayEvents(IReadOnlyList<GameEvent> events)
        {
            LookAhead(events);
            blast = -1;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (played.Contains(i)) continue;
                switch (e.Kind)
                {
                    case EventKind.Swapped:
                        Swap(pieces[e.Entity.Id], pieces[e.Other.Id], e.From, e.To);
                        while (tweens.Busy) yield return null;
                        break;
                    case EventKind.Attacked:
                        while (IsDying(e.Entity)) yield return null;
                        if (repeats.Contains(i))
                            for (var wait = Repeat(e); wait.MoveNext();) yield return null;
                        blast = e.Damage == DamageKinds.Explosion ? e.To : -1;
                        if (IsVolley(e) && poised.Remove(e.Entity.Id, out var death))
                            for (var shots = Shoot(events, i, death); shots.MoveNext();) yield return null;
                        break;
                    case EventKind.Died:
                        Die(e);
                        break;
                    case EventKind.Left:
                        Vanish(e);
                        break;
                    case EventKind.Flew:
                        while (IsDying(e.Entity)) yield return null;
                        if (!arrivals.ContainsKey(i))
                        {
                            for (float until = now + (SeekOf(e) != null ? SeekOf(e).Delay : 0f); now < until;) yield return null;
                            Launch(events, i);
                        }
                        while (now < arrivals[i]) yield return null;
                        if (SeekOf(e) != null) SeekOf(e).PlayHit(Fx, e.Traits.Axis, PositionOf(e.To));
                        Acted?.Invoke(seekers[e.Entity.Id], PieceAct.Hit, 0f);
                        break;
                    case EventKind.Spawned when !Falls(e):
                        while (now < merged) yield return null;
                        Appear(e.Entity, e.Piece, e.Traits, PositionOf(e.To), made: true);
                        break;
                    case EventKind.Fell:
                    case EventKind.Spawned:
                        holds.BeginFalls();
                        for (; i < events.Count && Falls(events[i]); i++) falls.Add((events[i], holds.StartOf(events[i])));
                        i--;
                        while (StartFalls() || tweens.Busy) yield return null;
                        break;
                }
            }
            while (tweens.Busy || deaths.Count > 0 || now < holds.Last) yield return null;
            CheckAgainstState();
        }

        /// <summary>死亡记在合成和寻路的前面，播到死亡时就要知道它后来去了哪里。</summary>
        void LookAhead(IReadOnlyList<GameEvent> events)
        {
            merges.Clear();
            seekers.Clear();
            arrivals.Clear();
            shooters.Clear();
            poised.Clear();
            played.Clear();
            repeats.Clear();
            repeaters.Clear();
            var blasted = new HashSet<int>();
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                // 紧跟在寻路后面的，是飞到终点打的那一下，不是它自己又炸了一遍。
                if (e.Kind == EventKind.Attacked && e.Damage == DamageKinds.Explosion && !e.Entity.IsNone && events[i - 1].Kind != EventKind.Flew && !blasted.Add(e.Entity.Id))
                {
                    repeats.Add(i);
                    repeaters[e.Entity.Id] = null;
                }
                if (IsVolley(e)) shooters.Add(e.Entity.Id);
                if (e.Kind == EventKind.Merged) merges.Add(e.Entity.Id, e.To);
                if (e.Kind == EventKind.Flew) seekers[e.Entity.Id] = null;
            }
        }

        /// <summary>同一个棋子又炸一遍：等够间隔，在原地再放一次特效。波及的格子先占住，免得空着的一炸就掉。</summary>
        IEnumerator Repeat(GameEvent e)
        {
            var piece = repeaters[e.Entity.Id];
            var look = piece.TryGetComponent(out ExplosionView found) ? found : null;
            float until = now + (look != null ? look.PlayBetween(Fx) : 0f);
            Acted?.Invoke(piece, PieceAct.Between, 0f);
            while (now < until) yield return null;
            if (look != null) look.PlayAgain(Fx);
            Acted?.Invoke(piece, PieceAct.Again, 0f);

            var def = state.Config.Pieces[kinds[piece]];
            if (!def.Components.TryGet(out Explosion explosion)) yield break;
            var cells = new int[state.Board.CellCount];
            int count = explosion.Area.Cells(state.Board, e.To, def.Width, def.Height, e.Traits.Axis, cells);
            for (int i = 0; i < count; i++) holds.Hold(cells[i], now + timing.Spread * Vector3.Distance(PositionOf(e.To), PositionOf(cells[i])) + piece.HoldSeconds);
        }

        /// <summary>彩球的攻击：有来源，又选了颜色。</summary>
        static bool IsVolley(in GameEvent e) => e.Kind == EventKind.Attacked && !e.Entity.IsNone && e.Traits.Color != Colors.None;

        /// <summary>
        /// 彩球一根一根射向这次攻击的目标，射完再等一会儿，它自己才死亡。
        /// 目标死不死由后面的事件演；被转换的，射中时就换上新的。
        /// </summary>
        /// <param name="attack">这次攻击是第几个事件。</param>
        /// <param name="death">彩球的死亡，攻击之前就已经发生了。</param>
        IEnumerator Shoot(IReadOnlyList<GameEvent> events, int attack, GameEvent death)
        {
            var ball = pieces[death.Entity.Id];
            var look = ball.GetComponent<ColorBallView>();
            var targets = TargetsOf(events, attack);
            var order = ColorBallView.OrderOf(targets.ConvertAll(target => PositionOf(events[target].To) - PositionOf(death.To)));
            var struck = new List<Entity>();
            float start = now, seconds = look.SecondsFor(targets.Count);
            look.PlayRun();
            Acted?.Invoke(ball, PieceAct.Shoot, seconds);
            for (int shot = 0; now < start + seconds;)
            {
                for (; shot < targets.Count && now >= start + look.StartOf(shot); shot++)
                {
                    look.Shoot(Fx, tweens, PositionOf(events[targets[order[shot]]].To));
                    Acted?.Invoke(ball, PieceAct.Ray, 0f);
                }
                for (; struck.Count < shot && now >= start + look.LandingOf(struck.Count);)
                {
                    int target = targets[order[struck.Count]];
                    var entity = events[target].Entity;
                    if (events[target].Kind == EventKind.Left)
                    {
                        entity = events[target + 1].Entity;
                        Turn(events[target], events[target + 1]);
                        played.Add(target);
                        played.Add(target + 1);
                    }
                    struck.Add(entity);
                    look.Strike(Fx, pieces[entity.Id]);
                    Acted?.Invoke(pieces[entity.Id], PieceAct.Struck, start + seconds - now);
                }
                yield return null;
            }
            foreach (var entity in struck) pieces[entity.Id].Calm();
            Vanish(death);
        }

        /// <summary>这次攻击里要射的，是第几个事件：受匹配伤害的，和被转换的。只受溅射的不射。</summary>
        static List<int> TargetsOf(IReadOnlyList<GameEvent> events, int attack)
        {
            var targets = new List<int>();
            for (int i = attack + 1; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == EventKind.Left || (e.Kind == EventKind.Damaged && e.Damage == DamageKinds.Match)) targets.Add(i);
                else if (e.Kind != EventKind.Damaged && e.Kind != EventKind.Died && (e.Kind != EventKind.Spawned || Falls(e))) break;
            }
            return targets;
        }

        /// <summary>原地换成另一种棋子。</summary>
        void Turn(in GameEvent left, in GameEvent spawned)
        {
            var old = pieces[left.Entity.Id];
            pieces.Remove(left.Entity.Id);
            Retire(old);
            Appear(spawned.Entity, spawned.Piece, spawned.Traits, PositionOf(spawned.To), made: true);
        }

        SeekView SeekOf(in GameEvent flight) => prefabs[flight.Piece].TryGetComponent(out SeekView seek) ? seek : null;

        /// <summary>
        /// 第 <paramref name="first"/> 个事件是寻路：放它出去；后面还有别的寻路，只要棋子这时已经死亡，也一起飞出去，不用一个等一个。
        /// 落地仍然照事件的先后。
        /// </summary>
        void Launch(IReadOnlyList<GameEvent> events, int first)
        {
            float last = 0f;
            for (int i = first; i < events.Count && !Falls(events[i]); i++)
            {
                var e = events[i];
                if (e.Kind != EventKind.Flew || (i > first && pieces.ContainsKey(e.Entity.Id))) continue;
                var seek = SeekOf(e);
                float seconds = 0f;
                if (seek != null)
                {
                    float atLeast = i > first ? last + seek.Interval - now : 0f;
                    Vector3 from = PositionOf(e.From), to = PositionOf(e.To);
                    bool toLeft = arrivals.Count % 2 == 0;   // 轮着往两边弯；会弯到棋盘外面的，就换另一边
                    if (!OnBoard(seek.CornerOf(from, to, toLeft)) && OnBoard(seek.CornerOf(from, to, !toLeft))) toLeft = !toLeft;
                    var flight = seek.Launch(Fx, e.Traits.Axis, from, to, toLeft, atLeast, out seconds);
                    if (flight != null) flights.Add(flight);
                    Acted?.Invoke(seekers[e.Entity.Id], PieceAct.Fly, 0f);
                }
                arrivals.Add(i, last = Mathf.Max(last, now + seconds));
            }
        }

        /// <summary>要从上面掉下来的：原来就在的往下掉，和从顶上补充的。直接出现在格子里的不算。</summary>
        static bool Falls(in GameEvent e) => e.Kind == EventKind.Fell || (e.Kind == EventKind.Spawned && e.From < 0);

        IEnumerator SwapBack(int from, int to)
        {
            var a = pieces[state.Board.Top(from).Id];
            var b = pieces[state.Board.Top(to).Id];
            Swap(a, b, from, to);
            while (tweens.Busy) yield return null;
            Swap(a, b, to, from);
            while (tweens.Busy) yield return null;
        }

        /// <summary><paramref name="a"/> 从 <paramref name="from"/> 到 <paramref name="to"/>，<paramref name="b"/> 反过来。</summary>
        void Swap(PieceView a, PieceView b, int from, int to)
        {
            var direction = PositionOf(to) - PositionOf(from);
            a.PlaySwap(direction);
            b.PlaySwap(-direction);
            tweens.Move(a.transform, PositionOf(to), timing.Swap);
            tweens.Move(b.transform, PositionOf(from), timing.Swap);
            Acted?.Invoke(a, PieceAct.Swap, timing.Swap);
            Acted?.Invoke(b, PieceAct.Swap, timing.Swap);
        }

        /// <summary>格子空出来的开始掉；还有没开始的就返回 true。</summary>
        bool StartFalls()
        {
            int waiting = 0;
            for (int i = 0; i < falls.Count; i++)
            {
                if (now < falls[i].Start) falls[waiting++] = falls[i];
                else StartFall(falls[i].Event);
            }
            falls.RemoveRange(waiting, falls.Count - waiting);
            return waiting > 0;
        }

        void StartFall(in GameEvent e)
        {
            var to = PositionOf(e.To);
            if (e.Kind == EventKind.Spawned) Appear(e.Entity, e.Piece, e.Traits, new Vector3(to.x, -e.From, 0f), made: false);   // −1 是顶上一格，往上依次排
            var piece = pieces[e.Entity.Id];
            piece.PlayDrop();
            float seconds = timing.Fall(piece.transform.localPosition.y - to.y);
            tweens.Move(piece.transform, to, seconds, speedUp: true, land);
            Acted?.Invoke(piece, PieceAct.Drop, seconds);
        }

        void Land(Transform faller)
        {
            var piece = faller.GetComponent<PieceView>();
            piece.PlayLand();
            Acted?.Invoke(piece, PieceAct.Land, 0f);
        }

        /// <param name="made">直接出现在格子里，例如合成出来的。</param>
        void Appear(Entity entity, int kind, Traits traits, Vector3 position, bool made)
        {
            var piece = spares[kind].Count > 0 ? spares[kind].Pop() : Object.Instantiate(prefabs[kind], root);
            piece.Prepare();
            piece.transform.localPosition = position;
            piece.transform.localScale = prefabs[kind].transform.localScale;
            piece.gameObject.SetActive(true);
            piece.Show(state.Config.Pieces[kind], traits);
            if (made) piece.PlayMade();
            pieces.Add(entity.Id, piece);
            kinds[piece] = kind;
            if (Busy) Acted?.Invoke(piece, PieceAct.Appear, 0f);   // 开局摆上去的不算
        }

        /// <summary>被爆炸波及的，离得越远越晚死。格子先占住，等它真的死亡了，上面的才能掉过来。</summary>
        void Die(in GameEvent e)
        {
            float at = now + (blast < 0 ? 0f : timing.Spread * Vector3.Distance(PositionOf(blast), PositionOf(e.To)));
            Hold(e, at + pieces[e.Entity.Id].HoldSeconds);
            deaths.Add(new Death { Event = e, At = at });
            StartDeaths();
        }

        bool IsDying(Entity entity) => deaths.Exists(death => death.Event.Entity == entity);

        /// <summary>轮到的开始死亡；要先演前摇的，演完再说。</summary>
        void StartDeaths()
        {
            for (int i = 0; i < deaths.Count; i++)
            {
                var death = deaths[i];
                if (now < death.At) continue;
                if (shooters.Contains(death.Event.Entity.Id) && pieces[death.Event.Entity.Id].TryGetComponent(out ColorBallView _))
                {
                    poised.Add(death.Event.Entity.Id, death.Event);
                    deaths.RemoveAt(i--);
                    continue;
                }
                if (!death.WoundUp)
                {
                    var piece = pieces[death.Event.Entity.Id];
                    float seconds = piece.PlayDying(Fx);
                    if (seconds > 0f)
                    {
                        deaths[i] = new Death { Event = death.Event, At = now + seconds, WoundUp = true };
                        Acted?.Invoke(piece, PieceAct.WindUp, 0f);
                        continue;
                    }
                }
                deaths.RemoveAt(i--);
                Vanish(death.Event);
            }
        }

        void Hold(in GameEvent e, float until)
        {
            var def = state.Config.Pieces[kinds[pieces[e.Entity.Id]]];
            for (int y = 0; y < def.Height; y++)
                for (int x = 0; x < def.Width; x++) holds.Hold(e.To + state.Board.Cell(x, y), until);
        }

        /// <summary>要合成的滑过去再不见。其余的，死亡时放特效，棋子立刻不见；没有配特效的，或只是离场的，缩小消失。</summary>
        void Vanish(in GameEvent e)
        {
            var piece = pieces[e.Entity.Id];
            if (seekers.ContainsKey(e.Entity.Id)) seekers[e.Entity.Id] = piece;
            if (repeaters.ContainsKey(e.Entity.Id)) repeaters[e.Entity.Id] = piece;
            bool died = e.Kind == EventKind.Died, merging = merges.TryGetValue(e.Entity.Id, out int target);
            float free = now + (merging ? timing.Merge : died ? piece.HoldSeconds : timing.Shrink);
            Hold(e, free);
            pieces.Remove(e.Entity.Id);
            if (merging)
            {
                merged = free;
                tweens.Move(piece.transform, PositionOf(target), timing.Merge, done: _ => Retire(piece));
                Acted?.Invoke(piece, PieceAct.Merge, timing.Merge);
                return;
            }
            bool gone = died && piece.PlayRemove(Fx);
            if (gone) Retire(piece);
            else tweens.Shrink(piece.transform, timing.Shrink, _ => Retire(piece));
            Acted?.Invoke(piece, died ? PieceAct.Die : PieceAct.Leave, gone ? 0f : timing.Shrink);
        }

        void Retire(PieceView piece)
        {
            piece.gameObject.SetActive(false);
            spares[kinds[piece]].Push(piece);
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

        /// <summary>播完以后，画面上的棋子要和局面里的完全一样。不一样说明漏播了事件。</summary>
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        void CheckAgainstState()
        {
            bool same = pieces.Count == state.World.Count;
            for (int i = 0; same && i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                same = pieces.TryGetValue(entity.Id, out var piece)
                       && piece.transform.localPosition == PositionOf(state.World.Get<Unit>(entity).Cell);
            }
            if (!same) Debug.LogError("画面和核心的局面不一致，第 " + state.StepCount + " 步。");
        }
    }
}
