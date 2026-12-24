using System;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>「颜色」：每个选项用自己的颜色显示，下面是能不能匹配、会不会被换掉。</summary>
    [Serializable]
    public sealed class PieceColorCard : ComponentCard<PieceColor>
    {
#if UNITY_EDITOR
        public override void DrawInspector(CardGui gui)
        {
            gui.Toggles(nameof(PieceColor.Options), Tint);
            gui.Check(nameof(PieceColor.Matchable));
            gui.Check(nameof(PieceColor.Irreplaceable));
        }

        static Color Tint(int option)
        {
            switch ((Colors)option)
            {
                case Colors.Red: return new Color(1.00f, 0.45f, 0.45f);
                case Colors.Yellow: return new Color(1.00f, 0.90f, 0.35f);
                case Colors.Green: return new Color(0.50f, 0.90f, 0.50f);
                case Colors.Blue: return new Color(0.45f, 0.70f, 1.00f);
                case Colors.Purple: return new Color(0.80f, 0.55f, 1.00f);
                case Colors.Pink: return new Color(1.00f, 0.65f, 0.85f);
                default: return Color.white;
            }
        }
#endif
    }
}
