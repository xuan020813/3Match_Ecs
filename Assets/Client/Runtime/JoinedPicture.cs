using System;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>一条里的哪一节。</summary>
    public enum ChainPart
    {
        [Label("头")] Head = 1,
        [Label("中间")] Middle = 2,
        [Label("尾")] Tail = 3,
    }

    /// <summary>四边和四角，哪几格和自己连着。</summary>
    public readonly struct Links
    {
        public Links(Directions sides, int corners) { Sides = sides; Corners = corners; }
        public readonly Directions Sides;
        /// <summary>斜着的四格：从右上起顺时针，各占一位。</summary>
        public readonly int Corners;
    }

    /// <summary>一颗棋子和旁边的怎么连着。</summary>
    public readonly struct Joined
    {
        public Joined(Links all, Links alike = default, Vector2Int at = default, ChainPart part = 0, int count = 1, Vector3? center = null, bool bare = false, int above = 0, Vector3 crown = default)
        {
            All = all;
            Alike = alike;
            At = at;
            Part = part;
            Count = count;
            Center = center;
            Bare = bare;
            Above = above;
            Crown = crown;
        }

        /// <summary>和同一片的。链条、传送带只算前一节和后一节。</summary>
        public readonly Links All;
        /// <summary>同一片里，外观也一样的那些。例如雪面上还有雪的。</summary>
        public readonly Links Alike;
        /// <summary>在第几列、第几行，从 0 数。</summary>
        public readonly Vector2Int At;
        /// <summary>链条、传送带里的哪一节，别的是 0。</summary>
        public readonly ChainPart Part;
        /// <summary>这一片有几格。</summary>
        public readonly int Count;
        /// <summary>这一片的正中，从自己量起。只有这一片的第一格有。</summary>
        public readonly Vector3? Center;
        /// <summary>同一组里没有别的棋子和自己叠在同一格。例如靶子没了的架子。</summary>
        public readonly bool Bare;
        /// <summary>正上方连着的有几颗是同一片的。</summary>
        public readonly int Above;
        /// <summary>这一片最上面一排的正中，从自己量起。</summary>
        public readonly Vector3 Crown;
        public Directions Sides => All.Sides;
    }

    /// <summary>
    /// 看旁边几格来换图，挂在外观的本体里，一层挂一个。同一种、同一组挨着的连成一片；链条、传送带按先后连成一条。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class JoinedPicture : MonoBehaviour
    {
        [Tooltip("例如雪面上的雪，只和旁边还有雪的连")]
        [SerializeField, Label("只和外观一样的连")] bool alike;
        [Tooltip("空着就不换图，只开关下面的内角和连接处")]
        [SerializeField, Label("换哪张图"), CanBeEmpty] SpriteRenderer picture;
        [Tooltip("16 张。第几张 = 上面连着加 1，下面加 2，左边加 4，右边加 8。空着的那几张就不显示")]
        [SerializeField, Label("每种连法")] Sprite[] pictures = new Sprite[0];
        [Tooltip("不看旁边，每一格随便挑一张，同一格每次都一样。想少出现的少放几张")]
        [SerializeField, Label("随便挑一张")] Sprite[] any = new Sprite[0];
        [Tooltip("单数行的左右翻过来，免得一片全一样")]
        [SerializeField, Label("隔行翻面")] bool mirrors;
        [Tooltip("4 个，从右上起顺时针。两边都连着、斜着的那一格没有连时才显示")]
        [SerializeField, Label("内角")] GameObject[] corners = new GameObject[0];
        [Tooltip("4 个，从右上起顺时针。两边和斜着的那一格都连着时才显示")]
        [SerializeField, Label("四格之间")] GameObject[] middles = new GameObject[0];
        [Tooltip("4 个，从右上起顺时针。只有斜着的那一格是同类、两边都没有连时才显示")]
        [SerializeField, Label("斜角")] GameObject[] diagonals = new GameObject[0];
        [Tooltip("4 个：上、下、左、右。那一边连着才显示")]
        [SerializeField, Label("连接处")] GameObject[] links = new GameObject[0];
        [Tooltip("4 个：上、下、左、右。那一边没有连着才显示")]
        [SerializeField, Label("边")] GameObject[] edges = new GameObject[0];
        [Tooltip("同一组里没有别的棋子叠在这一格上时才显示，例如靶子没了以后倒在架子上的")]
        [SerializeField, Label("上面空了才显示"), CanBeEmpty] GameObject bare;

        static readonly Directions[] Sides = { Directions.Up, Directions.Down, Directions.Left, Directions.Right };
        static readonly Directions[] Beside = { Directions.Up | Directions.Right, Directions.Down | Directions.Right, Directions.Down | Directions.Left, Directions.Up | Directions.Left };

        internal void Show(in Joined joined)
        {
            var now = alike ? joined.Alike : joined.All;
            if (picture != null && pictures.Length > 0)
            {
                var sprite = pictures[Math.Min((int)now.Sides, pictures.Length - 1)];
                picture.sprite = sprite;
                picture.enabled = sprite != null;
            }
            else if (picture != null && any.Length > 0) picture.sprite = any[(joined.At.x * 7 + joined.At.y * 13 + joined.At.x * joined.At.y) % any.Length];
            if (mirrors) transform.localScale = new Vector3(joined.At.y % 2 == 0 ? 1f : -1f, 1f, 1f);
            for (int i = 0; i < 4; i++)
            {
                bool turns = (now.Sides & Beside[i]) == Beside[i], filled = (now.Corners & 1 << i) != 0, linked = (now.Sides & Sides[i]) != 0;
                Show(corners, i, turns && !filled);
                Show(middles, i, turns && filled);
                Show(diagonals, i, filled && (now.Sides & Beside[i]) == 0);
                Show(links, i, linked);
                Show(edges, i, !linked);
            }
            if (bare != null) bare.SetActive(joined.Bare);
        }

        static void Show(GameObject[] some, int i, bool on) { if (i < some.Length && some[i] != null) some[i].SetActive(on); }
    }
}
