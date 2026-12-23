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
        [Label("死亡")] Die,
        [Label("离场")] Leave,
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
        GameState state;
        CellHolds holds;
        Transform cells;
        IEnumerator steps;
        float now;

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
            falls.Clear();
            pieces.Clear();
            foreach (var piece in kinds.Keys)
                if (piece.gameObject.activeSelf) Retire(piece);

            bool sameCells = state != null && SameCells(state.Board, newState.Board);
            state = newState;
            holds = new CellHolds(state.Board);
            now = 0f;
            root.position = new Vector3(-(state.Board.Width - 1) / 2f, (state.Board.Height - 1) / 2f, 0f);
            if (!sameCells) BuildCells();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                var unit = state.World.Get<Unit>(entity);
                state.World.TryGet(entity, out PieceColor color);
                Appear(entity, unit.Piece, color.Value, PositionOf(unit.Cell));
            }
        }

        public void Advance(float deltaTime)
        {
            now += deltaTime;
            tweens.Advance(deltaTime);
            Fx.Advance(deltaTime);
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
                        if (e.Damage != DamageKinds.Explosion) break;
                        for (float until = now + timing.Chain; now < until;) yield return null;
                        break;
                    case EventKind.Died:
                    case EventKind.Left:
                        Vanish(e);
                        break;
                    case EventKind.Spawned when !Falls(e):
                        Appear(e.Entity, e.Piece, e.Color, PositionOf(e.To));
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
            while (tweens.Busy || now < holds.Last) yield return null;
            CheckAgainstState();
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
            if (e.Kind == EventKind.Spawned) Appear(e.Entity, e.Piece, e.Color, new Vector3(to.x, -e.From, 0f));   // −1 是顶上一格，往上依次排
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

        void Appear(Entity entity, int kind, Colors color, Vector3 position)
        {
            var piece = spares[kind].Count > 0 ? spares[kind].Pop() : Object.Instantiate(prefabs[kind], root);
            piece.Prepare();
            piece.transform.localPosition = position;
            piece.transform.localScale = prefabs[kind].transform.localScale;
            piece.gameObject.SetActive(true);
            piece.Show(state.Config.Pieces[kind], color);
            pieces.Add(entity.Id, piece);
            kinds[piece] = kind;
            if (Busy) Acted?.Invoke(piece, PieceAct.Appear, 0f);   // 开局摆上去的不算
        }

        /// <summary>死亡时放特效，棋子立刻不见；没有配特效的，或只是离场的，缩小消失。</summary>
        void Vanish(in GameEvent e)
        {
            var piece = pieces[e.Entity.Id];
            pieces.Remove(e.Entity.Id);
            bool died = e.Kind == EventKind.Died;
            float free = now + (died ? piece.HoldSeconds : timing.Shrink);
            var def = state.Config.Pieces[kinds[piece]];
            for (int y = 0; y < def.Height; y++)
                for (int x = 0; x < def.Width; x++) holds.Hold(e.To + state.Board.Cell(x, y), free);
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
