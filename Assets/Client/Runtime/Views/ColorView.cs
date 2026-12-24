using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>每种颜色一张主图、一张描边。没有配的颜色用「公用」里的那张。</summary>
    [DisallowMultipleComponent, Label("颜色"), ViewOf(typeof(PieceColor))]
    public sealed class ColorView : PieceViewPart
    {
        [SerializeField, Label("图")] ByColor<Sprite> sprites;
        [SerializeField, Label("描边")] ByColor<Sprite> outlines;

        public override void OnShow(PieceDef piece, Traits traits) => View.Dress(sprites[traits.Color], outlines[traits.Color]);
    }
}
