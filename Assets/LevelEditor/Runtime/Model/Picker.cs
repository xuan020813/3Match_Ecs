using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>空手点选：点一格选中最上面的，再点同一格就往下一个，到底了再从头来。藏着的点不到，置顶的那一层优先。</summary>
    sealed class Picker
    {
        int index;

        /// <summary>点选的是哪一格，null 是没有点选。</summary>
        public Vector2Int? Cell { get; private set; }

        public void Click(LevelDraft draft, EditorLayers layers, Vector2Int at)
        {
            index = Cell == at ? index + 1 : 0;
            Cell = at;
            int count = In(draft, layers).Count;
            index = count == 0 ? 0 : index % count;
        }

        public void Clear() => Cell = null;

        /// <summary>现在点选着什么。这一格什么都没有就返回 false。</summary>
        /// <param name="piece">null 是开局随机放的。</param>
        public bool TryGet(LevelDraft draft, EditorLayers layers, out Placed piece)
        {
            piece = null;
            var all = In(draft, layers);
            if (index >= all.Count) return false;
            piece = all[index];
            return true;
        }

        List<Placed> In(LevelDraft draft, EditorLayers layers)
        {
            if (!(Cell is Vector2Int at) || !draft.Inside(at)) return new List<Placed>();
            var all = draft.At(at);
            if (draft.GroundAt(at) == Ground.Random)   // 随机的在棋子层，下面还可以有地面
            {
                int below = all.FindIndex(one => one.Piece.Layer < Layer.Main);
                all.Insert(below < 0 ? all.Count : below, null);
            }
            return all.Where(one => layers.Visible(one?.Piece)).OrderBy(one => layers.InFocus(one?.Piece) ? 0 : 1).ToList();
        }
    }
}
