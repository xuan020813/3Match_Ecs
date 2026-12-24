using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Match3.Authoring.Editor
{
    /// <summary>
    /// 棋子的缩略图。用预览的棋盘只摆这一个棋子，画一张存下来，所以和右边棋盘上看到的一样，没有配图的也一样。
    /// 改了数据或预制体就重画，画好之前先用旧的。
    /// </summary>
    sealed class PiecePictures : IDisposable
    {
        const int Stale = -1;
        /// <summary>按两倍大小画，缩小显示时边缘才平滑。</summary>
        const float Detail = 2f;

        readonly Dictionary<PieceAsset, (int Version, Texture2D Picture)> made = new Dictionary<PieceAsset, (int, Texture2D)>();
        PieceAsset wanted;
        int wantedPixels;

        /// <summary>还没有画好就先空着，记下来等 <see cref="MakeNext"/>。</summary>
        public void Draw(Rect rect, PieceAsset piece)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool has = made.TryGetValue(piece, out var last) && last.Picture != null;
            if (has) GUI.DrawTexture(rect, last.Picture);
            else EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.18f));
            if (wanted != null || piece.HasBrokenCards || has && last.Version == VersionOf(piece)) return;
            wanted = piece;
            wantedPixels = Mathf.CeilToInt(rect.width * EditorGUIUtility.pixelsPerPoint * Detail);
        }

        /// <summary>画一张缺的，返回有没有画。一次只画一张，棋子多时窗口也不会卡住。</summary>
        public bool MakeNext()
        {
            if (wanted == null || Event.current.type != EventType.Repaint) return false;
            var piece = wanted;
            wanted = null;
            var picture = PreviewStage.PictureOf(piece, wantedPixels);
            if (made.TryGetValue(piece, out var last)) Object.DestroyImmediate(last.Picture);
            made[piece] = (VersionOf(piece), picture);
            return true;
        }

        /// <summary>工程里有东西变了：全部重画，不在 <paramref name="pieces"/> 里的扔掉。</summary>
        public void Refresh(ICollection<PieceAsset> pieces)
        {
            wanted = null;
            foreach (var piece in made.Keys.ToList())
            {
                if (pieces.Contains(piece)) { made[piece] = (Stale, made[piece].Picture); continue; }
                Object.DestroyImmediate(made[piece].Picture);
                made.Remove(piece);
            }
        }

        public void Dispose() => Refresh(Array.Empty<PieceAsset>());

        /// <summary>数据、预制体和外观一共改过几次。</summary>
        public static int VersionOf(PieceAsset piece)
            => EditorUtility.GetDirtyCount(piece) + PiecePrefab.FilesOf(piece.Prefab).Sum(file =>
                EditorUtility.GetDirtyCount(file) + file.GetComponentsInChildren<Component>(true).Where(component => component != null).Sum(EditorUtility.GetDirtyCount));
    }
}
