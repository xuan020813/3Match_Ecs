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

    /// <summary>要收集的一项。</summary>
    public readonly struct Collect
    {
        public Collect(int piece, int count, Colors color = Colors.None) { Piece = piece; Count = count; Color = color; }
        public readonly int Piece;
        public readonly int Count;
        /// <summary>None 是什么颜色都算。</summary>
        public readonly Colors Color;
    }

    /// <summary>给一组写的收集要求，组里是「编号」相同的那些。</summary>
    public sealed class GroupGoal
    {
        public GroupGoal(int group, IReadOnlyList<Collect> collects) { Group = group; Collects = collects; }
        public int Group { get; }
        public IReadOnlyList<Collect> Collects { get; }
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
        /// <summary>抽颜色时各占多少份。一种都没有写就是一样多，写了就是开放的每种都有。</summary>
        public ColorCounts ColorShares;
        /// <summary>每一格在不在棋盘里。</summary>
        public bool[] Exists;
        public IReadOnlyList<Placement> Placements = new Placement[0];
        /// <summary>开局时随机放棋子的格子，按「补充」的份数抽。</summary>
        public IReadOnlyList<int> RandomCells = new int[0];
        /// <summary>补充口补什么。空的就不补充。</summary>
        public IReadOnlyList<SpawnWeight> Spawns = new SpawnWeight[0];
        /// <summary>从哪几格补充，照格子的先后。null 是没有写：每一列最上面那一格。</summary>
        public IReadOnlyList<Entrance> Entrances;
        /// <summary>补充口用的表。</summary>
        public IReadOnlyList<RefillTable> Tables = new RefillTable[0];
        /// <summary>出口在哪几格。</summary>
        public IReadOnlyList<int> ExitCells = new int[0];
        /// <summary>出生格是哪几格。</summary>
        public IReadOnlyList<int> BirthCells = new int[0];
        /// <summary>开局时哪几格有水。</summary>
        public IReadOnlyList<int> WaterCells = new int[0];
        /// <summary>关卡目标，先后就是显示的先后。空的就没有输赢，只有步数用完。</summary>
        public IReadOnlyList<Goal> Goals = new Goal[0];
        /// <summary>给哪几组写了收集要求。排在前面的优先。</summary>
        public IReadOnlyList<GroupGoal> Groups = new GroupGoal[0];
        /// <summary>连胜奖励送哪几种棋子，可以重复。关卡文件里没有这一项：每一局都不同，开局以前由外面填，见 <see cref="GameConfig.WithGifts"/>。</summary>
        public IReadOnlyList<int> StreakGifts { get; private set; } = new int[0];
        /// <summary>备战道具送哪几种棋子，同上。</summary>
        public IReadOnlyList<int> PreBoosts { get; private set; } = new int[0];

        /// <summary>同一关，另外送这些。原来的不动。</summary>
        internal LevelDef With(IReadOnlyList<int> streak, IReadOnlyList<int> preBoosts)
        {
            var level = (LevelDef)MemberwiseClone();
            level.StreakGifts = streak;
            level.PreBoosts = preBoosts;
            return level;
        }

        /// <summary>单独设过的，换成的棋子也能这样设才留着。里面装着的、要收集的也跟着换。</summary>
        /// <param name="to">每种棋子换成哪一种，不换的就是它自己。</param>
        internal LevelDef Replaced(int[] to, IReadOnlyList<PieceDef> pieces)
        {
            var level = (LevelDef)MemberwiseClone();
            level.Placements = Placements.Select(p => new Placement(to[p.Piece], p.Cell, Replaced(p.Openings, to[p.Piece], to, pieces))).ToArray();
            level.Spawns = Spawns.Select(s => new SpawnWeight(to[s.Piece], s.Weight)).ToArray();
            level.Tables = Tables.Select(table => new RefillTable(table.Letter, table.Pick,
                table.Items.Select(item => item.Replaced(to[item.Piece], Replaced(item.Openings, to[item.Piece], to, pieces))).ToArray(), table.Rounds)).ToArray();
            level.Goals = Goals.Select(goal => goal.OfCells ? goal : new Goal(to[goal.Piece], goal.Kind, goal.Count, new Traits(goal.Colors).For(pieces[to[goal.Piece]]).Color)).ToArray();
            level.Groups = Groups.Select(group => new GroupGoal(group.Group,
                group.Collects.Select(c => new Collect(to[c.Piece], c.Count, new Traits(c.Color).For(pieces[to[c.Piece]]).Color)).ToArray())).ToArray();
            level.StreakGifts = StreakGifts.Select(piece => to[piece]).ToArray();
            level.PreBoosts = PreBoosts.Select(piece => to[piece]).ToArray();
            return level;
        }

        /// <summary>先问 <paramref name="piece"/> 能不能这样设，再换里面装的：限制里写的是换之前的，换出来的不用再在里面。</summary>
        static Opening[] Replaced(IReadOnlyList<Opening> openings, int piece, int[] to, IReadOnlyList<PieceDef> pieces)
            => openings.Where(pieces[piece].Components.Allows).Select(opening => opening.Value is PieceRef inside
                ? new Opening(opening.Field, PieceRef.To(to[inside.Index]), Replaced(opening.Inner, to[inside.Index], to, pieces)) : opening).ToArray();
    }
}
