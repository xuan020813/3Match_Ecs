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
    }
}
