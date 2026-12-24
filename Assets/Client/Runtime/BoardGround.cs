using System;
using System.Collections.Generic;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>格子底色上面、棋子下面的那一层：草地、出口、出生格。整个棋盘一份，放在格子的坐标里。</summary>
    public sealed class BoardGround : MonoBehaviour
    {
        /// <summary>
        /// 一格草地拆成四个角来拼，每个角只看挨着它的两边和斜对面有没有草。图的中心点已经摆好，都放在格子正中。
        /// </summary>
        [Serializable]
        struct Corner
        {
            [Tooltip("两边都没有")] public Sprite alone;
            [Tooltip("只有上面或下面有")] public Sprite vertical;
            [Tooltip("只有左边或右边有")] public Sprite horizontal;
            [Tooltip("两边和斜对面都有")] public Sprite middle;
            [Tooltip("两边有，斜对面没有")] public Sprite inner;
        }

        /// <summary>左上、右上、右下、左下。</summary>
        static readonly Vector2Int[] Sides = { new Vector2Int(-1, -1), new Vector2Int(1, -1), new Vector2Int(1, 1), new Vector2Int(-1, 1) };

        [SerializeField, Tooltip("照它的样子造每一张图")] SpriteRenderer tile;
        [SerializeField, Tooltip("左上、右上、右下、左下")] Corner[] corners = new Corner[4];
        [SerializeField, Tooltip("只有斜对面有草时，补在中间的缝：左上、右上")] Sprite[] joints = new Sprite[2];
        [SerializeField, Tooltip("出口的箭头，按朝下画")] Transform exit;
        [SerializeField, Tooltip("出生格的箭头，按从下面进来画")] Transform birth;
        [SerializeField, Tooltip("铺上草地时放的特效")] GameObject laid;
        [SerializeField, Min(0f), Tooltip("特效放了多久以后，草地才看得见（秒）")] float laidDelay = 0.4f;

        readonly List<Transform> exits = new List<Transform>(), births = new List<Transform>();
        SpriteRenderer[] tiles;   // 每一格六张：四个角，两条缝
        bool[] grown;
        Board board;

        public GameObject Laid => laid;
        public float LaidDelay => laidDelay;

        /// <summary>照局面摆一遍。换了棋盘的形状，要另外造一份。</summary>
        public void Show(GameState state)
        {
            board = state.Board;
            tiles ??= new SpriteRenderer[board.CellCount * 6];
            grown = new bool[board.CellCount];
            for (int cell = 0; cell < grown.Length; cell++) grown[cell] = board.HasWater(cell);
            for (int cell = 0; cell < grown.Length; cell++) Draw(cell);
            Mark(exit, exits, state.Config.Level.ExitCells);
            Mark(birth, births, state.Config.Level.BirthCells);
        }

        /// <summary>这一格长出草来，周围的跟着重新拼。</summary>
        public void Grow(int cell)
        {
            grown[cell] = true;
            for (int y = board.Y(cell) - 1; y <= board.Y(cell) + 1; y++)
                for (int x = board.X(cell) - 1; x <= board.X(cell) + 1; x++)
                    if (board.Inside(x, y)) Draw(board.Cell(x, y));
        }

        public bool IsGrown(int cell) => grown[cell];

        void Draw(int cell)
        {
            int x = board.X(cell), y = board.Y(cell);
            for (int i = 0; i < Sides.Length; i++)
            {
                var side = Sides[i];
                bool horizontal = IsGrown(x + side.x, y), vertical = IsGrown(x, y + side.y), across = IsGrown(x + side.x, y + side.y);
                var corner = corners[i];
                bool inner = horizontal && vertical && !across;
                Put(cell, i, !grown[cell] ? null : inner ? corner.inner : horizontal && vertical ? corner.middle : horizontal ? corner.horizontal : vertical ? corner.vertical : corner.alone, over: inner);
                if (i < joints.Length) Put(cell, Sides.Length + i, grown[cell] && across && !horizontal && !vertical ? joints[i] : null, over: true);
            }
        }

        bool IsGrown(int x, int y) => board.Inside(x, y) && grown[board.Cell(x, y)];

        /// <param name="over">这张图比一格大，盖在旁边几格上面。</param>
        void Put(int cell, int part, Sprite sprite, bool over)
        {
            ref var view = ref tiles[cell * 6 + part];
            if (view == null)
            {
                if (sprite == null) return;
                view = Instantiate(tile, transform);
                view.transform.localPosition = PositionOf(cell);
            }
            view.sprite = sprite;
            view.sortingOrder = tile.sortingOrder + (over ? 1 : 0);
            view.gameObject.SetActive(sprite != null);
        }

        /// <summary>箭头画在棋盘外面的那一边：下面没有格子就在下面，上面没有就倒过来放在上面。</summary>
        void Mark(Transform arrow, List<Transform> made, IReadOnlyList<int> cells)
        {
            while (made.Count < cells.Count) made.Add(Instantiate(arrow, transform));
            for (int i = 0; i < made.Count; i++)
            {
                made[i].gameObject.SetActive(i < cells.Count);
                if (i >= cells.Count) continue;
                int x = board.X(cells[i]), y = board.Y(cells[i]);
                bool above = IsCell(x, y + 1) && !IsCell(x, y - 1);
                made[i].localPosition = PositionOf(cells[i]);
                made[i].localScale = new Vector3(1f, above ? -1f : 1f, 1f);
            }
        }

        bool IsCell(int x, int y) => board.Inside(x, y) && board.Exists(board.Cell(x, y));

        Vector3 PositionOf(int cell) => new Vector3(board.X(cell), -board.Y(cell), 0f);
    }
}
