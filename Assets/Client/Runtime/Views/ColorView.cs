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
#if UNITY_EDITOR
        // 只有关卡编辑器会画没定颜色的，所以游戏里没有这一格。图也别打进包：放在名叫 Editor 的文件夹里。
        [Tooltip("关卡编辑器里，颜色留着随机的画这张；空着就随便挑一种颜色来画。图要放在名叫 Editor 的文件夹里，这样不会打进包")]
        [SerializeField, Label("随机颜色"), CanBeEmpty] Sprite random;
#endif
        [SerializeField, Label("描边")] ByColor<Sprite> outlines;

        public override void OnShow(PieceDef piece, Traits traits) => View.Dress(sprites[traits.Color], outlines[traits.Color]);

#if UNITY_EDITOR
        /// <summary>颜色还没定时画的图，没有配就是 null。</summary>
        public Sprite Random => random;

        /// <summary>上场以后，换成颜色还没定的样子，直到下次上场。</summary>
        public void ShowRandom() => View.Dress(random, null);
#endif
    }
}
