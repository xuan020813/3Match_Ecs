using System;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>链条里的哪一节。</summary>
    public enum ChainPart
    {
        [Label("头")] Head = 1,
        [Label("中间")] Middle = 2,
        [Label("尾")] Tail = 3,
    }

    /// <summary>一颗棋子和旁边的怎么连着。</summary>
    public readonly struct Joined
    {
        public Joined(Directions sides, int corners, ChainPart part = 0) { Sides = sides; Corners = corners; Part = part; }
        /// <summary>哪几边挨着同一片的。在链条里的，只算前一节和后一节。</summary>
        public readonly Directions Sides;
        /// <summary>斜着的四格里，哪几格也是同一片的：从右上起顺时针，各占一位。</summary>
        public readonly int Corners;
        /// <summary>链条里的哪一节，不在链条里就是 0。</summary>
        public readonly ChainPart Part;
    }

    /// <summary>
    /// 看旁边几格来换图，挂在外观的本体里，一层挂一个。同一种、同一组挨着的连成一片；链条按先后连成一条。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class JoinedPicture : MonoBehaviour
    {
        [Tooltip("空着就不换图，只开关下面的内角和连接处")]
        [SerializeField, Label("换哪张图"), CanBeEmpty] SpriteRenderer picture;
        [Tooltip("16 张。第几张 = 上面连着加 1，下面加 2，左边加 4，右边加 8。空着的那几张就不显示")]
        [SerializeField, Label("每种连法")] Sprite[] pictures = new Sprite[0];
        [Tooltip("4 个，从右上起顺时针。两边都连着、斜着的那一格没有连时才显示")]
        [SerializeField, Label("内角")] GameObject[] corners = new GameObject[0];
        [Tooltip("4 个：上、下、左、右。那一边连着才显示")]
        [SerializeField, Label("连接处")] GameObject[] links = new GameObject[0];
        [Tooltip("4 个：上、下、左、右。那一边没有连着才显示")]
        [SerializeField, Label("边")] GameObject[] edges = new GameObject[0];

        static readonly Directions[] Sides = { Directions.Up, Directions.Down, Directions.Left, Directions.Right };
        static readonly Directions[] Beside = { Directions.Up | Directions.Right, Directions.Down | Directions.Right, Directions.Down | Directions.Left, Directions.Up | Directions.Left };

        internal void Show(in Joined joined)
        {
            if (picture != null && pictures.Length > 0)
            {
                var now = pictures[Math.Min((int)joined.Sides, pictures.Length - 1)];
                picture.sprite = now;
                picture.enabled = now != null;
            }
            for (int i = 0; i < corners.Length; i++) corners[i].SetActive((joined.Sides & Beside[i]) == Beside[i] && (joined.Corners & 1 << i) == 0);
            for (int i = 0; i < links.Length; i++) links[i].SetActive((joined.Sides & Sides[i]) != 0);
            for (int i = 0; i < edges.Length; i++) edges[i].SetActive((joined.Sides & Sides[i]) == 0);
        }
    }
}
