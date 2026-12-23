using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>每种颜色一张主图、一张描边。</summary>
    [DisallowMultipleComponent, ViewOf(typeof(PieceColor))]
    public sealed class ColorView : PieceViewPart
    {
        [SerializeField, Label("图")] ByColor<Sprite> sprites;
        [SerializeField, Label("描边")] ByColor<Sprite> outlines;

        public override void OnShow(PieceDef piece, Colors color)
        {
            View.Main.sprite = sprites[color];
            if (View.Outline != null) View.Outline.sprite = outlines[color];
        }
    }
}
