using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Authoring;
using Match3.Client;
using Match3.Game;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>能拿来当笔刷的一种东西：一种棋子，「随机」，或者给格子做的一种标记。</summary>
    sealed class PaletteItem
    {
        public const string RandomId = "?";

        /// <summary>null 是「随机」或者标记。</summary>
        public PieceDef Piece;
        public CellMark? Mark;
        /// <summary>棋子资产放在哪个目录，最外层是空的。</summary>
        public string Folder = "";

        /// <summary>开局时照「补充」的份数放一个。</summary>
        public bool IsRandom => Piece == null && Mark == null;
        /// <summary>棋子的编号里没有问号和井号，不会撞上。</summary>
        public string Id => Mark is CellMark mark ? "#" + mark : Piece == null ? RandomId : Piece.Id;
        public string Name => Mark is CellMark mark ? CellMarks.NameOf(mark) : Piece == null ? "随机" : Piece.Name;
        public bool Matches(string search) => Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 || Id.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>左下角的一个分组。</summary>
    sealed class PaletteGroup
    {
        public string Id, Name;
        /// <summary>按哪个数字键打开，没有就是空的。</summary>
        public string Key = "";
        /// <summary>没有的话，用里面第一个棋子的图。</summary>
        public string Glyph;
        public bool Favorites, Marks;
        public IReadOnlyList<PaletteItem> Items;
    }

    /// <summary>
    /// 笔刷怎么分组：最前面是「常用」，接着棋子资产每个最外层目录一组，再是「标记」，剩下的在「未分组」。
    /// 目录就是「棋子」窗口里的目录，所以在那里新建、挪动，这里跟着变。
    /// </summary>
    static class Palette
    {
        /// <summary>「独立笔刷」才列出来，关卡里已经有的别的棋子照样显示。</summary>
        /// <param name="assets">棋子编号对应的资产和它所在的目录。</param>
        public static List<PaletteItem> Items(IEnumerable<PieceDef> pieces, IReadOnlyDictionary<string, (PieceAsset Asset, string Folder)> assets)
        {
            var items = CellMarks.All.Select(mark => new PaletteItem { Mark = mark }).Prepend(new PaletteItem()).ToList();
            foreach (var piece in pieces)
                if (assets.TryGetValue(piece.Id, out var found) && found.Asset.IsBrush) items.Add(new PaletteItem { Piece = piece, Folder = found.Folder });
            return items;
        }

        public static List<PaletteGroup> Groups(IReadOnlyList<PaletteItem> items, IEnumerable<string> favorites)
        {
            var groups = new List<PaletteGroup>
            {
                new PaletteGroup { Id = "*", Name = "常用", Key = "1", Glyph = "★", Favorites = true, Items = favorites.Select(id => items.FirstOrDefault(item => item.Id == id)).Where(item => item != null).ToList() },
            };
            foreach (var folder in items.Where(item => item.Folder.Length > 0).GroupBy(item => item.Folder.Split('/')[0]).OrderBy(group => group.Key, StringComparer.Ordinal))
                groups.Add(new PaletteGroup { Id = folder.Key, Name = folder.Key, Key = groups.Count < 7 ? (groups.Count + 1).ToString() : "", Items = folder.ToList() });
            groups.Add(new PaletteGroup { Id = "#", Name = "标记", Key = "8", Marks = true, Items = items.Where(item => item.Mark != null).ToList() });
            groups.Add(new PaletteGroup { Id = "", Name = "未分组", Key = "9", Glyph = "?", Items = items.Where(item => item.Folder.Length == 0 && item.Mark == null).ToList() });
            return groups;
        }
    }

    /// <summary>「常用」里有哪些：置顶的在前，后面是最近用过的。</summary>
    [Serializable]
    sealed class Favorites
    {
        const int MostRecent = 6;

        [SerializeField] List<string> pinned = new List<string>();
        [SerializeField] List<string> recent = new List<string>();

        public IEnumerable<string> All => pinned.Concat(recent.Where(id => !pinned.Contains(id)).Take(MostRecent));
        public bool IsPinned(string id) => pinned.Contains(id);

        public void Pin(string id, bool pin)
        {
            pinned.Remove(id);
            if (pin) pinned.Add(id);
        }

        public void Used(string id)
        {
            recent.Remove(id);
            recent.Insert(0, id);
            if (recent.Count > MostRecent * 2) recent.RemoveAt(recent.Count - 1);
        }
    }
}
