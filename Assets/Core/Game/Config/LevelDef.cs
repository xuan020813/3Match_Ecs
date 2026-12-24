using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>开局时放在某一格的棋子。</summary>
    public readonly struct Placement
    {
        readonly Opening[] openings;

        public Placement(int piece, int cell, params Opening[] openings) { Piece = piece; Cell = cell; this.openings = openings; }

        public readonly int Piece;
        /// <summary>占多格时是左上角那一格。</summary>
        public readonly int Cell;
        /// <summary>这一颗单独设的，例如颜色、方向、血量；没有设的照平常来。</summary>
        public IReadOnlyList<Opening> Openings => openings ?? System.Array.Empty<Opening>();
    }

    /// <summary>补充棋子时，某种棋子占多少份。</summary>
    public readonly struct SpawnWeight
    {
        public SpawnWeight(int piece, int weight) { Piece = piece; Weight = weight; }
        public readonly int Piece;
        public readonly int Weight;
    }

    /// <summary>一关的配置。格子编号是 行 × 宽 + 列，第 0 行在最上面。</summary>
    public sealed class LevelDef
    {
        public string Id = "";
        /// <summary>给人看的名字。</summary>
        public string Name = "";
        public int Width;
        public int Height;
        public int Moves;
        /// <summary>这一关开放的颜色。</summary>
        public Colors Colors;
        /// <summary>每一格在不在棋盘里。</summary>
        public bool[] Exists;
        public IReadOnlyList<Placement> Placements = new Placement[0];
        /// <summary>开局时随机放棋子的格子，按「补充」的份数抽。</summary>
        public IReadOnlyList<int> RandomCells = new int[0];
        /// <summary>从顶上补充什么。空的就不补充。</summary>
        public IReadOnlyList<SpawnWeight> Spawns = new SpawnWeight[0];

        /// <summary>单独设过的，换成的棋子也能这样设才留着。</summary>
        /// <param name="to">每种棋子换成哪一种，不换的就是它自己。</param>
        internal LevelDef Replaced(int[] to, IReadOnlyList<PieceDef> pieces)
        {
            var level = (LevelDef)MemberwiseClone();
            level.Placements = Placements.Select(p => new Placement(to[p.Piece], p.Cell, p.Openings.Where(pieces[to[p.Piece]].Components.Allows).ToArray())).ToArray();
            level.Spawns = Spawns.Select(s => new SpawnWeight(to[s.Piece], s.Weight)).ToArray();
            return level;
        }
    }
}
