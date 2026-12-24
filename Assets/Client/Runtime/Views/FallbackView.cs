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

        public override void OnShow(PieceDef piece, Traits traits)
        {
            bool needed = !View.HasLook;
            border.gameObject.SetActive(needed);
            title.gameObject.SetActive(needed);
            if (!needed) return;

            // 占多格的棋子，自己的位置是左上角那一格。
            var center = new Vector3((piece.Width - 1) / 2f, -(piece.Height - 1) / 2f, 0f);
            border.transform.localPosition = title.transform.localPosition = center;
            border.size = new Vector2(piece.Width - Gap, piece.Height - Gap);

            // 名字长就写小一点，不超出边框；再长就分两行。
            int line = piece.Name.Length > LongestLine ? (piece.Name.Length + 1) / 2 : piece.Name.Length;
            title.text = line < piece.Name.Length ? piece.Name.Insert(line, "\n") : piece.Name;
            title.characterSize = Mathf.Min(LargestLetter, (piece.Width - 0.25f) / Mathf.Max(1, line)) * 10f / title.fontSize;
        }
    }
}
