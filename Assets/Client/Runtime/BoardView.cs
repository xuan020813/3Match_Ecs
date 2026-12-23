using System.Collections;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 棋盘画面。开局按局面摆一遍，之后只照事件记录播放，不自己推算结果。
    /// 一格是一个单位，(列, −行) 是格子中心，整个棋盘居中。
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        [SerializeField] SpriteRenderer cellPrefab;
        [SerializeField] Color cellColor = new Color(0.20f, 0.27f, 0.42f);
        [SerializeField] Color cellColorAlternate = new Color(0.23f, 0.31f, 0.47f);
        [SerializeField] BoardTiming timing = new BoardTiming();

        /// <summary>每种死亡特效先备几份：最小的连线是三个。</summary>
        const int PreparedFx = 3;
        static readonly System.Action<Transform> Land = piece => piece.GetComponent<PieceView>().PlayLand();

        readonly Tweens tweens = new Tweens();
        FxPool fx;
        CellHolds holds;
        readonly List<(GameEvent Event, float Start)> falls = new List<(GameEvent, float)>();
        readonly Dictionary<int, PieceView> pieces = new Dictionary<int, PieceView>();   // 实体编号 → 画面
        readonly Dictionary<PieceView, int> kinds = new Dictionary<PieceView, int>();    // 画面 → 哪种棋子
        IReadOnlyList<PieceView> prefabs;
        Stack<PieceView>[] spares;
        GameState state;
        Transform cells;

        public bool Busy { get; private set; }

        public BoardTiming Timing => timing;

        void Awake() => fx = new FxPool(transform);

        void Update()
        {
            tweens.Advance(Time.deltaTime);
            fx.Advance(Time.deltaTime);
        }

        /// <summary>换成新的一局。</summary>
        /// <param name="views">每种棋子的预制体，和内容里的棋子一一对应。</param>
        public void Show(GameState newState, IReadOnlyList<PieceView> views)
        {
            StopAllCoroutines();
            tweens.Clear();
            fx.Stop();
            Busy = false;
            foreach (var piece in kinds.Keys) Destroy(piece.gameObject);   // 包括备用的和正在消失的
            pieces.Clear();
            kinds.Clear();
            if (cells != null) Destroy(cells.gameObject);

            state = newState;
            prefabs = views;
            holds = new CellHolds(state.Board);
            falls.Clear();
            spares = new Stack<PieceView>[prefabs.Count];
            for (int i = 0; i < prefabs.Count; i++)
            {
                spares[i] = new Stack<PieceView>();
                prefabs[i].PrepareFx(fx, PreparedFx);
            }

            transform.position = new Vector3(-(state.Board.Width - 1) / 2f, (state.Board.Height - 1) / 2f, 0f);
            BuildCells();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                state.World.TryGet(entity, out PieceColor color);
                Appear(entity, unit.Piece, color.Value, PositionOf(unit.Cell));
            }
        }

        /// <summary>世界坐标落在哪一格；不在棋盘里就是 −1。</summary>
        public int CellAt(Vector3 world)
        {
            var local = world - transform.position;
            int x = Mathf.RoundToInt(local.x), y = Mathf.RoundToInt(-local.y);
            return state.Board.Inside(x, y) && state.Board.Exists(state.Board.Cell(x, y)) ? state.Board.Cell(x, y) : -1;
        }

        /// <summary>播放一步。事件记录要在播完之前保持不变，所以播完才能走下一步。</summary>
        public void Play(IReadOnlyList<GameEvent> events) => StartCoroutine(Run(PlayEvents(events)));

        /// <summary>换了没有效果：换过去再换回来。</summary>
        public void PlaySwapBack(int from, int to) => StartCoroutine(Run(SwapBack(from, to)));

        /// <summary>对面的棋子换不动：原地顶一下。</summary>
        public void PlayBlocked(int from, int to)
        {
            if (pieces.TryGetValue(state.Board.Top(from).Id, out var piece)) piece.PlayBlocked(PositionOf(to) - PositionOf(from));
        }

        IEnumerator Run(IEnumerator steps)
        {
            Busy = true;
            yield return steps;
            Busy = false;
        }

        IEnumerator PlayEvents(IReadOnlyList<GameEvent> events)
        {
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.Kind)
                {
                    case EventKind.Swapped:
                        Swap(pieces[e.Entity.Id], pieces[e.Other.Id], e.From, e.To);
                        while (tweens.Busy) yield return null;
                        break;
                    case EventKind.Attacked:
                        if (e.Damage == DamageKinds.Skill && timing.Chain > 0f) yield return new WaitForSeconds(timing.Chain);
                        break;
                    case EventKind.Died:
                    case EventKind.Left:
                        Vanish(e);
                        break;
                    case EventKind.Fell:
                    case EventKind.Spawned:
                        holds.BeginFalls();
                        for (; i < events.Count && (events[i].Kind == EventKind.Fell || events[i].Kind == EventKind.Spawned); i++) falls.Add((events[i], holds.StartOf(events[i])));
                        i--;
                        while (StartFalls() || tweens.Busy) yield return null;
                        break;
                }
            }
            while (tweens.Busy || Time.time < holds.Last) yield return null;
            CheckAgainstState();
        }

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
        }

        /// <summary>格子空出来的开始掉；还有没开始的就返回 true。</summary>
        bool StartFalls()
        {
            int waiting = 0;
            for (int i = 0; i < falls.Count; i++)
            {
                if (Time.time < falls[i].Start) falls[waiting++] = falls[i];
                else StartFall(falls[i].Event);
            }
            falls.RemoveRange(waiting, falls.Count - waiting);
            return waiting > 0;
        }

        void StartFall(in GameEvent e)
        {
            var to = PositionOf(e.To);
            if (e.Kind == EventKind.Spawned) Appear(e.Entity, e.Piece, e.Color, new Vector3(to.x, -e.From, 0f));   // −1 是顶上一格，往上依次排
            var piece = pieces[e.Entity.Id];
            piece.PlayDrop();
            tweens.Move(piece.transform, to, timing.Fall(piece.transform.localPosition.y - to.y), speedUp: true, Land);
        }

        void Appear(Entity entity, int kind, Colors color, Vector3 position)
        {
            var piece = spares[kind].Count > 0 ? spares[kind].Pop() : Instantiate(prefabs[kind], transform);
            piece.transform.localPosition = position;
            piece.transform.localScale = prefabs[kind].transform.localScale;
            piece.gameObject.SetActive(true);
            piece.Show(state.Config.Pieces[kind], color);
            pieces.Add(entity.Id, piece);
            kinds[piece] = kind;
        }

        /// <summary>死亡时放特效，棋子立刻不见；没有配特效的，或只是离场的，缩小消失。</summary>
        void Vanish(in GameEvent e)
        {
            var piece = pieces[e.Entity.Id];
            pieces.Remove(e.Entity.Id);
            bool died = e.Kind == EventKind.Died;
            float free = Time.time + (died ? piece.HoldSeconds : timing.Shrink);
            var def = state.Config.Pieces[kinds[piece]];
            for (int y = 0; y < def.Height; y++)
                for (int x = 0; x < def.Width; x++) holds.Hold(e.To + state.Board.Cell(x, y), free);
            if (died && piece.PlayRemove(fx)) Retire(piece);
            else tweens.Shrink(piece.transform, timing.Shrink, _ => Retire(piece));
        }

        void Retire(PieceView piece)
        {
            piece.gameObject.SetActive(false);
            spares[kinds[piece]].Push(piece);
        }

        void BuildCells()
        {
            cells = new GameObject("Cells").transform;
            cells.SetParent(transform, false);
            for (int cell = 0; cell < state.Board.CellCount; cell++)
            {
                if (!state.Board.Exists(cell)) continue;
                var view = Instantiate(cellPrefab, cells);
                view.transform.localPosition = PositionOf(cell);
                view.color = (state.Board.X(cell) + state.Board.Y(cell)) % 2 == 0 ? cellColor : cellColorAlternate;
            }
        }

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
