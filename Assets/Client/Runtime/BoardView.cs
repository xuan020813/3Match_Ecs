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
        [SerializeField, Min(0.01f)] float swapSeconds = 0.15f;
        [SerializeField, Min(0.01f)] float vanishSeconds = 0.15f;
        [Tooltip("连环爆炸时，前后两次之间隔多久")]
        [SerializeField, Min(0f)] float chainSeconds = 0.06f;
        [Tooltip("掉一格用多久；掉得越远，平均越快")]
        [SerializeField, Min(0.01f)] float fallSeconds = 0.13f;

        readonly Tweens tweens = new Tweens();
        readonly Dictionary<int, PieceView> pieces = new Dictionary<int, PieceView>();   // 实体编号 → 画面
        readonly Dictionary<PieceView, int> kinds = new Dictionary<PieceView, int>();    // 画面 → 哪种棋子
        PieceView[] prefabs;
        Stack<PieceView>[] spares;
        GameState state;
        Transform cells;

        public bool Busy { get; private set; }

        void Update() => tweens.Advance(Time.deltaTime);

        /// <summary>换成新的一局。</summary>
        public void Show(GameState newState)
        {
            StopAllCoroutines();
            tweens.Clear();
            Busy = false;
            foreach (var piece in pieces.Values) Destroy(piece.gameObject);
            pieces.Clear();
            kinds.Clear();
            if (cells != null) Destroy(cells.gameObject);

            state = newState;
            var defs = state.Config.Pieces;
            prefabs = new PieceView[defs.Count];
            if (spares != null) foreach (var stack in spares) foreach (var piece in stack) Destroy(piece.gameObject);
            spares = new Stack<PieceView>[defs.Count];
            for (int i = 0; i < defs.Count; i++)
            {
                spares[i] = new Stack<PieceView>();
                prefabs[i] = Resources.Load<PieceView>("Pieces/" + defs[i].Id);
                if (prefabs[i] == null) Debug.LogError("棋子 " + defs[i].Id + " 没有预制体：Resources/Pieces/" + defs[i].Id);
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
                        tweens.Move(pieces[e.Entity.Id].transform, PositionOf(e.To), swapSeconds);
                        tweens.Move(pieces[e.Other.Id].transform, PositionOf(e.From), swapSeconds);
                        while (tweens.Busy) yield return null;
                        break;
                    case EventKind.Attacked:
                        if (e.Damage == DamageKinds.Skill && chainSeconds > 0f) yield return new WaitForSeconds(chainSeconds);
                        break;
                    case EventKind.Died:
                    case EventKind.Left:
                        Vanish(e.Entity);
                        break;
                    case EventKind.Fell:
                    case EventKind.Spawned:
                        while (tweens.Busy) yield return null;   // 等前面的消失播完
                        for (; i < events.Count && (events[i].Kind == EventKind.Fell || events[i].Kind == EventKind.Spawned); i++) StartFall(events[i]);
                        i--;
                        while (tweens.Busy) yield return null;
                        break;
                }
            }
            while (tweens.Busy) yield return null;
            CheckAgainstState();
        }

        IEnumerator SwapBack(int from, int to)
        {
            var a = pieces[state.Board.Top(from).Id].transform;
            var b = pieces[state.Board.Top(to).Id].transform;
            for (int i = 0; i < 2; i++)
            {
                tweens.Move(a, PositionOf(i == 0 ? to : from), swapSeconds);
                tweens.Move(b, PositionOf(i == 0 ? from : to), swapSeconds);
                while (tweens.Busy) yield return null;
            }
        }

        void StartFall(in GameEvent e)
        {
            var to = PositionOf(e.To);
            if (e.Kind == EventKind.Spawned) Appear(e.Entity, e.Piece, e.Color, new Vector3(to.x, -e.From, 0f));   // −1 是顶上一格，往上依次排
            var target = pieces[e.Entity.Id].transform;
            tweens.Move(target, to, fallSeconds * Mathf.Sqrt(Mathf.Max(1f, target.localPosition.y - to.y)), speedUp: true);
        }

        void Appear(Entity entity, int kind, Colors color, Vector3 position)
        {
            var piece = spares[kind].Count > 0 ? spares[kind].Pop() : Instantiate(prefabs[kind], transform);
            piece.transform.localPosition = position;
            piece.transform.localScale = prefabs[kind].transform.localScale;
            piece.Show(color);
            piece.gameObject.SetActive(true);
            pieces.Add(entity.Id, piece);
            kinds[piece] = kind;
        }

        void Vanish(Entity entity)
        {
            var piece = pieces[entity.Id];
            pieces.Remove(entity.Id);
            tweens.Shrink(piece.transform, vanishSeconds, _ =>
            {
                piece.gameObject.SetActive(false);
                spares[kinds[piece]].Push(piece);
            });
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
