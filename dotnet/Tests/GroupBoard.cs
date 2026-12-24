using System.Collections.Generic;
using System.Linq;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Tests
{
    /// <summary>
    /// 要分组的玩法用的盘面：在 <see cref="TestBoard"/> 上再加几种棋子，一个字符是一颗怎样的棋子，组号、朝向这些都单独设好。
    /// 没有加的字符照 <see cref="TestBoard"/>；开局的编号先上面几层再地面，各自从上到下、从左到右。
    /// </summary>
    sealed class GroupBoard
    {
        static readonly ComponentSet C = GameComponents.All;
        readonly List<PieceDef> pieces = TestBoard.Pieces.ToList();
        readonly Dictionary<char, (int Piece, Opening[] Openings)> letters = new Dictionary<char, (int, Opening[])>();

        /// <summary>什么都能打、不会扣血的，挨打时挡住下面。</summary>
        public static readonly ComponentValue Hard = C.Value(new Health { Max = 1, Takes = DamageKinds.Splash | DamageKinds.Explosion, KeepsHealth = YesNo.Yes });
        public static readonly ComponentValue Numbered = C.Value<PieceGroup>();

        public static ComponentValue Health(int most) => C.Value(new Health { Max = most, Takes = DamageKinds.Splash | DamageKinds.Explosion });
        public static PieceDef Piece(string id, string name, params ComponentValue[] components) => new PieceDef(id, name, new Blueprint(components));
        public static PieceDef Piece(string id, string name, Layer layer, params ComponentValue[] components) => new PieceDef(id, name, new Blueprint(components), layer);

        public PieceRef Ref(string id) => PieceRef.To(IndexOf(id));
        public int IndexOf(string id) => pieces.FindIndex(piece => piece.Id == id);

        /// <summary>同一种棋子可以加好几次，每次一个字符。</summary>
        public GroupBoard Add(char letter, PieceDef piece, int group = 0, params Opening[] more)
        {
            if (!pieces.Contains(piece)) pieces.Add(piece);
            letters[letter] = (pieces.IndexOf(piece), group == 0 ? more : more.Prepend(TestBoard.Opening<PieceGroup>(group)).ToArray());
            return this;
        }

        public GameConfig Config(string[] main, string[] cover = null, string[] ground = null, bool refill = false, BoardRules rules = null, params GroupGoal[] goals)
        {
            var mine = new[] { main, cover, ground }.Where(grid => grid != null)
                .SelectMany(grid => string.Concat(grid).Select((letter, cell) => (letter, cell)).Where(at => letters.ContainsKey(at.letter)))
                .Select(at => new Placement(letters[at.letter].Piece, at.cell, letters[at.letter].Openings));
            var level = TestBoard.Config(Without(main), Without(cover), refill, rules: rules, ground: Without(ground)).Level;
            level.Placements = level.Placements.Concat(mine).OrderBy(p => pieces[p.Piece].Layer == Layer.Ground).ThenBy(p => pieces[p.Piece].Layer).ThenBy(p => p.Cell).ToArray();
            level.Groups = goals;
            return new GameConfig(pieces, rules ?? TestBoard.Rules, level);
        }

        string[] Without(string[] grid) => grid?.Select(row => string.Concat(row.Select(letter => letters.ContainsKey(letter) ? '.' : letter))).ToArray();

        /// <summary>自己加的那几种画成字符，别的都画成 <c>.</c>。只看是哪种棋子、哪一组：几个字符都对得上，就画成先加的那个。</summary>
        public string[] Draw(GameState state, Layer layer = Layer.Main)
        {
            char LetterAt(int cell)
            {
                var entity = state.Board.At(layer, cell);
                if (entity.IsNone) return '.';
                int piece = state.World.Get<Unit>(entity).Piece, group = Groups.Of(state, entity);
                return letters.Where(l => l.Value.Piece == piece && GroupOf(l.Value.Openings) == group).Select(l => l.Key).DefaultIfEmpty('.').First();
            }
            return Enumerable.Range(0, state.Board.Height).Select(y => string.Concat(Enumerable.Range(0, state.Board.Width).Select(x => LetterAt(state.Board.Cell(x, y))))).ToArray();
        }

        static int GroupOf(Opening[] openings) => openings.Where(o => o.Field.Component.Type == typeof(PieceGroup)).Select(o => (int)o.Value).FirstOrDefault();

        /// <summary>写成内容文件再读回来，报了哪些错。</summary>
        public string[] ErrorsOf(string[] main, string[] cover = null, string[] ground = null, params GroupGoal[] goals)
        {
            var errors = new List<string>();
            LevelFile.Read(LevelFile.Write(Config(main, cover, ground, goals: goals).Level, pieces), "test", pieces, errors);
            return errors.ToArray();
        }

        /// <summary>棋子文件写出来再读回去，报了哪些错。</summary>
        public string[] ErrorsOf(PieceDef piece)
        {
            var all = pieces.Contains(piece) ? pieces : pieces.Append(piece).ToList();
            return PieceFile.Check(PieceFile.Write(piece, all), piece.Id, all).ToArray();
        }
    }
}
