using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>补什么、从哪几格补进来：颜色的份数、补充口、补充表。</summary>
    sealed partial class LevelDraft
    {
        /// <summary>新的表照这个先后起名，和从 Legacy 转过来的一样。</summary>
        const string Letters = "123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

        /// <summary>抽颜色时各占多少份，一种都没有写就是一样多。</summary>
        public ColorCounts ColorShares;
        /// <summary>哪几格是补充口，用哪张表（<see cref="Tables"/> 里第几张）。null 是没有自己指定，照 <see cref="UsualEntrances"/>。</summary>
        public Dictionary<Vector2Int, int> Entrances;
        /// <summary>补充口用的表，照字符排，读关卡时也这样排。棋子写的是在全部棋子里排第几个。</summary>
        public List<RefillTable> Tables = new List<RefillTable>();

        // ---- 颜色的份数 ----

        /// <summary>改一种的份数。原来都一样多的话，别的算一份。</summary>
        public void SetShare(Colors color, int share)
        {
            foreach (var one in AllColors.Select(one => (Colors)one.Value)) if ((Colors & one) != 0 && ColorShares[one] == 0) ColorShares[one] = 1;
            ColorShares[color] = share;
        }

        /// <summary>开放的颜色改了，份数跟着改：去掉的不留，新加的和现有里最多的一样多。剩下的都一样多，就等于没有写。</summary>
        void TidyShares()
        {
            var open = AllColors.Select(color => (Colors)color.Value).Where(color => (Colors & color) != 0).ToList();
            int most = open.Select(color => ColorShares[color]).DefaultIfEmpty().Max();
            var shares = new ColorCounts();
            foreach (var color in open) shares[color] = ColorShares[color] > 0 ? ColorShares[color] : most;
            ColorShares = open.Select(color => shares[color]).Distinct().Count() > 1 ? shares : default;
        }

        // ---- 补充口 ----

        /// <summary>没有自己指定时的补充口：每一列最上面那一格。</summary>
        public IEnumerable<Vector2Int> UsualEntrances
            => Enumerable.Range(0, Width).SelectMany(x => Enumerable.Range(0, Height).Select(y => new Vector2Int(x, y)).Where(at => GroundAt(at) != Ground.Hole).Take(1));

        /// <summary>改成自己指定。先照平常的那几格，所以再改之前，补起来和原来一样。</summary>
        public void ChooseEntrances() => Entrances ??= UsualEntrances.ToDictionary(at => at, _ => Entrance.NoTable);

        /// <summary>改回每一列最上面那一格。这样用不到补充表，留着的话关卡读不进，所以一起去掉。</summary>
        public void UseUsualEntrances()
        {
            Entrances = null;
            Tables.Clear();
        }

        // ---- 补充表 ----

        /// <summary>有几个补充口用第几张表。</summary>
        public int CountUsing(int table) => Entrances == null ? 0 : Entrances.Values.Count(one => one == table);

        public bool CanAddTable => Tables.Count(table => Letters.IndexOf(table.Letter) >= 0) < Letters.Length;

        /// <summary>加一张表，先照「补充」写好，返回它用的字符。补充口改成自己指定，不然没有地方写谁用它。</summary>
        public char AddTable()
        {
            ChooseEntrances();
            char letter = Letters.First(one => Tables.All(table => table.Letter != one));
            int at = Tables.Count(table => table.Letter < letter);
            Renumber(table => table >= at ? table + 1 : table);
            Tables.Insert(at, new RefillTable(letter, RefillPick.ByShare, Spawns.Select(spawn => new RefillItem(IndexOf(spawn.Piece), share: spawn.Weight)).ToArray()));
            return letter;
        }

        /// <summary>去掉一张表，用它的补充口还在，改成照「补充」。</summary>
        public void RemoveTable(int at)
        {
            Tables.RemoveAt(at);
            Renumber(table => table == at ? Entrance.NoTable : table > at ? table - 1 : table);
        }

        void Renumber(Func<int, int> change)
        {
            if (Entrances != null) Entrances = Entrances.ToDictionary(one => one.Key, one => change(one.Value));
        }
    }
}
