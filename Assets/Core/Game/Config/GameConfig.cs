using System;
using System.Collections.Generic;
using System.Linq;

namespace Match3.Game
{
    /// <summary>一局要用到的全部配置。建好以后不再改变，可以多局共用。</summary>
    public sealed class GameConfig
    {
        /// <param name="boosters">这一局能用哪些道具。有几个、能不能带进来，由外面管。</param>
        public GameConfig(IReadOnlyList<PieceDef> pieces, BoardRules rules, LevelDef level, string version = "", IReadOnlyList<BoosterDef> boosters = null)
        {
            Pieces = pieces;
            Rules = rules;
            Level = level;
            Version = version;
            Boosters = boosters ?? Array.Empty<BoosterDef>();
        }

        public IReadOnlyList<PieceDef> Pieces { get; }
        public BoardRules Rules { get; }
        public LevelDef Level { get; private set; }
        /// <summary>由配置内容算出来。客户端和后端的不同，就不能互相校验。</summary>
        public string Version { get; }
        public IReadOnlyList<BoosterDef> Boosters { get; }
        /// <summary>这一局里替外面数的，见 <see cref="WithTallies"/>。平常没有。</summary>
        public IReadOnlyList<Tally> Tallies { get; private set; } = Array.Empty<Tally>();

        /// <summary>编号是 <paramref name="id"/> 的道具，没有就是 null。</summary>
        public BoosterDef BoosterOf(string id) => IndexOfBooster(id) is int at && at >= 0 ? Boosters[at] : null;

        internal int IndexOfBooster(string id)
        {
            for (int i = 0; i < Boosters.Count; i++) if (Boosters[i].Id == id) return i;
            return -1;
        }

        /// <summary>编号是 <paramref name="id"/> 的棋子是第几种，没有就是 −1。</summary>
        internal int IndexOfPiece(string id)
        {
            for (int i = 0; i < Pieces.Count; i++) if (Pieces[i].Id == id) return i;
            return -1;
        }

        /// <summary>
        /// 开局送棋子：关卡还是那一关，只在这一局里多送这些，原来的配置不动，<see cref="Version"/> 也不变。开局以前叫，再把返回的交给 <see cref="BoardRunner.NewGame"/>。
        /// 都写棋子的编号，可以重复，先写的先放；是横是竖随机。怎么放见 <see cref="RewardSystem"/>。
        /// </summary>
        /// <param name="streak">连胜奖励：全部放得下才一起放，放不下就等着。</param>
        /// <param name="preBoosts">备战道具：放得下几颗先放几颗，其余的等着。</param>
        /// <exception cref="ArgumentException">有不能送的，见 <see cref="CanGive"/>。</exception>
        public GameConfig WithGifts(IEnumerable<string> streak = null, IEnumerable<string> preBoosts = null)
        {
            var config = (GameConfig)MemberwiseClone();
            config.Level = Level.With(Find(streak), Find(preBoosts));
            return config;

            int[] Find(IEnumerable<string> ids) => (ids ?? Array.Empty<string>())
                .Select(id => CanGive(id) ? IndexOfPiece(id) : throw new ArgumentException("开局不能送 " + id + "：只能送特殊棋子。")).ToArray();
        }

        /// <summary>开局能不能送这种棋子：要是特殊棋子，见 <see cref="BoardRules.CanReward"/>，不管带着哪个 key，换出来的也要是。</summary>
        public bool CanGive(string id)
        {
            int piece = IndexOfPiece(id);
            return piece >= 0 && BoardRules.CanReward(Pieces[piece]) && Rules.Replaces.All(rule => rule.From != piece || BoardRules.CanReward(Pieces[rule.To]));
        }

        /// <summary>这一局里另外数这几样，数到几个看 <see cref="GameState.Tallies"/>。返回新的一份，原来的不动；数不数，盘面、校验码、录像都一样。</summary>
        public GameConfig WithTallies(IReadOnlyList<Tally> tallies)
        {
            var config = (GameConfig)MemberwiseClone();
            config.Tallies = tallies;
            return config;
        }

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
            return to == null ? this : new GameConfig(Pieces, Rules.Replaced(to, Pieces), Level.Replaced(to, Pieces), Version, Boosters) { replaced = to, Tallies = Tallies };
        }
    }
}
