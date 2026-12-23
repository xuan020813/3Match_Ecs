using System;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>
    /// 挂在棋子预制体上，管这个棋子长什么样。每种棋子一个预制体，放在 Resources/Pieces，名字和棋子文件相同。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PieceView : MonoBehaviour
    {
        [Serializable]
        struct ColorLook
        {
            public Colors color;
            public Sprite sprite;
        }

        [SerializeField] SpriteRenderer main;
        [Tooltip("有颜色的棋子：每种颜色一张图。没有颜色的留空，用 main 上的图")]
        [SerializeField] ColorLook[] colors = Array.Empty<ColorLook>();

        public void Show(Colors color)
        {
            foreach (var look in colors) if (look.color == color) main.sprite = look.sprite;
        }
    }
}
