using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>在底板上，每个棋子都有：还没有配图的，照占格大小画一个边框，中间写名字；有图就不显示。</summary>
    [DisallowMultipleComponent]
    public sealed class FallbackView : PieceViewPart
    {
        /// <summary>边框比格子小一点，挨着的两个才分得清。</summary>
        const float Gap = 0.08f;
        const float LargestLetter = 0.32f;
        const int LongestLine = 6;

        [SerializeField, Label("边框")] SpriteRenderer border;
        [SerializeField, Label("名字")] TextMesh title;

        PieceDef shown;

        public override void OnShow(PieceDef piece, Traits traits, int health)
        {
            shown = piece;
            Refresh();
        }

        // 换了颜色或血量，用的外观也跟着换，新的那个可能还没有配。
        public override void OnHurt(int left, FxPool fx) => Refresh();
        public override void OnHealed(int health) => Refresh();
        public override void OnRecolored(Traits traits) => Refresh();

        void Refresh()
        {
            var piece = shown;
            bool needed = !View.HasLook;
            border.gameObject.SetActive(needed);
            title.gameObject.SetActive(needed);
            if (!needed) return;

            border.size = new Vector2(View.Size.Width - Gap, View.Size.Height - Gap);

            // 名字长就写小一点，不超出边框；再长就分两行。
            int line = piece.Name.Length > LongestLine ? (piece.Name.Length + 1) / 2 : piece.Name.Length;
            title.text = line < piece.Name.Length ? piece.Name.Insert(line, "\n") : piece.Name;
            title.characterSize = Mathf.Min(LargestLetter, (View.Size.Width - 0.25f) / Mathf.Max(1, line)) * 10f / title.fontSize;
        }
    }
}
