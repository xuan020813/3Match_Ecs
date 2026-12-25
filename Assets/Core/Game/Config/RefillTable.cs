using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>一张补充表怎么挑这次补什么。</summary>
    public enum RefillPick
    {
        /// <summary>照先后一样一样放，每个补充口各数各的。放完「循环」那么多轮就不再管。</summary>
        [Label("顺序")] InOrder,
        /// <summary>按份数抽一种。盘面上还不到「盘面最少」的先抽，都到了才从不到「盘面最多」的里面抽。</summary>
        [Label("份数")] ByShare,
        /// <summary>从前往后一样一样试，每样照自己的概率，试中就是它。不到「盘面最少」的一定中，到了「盘面最多」的一定不中。</summary>
        [Label("概率")] ByChance,
    }

    /// <summary>补充表里的一样。</summary>
    public sealed class RefillItem
    {
        public RefillItem(int piece, IReadOnlyList<Opening> openings = null, int count = 0, int share = 0, int fewest = 0, int most = int.MaxValue)
        {
            Piece = piece;
            Openings = openings ?? System.Array.Empty<Opening>();
            Count = count;
            Share = share;
            Fewest = fewest;
            Most = most;
        }

        public int Piece { get; }
        /// <summary>单独设的，例如颜色；没有设的照平常来。</summary>
        public IReadOnlyList<Opening> Openings { get; }
        /// <summary>「顺序」是一轮里连着放几颗；「份数」是一共最多放几颗，用这张表的补充口一起算，0 是不限。</summary>
        public int Count { get; }
        /// <summary>「份数」是占几份，「概率」是百分之几。</summary>
        public int Share { get; }
        /// <summary>盘面上少于这么多颗就先补它。</summary>
        public int Fewest { get; }
        /// <summary>盘面上有这么多颗就不补它，不限是 int.MaxValue。</summary>
        public int Most { get; }

        internal RefillItem Replaced(int piece, IReadOnlyList<Opening> openings) => new RefillItem(piece, openings, Count, Share, Fewest, Most);
    }

    /// <summary>几个补充口合用的一张表。一样都没有挑中，就照关卡的「补充」来。</summary>
    public sealed class RefillTable
    {
        public RefillTable(char letter, RefillPick pick, IReadOnlyList<RefillItem> items, int rounds = 1)
        {
            Letter = letter;
            Pick = pick;
            Items = items;
            Rounds = rounds;
            RoundLength = items.Sum(item => item.Count);
        }

        /// <summary>在「补充口」那张图上用哪个字符。</summary>
        public char Letter { get; }
        public RefillPick Pick { get; }
        public IReadOnlyList<RefillItem> Items { get; }
        /// <summary>「顺序」一共放几轮，别的用不到。</summary>
        public int Rounds { get; }
        /// <summary>「顺序」里一轮有几颗。</summary>
        public int RoundLength { get; }
    }

    /// <summary>一个补充口。</summary>
    public readonly struct Entrance
    {
        /// <summary>不用表，照关卡的「补充」来。</summary>
        public const int NoTable = -1;

        public Entrance(int cell, int table = NoTable) { Cell = cell; Table = table; }
        public readonly int Cell;
        /// <summary>用 <see cref="LevelDef.Tables"/> 里第几张。</summary>
        public readonly int Table;
    }
}
