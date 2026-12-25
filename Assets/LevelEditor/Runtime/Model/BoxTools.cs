using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>拿着笔刷、橡皮、销毁，框一片格子以后做什么。藏着的、锁着的层动不了。</summary>
    static class BoxTools
    {
        /// <summary>从一格拖到另一格，框住了哪些，拖出棋盘的不算。</summary>
        /// <param name="straight">按住 Shift：拉成横的或竖的一条，朝拖得远的那边。</param>
        public static RectInt Box(Vector2Int from, Vector2Int to, bool straight, LevelDraft draft)
        {
            if (straight && Mathf.Abs(to.x - from.x) >= Mathf.Abs(to.y - from.y)) to.y = from.y;
            else if (straight) to.x = from.x;
            var box = new RectInt();
            box.SetMinMax(Vector2Int.Max(Vector2Int.Min(from, to), Vector2Int.zero), Vector2Int.Min(Vector2Int.Max(from, to) + Vector2Int.one, new Vector2Int(draft.Width, draft.Height)));
            return box;
        }

        /// <summary>框里一个挨一个铺满，铺不下一整个的边不管；至少铺一个。</summary>
        /// <param name="piece">null 是开局随机放的。</param>
        public static IEnumerable<Vector2Int> Tiles(RectInt box, PieceDef piece, IReadOnlyList<Opening> settings = null)
        {
            var one = LevelDraft.AreaOf(piece, Vector2Int.zero, settings);
            for (int y = 0; y < Mathf.Max(1, box.height / one.height); y++)
                for (int x = 0; x < Mathf.Max(1, box.width / one.width); x++)
                    yield return new Vector2Int(box.x + x * one.width, box.y + y * one.height);
        }

        /// <summary>为什么不能把它摆在这里，能摆就是 null。</summary>
        public static string WhyNotPaint(LevelDraft draft, EditorLayers layers, PieceDef piece, Vector2Int at, IReadOnlyList<Opening> settings)
            => layers.WhyNot(piece) ?? draft.WhyNot(piece, at, settings) ?? draft.Under(piece, at, settings).Select(one => layers.WhyNot(one.Piece)).FirstOrDefault(why => why != null);

        /// <returns>有哪几处没有摆成，是为什么。</returns>
        public static List<string> Paint(LevelDraft draft, EditorLayers layers, PieceDef piece, IReadOnlyList<Opening> settings, RectInt box)
        {
            var failed = new List<string>();
            foreach (var at in Tiles(box, piece, settings))
            {
                string why = WhyNotPaint(draft, layers, piece, at, settings);
                if (why == null) draft.Put(piece, at, settings);
                else failed.Add(why);
            }
            return failed;
        }

        public static string WhyNotPaint(LevelDraft draft, EditorLayers layers, CellMark mark, Vector2Int at) => EditorLayers.WhyNot(layers.Marks) ?? draft.WhyNot(mark, at);

        /// <summary>给框里的格子都做上标记，上面的棋子不动。</summary>
        /// <param name="table">补充口用第几张补充表，别的标记不看。</param>
        public static List<string> Paint(LevelDraft draft, EditorLayers layers, CellMark mark, RectInt box, int table = Entrance.NoTable)
        {
            var failed = new List<string>();
            foreach (var at in box.allPositionsWithin)
            {
                string why = WhyNotPaint(draft, layers, mark, at);
                if (why == null) draft.Mark(mark, at, table);
                else failed.Add(why);
            }
            return failed;
        }

        /// <summary>橡皮在这一格会擦掉哪些：看得见的都算，有置顶的层就只算那一层的。锁着的也列出来，擦的时候再说为什么不行。</summary>
        public static List<Placed> ErasedAt(LevelDraft draft, EditorLayers layers, Vector2Int at)
            => draft.At(at).Where(one => layers.Visible(one.Piece) && layers.InFocus(one.Piece)).ToList();

        /// <summary>这一格是开局随机放的，而且橡皮擦得到。</summary>
        public static bool ErasesRandom(LevelDraft draft, EditorLayers layers, Vector2Int at)
            => draft.GroundAt(at) == Ground.Random && layers.Visible(null) && layers.InFocus(null);

        /// <summary>这一格有标记，而且橡皮擦得到。</summary>
        public static bool ErasesMarks(LevelDraft draft, EditorLayers layers, Vector2Int at)
            => layers.MarksShown && CellMarks.All.Any(mark => draft.Has(mark, at));

        public static List<string> Erase(LevelDraft draft, EditorLayers layers, RectInt box)
        {
            var failed = new List<string>();
            foreach (var at in box.allPositionsWithin)
            {
                foreach (var one in ErasedAt(draft, layers, at))
                    if (layers.Locked(one.Piece)) failed.Add(layers.WhyNot(one.Piece));
                    else draft.Remove(one);
                if (ErasesMarks(draft, layers, at))
                {
                    if (layers.Marks.Locked) failed.Add(EditorLayers.WhyNot(layers.Marks));
                    else draft.Unmark(at);
                }
                if (!ErasesRandom(draft, layers, at)) continue;
                if (layers.Locked(null)) failed.Add(layers.WhyNot(null));
                else draft.Unrandom(at);
            }
            return failed;
        }

        /// <summary>每格上面的全部去掉，再把格子反过来：有的挖成洞，洞填回来。只看「格子」这一层动不动得了。</summary>
        public static List<string> Destroy(LevelDraft draft, EditorLayers layers, RectInt box)
        {
            string why = EditorLayers.WhyNot(layers.Cells);
            if (why != null) return new List<string> { why };
            foreach (var at in box.allPositionsWithin) draft.SetHole(at, draft.GroundAt(at) != Ground.Hole);
            return new List<string>();
        }
    }
}
