using Match3.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Match3.LevelEditor
{
    /// <summary>记号的颜色：格子标记、哪一组、红黄绿蓝紫粉。棋盘上、卡片上、列表里都用这一份。</summary>
    static class MarkLooks
    {
        /// <summary>浅底上的字和图形。</summary>
        public static readonly Color Ink = Hex(0x0d121f);

        static readonly Color[] Groups = { Hex(0x4fd1c5), Hex(0xffb870), Hex(0xb79cff), Hex(0x9be564), Hex(0xf0e46a) };

        /// <summary>描边和写字的底色。</summary>
        public static Color LineOf(CellMark mark) => mark == CellMark.Exit ? Hex(0xb8e35a) : mark == CellMark.Birth ? Hex(0xc9a7ff) : mark == CellMark.Water ? Hex(0x4cc9f0) : Hex(0xffa61a);
        /// <summary>格子的底色，补充口没有。</summary>
        public static Color CellOf(CellMark mark) => mark == CellMark.Exit ? Hex(0x5b7331) : mark == CellMark.Birth ? Hex(0x5d4c8c) : Hex(0x1c7fa3);

        /// <summary>五种轮着用，不够分的看写着的组号。</summary>
        public static Color OfGroup(int group) => Groups[(group - 1) % Groups.Length];

        /// <param name="color">只能是一种。</param>
        public static Color Of(Colors color)
        {
            switch (color)
            {
                case Colors.Red: return Hex(0xd6262f);
                case Colors.Yellow: return Hex(0xe9b800);
                case Colors.Green: return Hex(0x3f9d22);
                case Colors.Blue: return Hex(0x2f6fd0);
                case Colors.Purple: return Hex(0x8a35c4);
                default: return Hex(0xea6aa9);
            }
        }

        /// <summary>一种标记的小图。</summary>
        public static VisualElement Icon(CellMark mark, float size)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("icon-box");
            box.style.width = box.style.height = size;
            box.style.backgroundColor = LineOf(mark);
            float inside = Mathf.Round(size * 0.68f);
            box.Add(mark == CellMark.Exit ? Glyphs.Exit(inside, Ink) : mark == CellMark.Birth ? Glyphs.Plus(inside, Ink) : mark == CellMark.Water ? Glyphs.Drop(inside, Ink) : Glyphs.Down(inside, Ink));
            return box;
        }

        static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }
}
