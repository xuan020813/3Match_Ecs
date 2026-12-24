#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>选一个棋子的下拉框。棋子增减、改名以后要重新建一个。</summary>
    public sealed class PieceChooser
    {
        readonly IReadOnlyList<PieceAsset> pieces;
        readonly string[] names;

        public PieceChooser(IReadOnlyList<PieceAsset> pieces)
        {
            this.pieces = pieces;
            // 下拉框里同名的会并成一项，所以重名的带上编号。
            names = pieces.Select(piece => pieces.Count(other => other.DisplayName == piece.DisplayName) > 1 || piece.DisplayName.Length == 0
                ? piece.DisplayName + "（" + piece.name + "）" : piece.DisplayName).ToArray();
        }

        /// <param name="nothing">没有选的时候写什么。</param>
        /// <param name="label">前面的名字，没有就不留地方。</param>
        public void Draw(Rect rect, SerializedProperty property, string nothing, string label = null)
        {
            int now = IsUnset(property) ? 0 : 1 + pieces.ToList().IndexOf(property.objectReferenceValue as PieceAsset);
            var options = names.Prepend(nothing).ToList();
            if (now == 0 && !IsUnset(property)) { now = options.Count; options.Add("（已经删掉）"); }
            int next = label == null ? EditorGUI.Popup(rect, now, options.ToArray()) : EditorGUI.Popup(rect, label, now, options.ToArray());
            if (next != now) property.objectReferenceValue = next == 0 ? null : pieces[next - 1];
        }

        /// <summary>从来没有选过。选过以后又被删掉的不算。</summary>
        public static bool IsUnset(SerializedProperty piece) => piece.objectReferenceValue == null && piece.objectReferenceInstanceIDValue == 0;
    }
}
#endif
