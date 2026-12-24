using System.Collections.Generic;

namespace Match3.Game
{
    /// <summary>一局要用到的全部配置。建好以后不再改变，可以多局共用。</summary>
    public sealed class GameConfig
    {
        public GameConfig(IReadOnlyList<PieceDef> pieces, BoardRules rules, LevelDef level, string version = "")
        {
            Pieces = pieces;
            Rules = rules;
            Level = level;
            Version = version;
        }

        public IReadOnlyList<PieceDef> Pieces { get; }
        public BoardRules Rules { get; }
        public LevelDef Level { get; }
        /// <summary>由配置内容算出来。客户端和后端的不同，就不能互相校验。</summary>
        public string Version { get; }

        int[] replaced;   // 每种棋子换成哪一种，没有要换的就是 null

        /// <summary>这一局里，这种棋子换成了哪一种。摆的、补的、合成的都已经换好了，只有自己从参数里挑棋子来放的系统才要问。</summary>
        internal int Replaced(int piece) => replaced == null ? piece : replaced[piece];

        /// <summary>
        /// 带着这些 key 开局时用的配置：合成、组合出来的，关卡里摆的，补充下来的，该换的都已经换好。没有要换的就是它自己。
        /// 组合用什么、「转换为」什么，都照原样。
        /// </summary>
        internal GameConfig With(IEnumerable<string> keys)
        {
            var to = Rules.ReplacedBy(keys, Pieces.Count);
            return to == null ? this : new GameConfig(Pieces, Rules.Replaced(to, Pieces), Level.Replaced(to, Pieces), Version) { replaced = to };
        }
    }
}
