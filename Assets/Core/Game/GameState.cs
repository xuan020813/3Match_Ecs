using System.Collections.Generic;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>一局的全部状态。只有 <see cref="BoardRunner"/> 和它的系统会改它。</summary>
    public sealed class GameState
    {
        internal GameState(GameConfig config, ulong seed, Reactions reactions)
        {
            Reactions = reactions;
            Config = config;
            World = new World(GameComponents.All, config.Level.Width * config.Level.Height * Board.LayerCount);
            Board = new Board(config.Level);
            Rng = new Rng(seed);
            MovesLeft = config.Level.Moves;
            Cleared = new int[config.Pieces.Count];
            var tables = config.Level.Tables;
            Placed = new int[tables.Count == 0 || config.Level.Entrances == null ? 0 : config.Level.Entrances.Count];
            Used = new int[tables.Count][];
            for (int i = 0; i < Used.Length; i++) Used[i] = new int[tables[i].Items.Count];
            foreach (var tally in config.Tallies) Tallied.Add(tally.Id, 0);
        }

        public GameConfig Config { get; }
        /// <summary>全部棋子，也有不在棋盘上的，见 <see cref="Unit.OnBoard"/>。</summary>
        public World World { get; }
        public Board Board { get; }
        /// <summary>这一局用哪些反应系统。开局以后不变，不算局面。</summary>
        internal Reactions Reactions { get; }
        /// <summary>随机数的状态。是字段，因为抽一次就要改它。</summary>
        public Rng Rng;

        /// <summary>赢了以后就是结算时的剩余步数：胜利秀不扣它。</summary>
        public int MovesLeft { get; internal set; }
        /// <summary>已经走了几步。</summary>
        public int StepCount { get; internal set; }
        public Outcome Outcome { get; internal set; }

        /// <summary>每条目标还差几个，先后和关卡里写的一样。开局算完才有；没有写目标的关卡一直是空的。</summary>
        public IReadOnlyList<GoalProgress> Goals => GoalList;
        internal GoalProgress[] GoalList = System.Array.Empty<GoalProgress>();

        /// <summary>外面要数的每一样，这一局数到了几个，用 <see cref="Tally.Id"/> 查。不算局面。</summary>
        public IReadOnlyDictionary<int, int> Tallies => Tallied;
        internal Dictionary<int, int> Tallied { get; } = new Dictionary<int, int>();

        /// <summary>等着结算的攻击。一步走完时总是空的。</summary>
        public AttackQueue Attacks { get; } = new AttackQueue();
        /// <summary>等着出发的寻路，攻击都结算完才轮到它们。一步走完时总是空的。</summary>
        internal EventQueue<SeekShot> Seeks { get; } = new EventQueue<SeekShot>();
        /// <summary>等着放出的，见 <see cref="ProducerSystem"/>。一步走完时总是空的。</summary>
        internal EventQueue<Production> Productions { get; } = new EventQueue<Production>();
        /// <summary>这一轮刚合成出来的：下落之前什么伤害都不受，免得刚生成就被引爆。自己触发不算受伤。一步走完时总是空的。</summary>
        internal List<Entity> JustMade { get; } = new List<Entity>();
        /// <summary>正在结算的这一次攻击里，不再接着挨打的：剩下的格都作废的，和刚从壳里露出来的。每次攻击开始时清空，不算局面。</summary>
        internal List<Entity> HitEnough { get; } = new List<Entity>();
        /// <summary>因为交换才触发的，交换的另一格是哪一格。它发起的攻击带不带水，两格都要看，见 <see cref="AttackStart"/>。下落之前清空，不算局面。</summary>
        internal List<(Entity Entity, int Other)> SetOffBySwap { get; } = new List<(Entity, int)>();
        /// <summary>玩家正在走的这一步。下一步开始前一直留着，不算局面。</summary>
        internal PlayerInput Input { get; set; }
        /// <summary>这一轮到现在，每种棋子消除了几颗。「一轮打完」时由 <see cref="ClimbSystem"/> 用掉并清零，所以一步走完时总是 0。</summary>
        internal int[] Cleared { get; }
        /// <summary>收走以后该补一只、还没有补成的，每一项是哪种棋子，先欠的在前面。见 <see cref="ExitSystem"/>。</summary>
        internal List<int> Owed { get; } = new List<int>();
        /// <summary>收走过一只、而且不用再补了的是哪几种，不重复。见 <see cref="ExitSystem"/> 和 <see cref="BecomesSystem.Refilled"/>。</summary>
        internal List<int> Enough { get; } = new List<int>();
        /// <summary>每个补充口照「顺序」的补充表放了几颗，先后和 <see cref="LevelDef.Entrances"/> 一样。关卡没有补充表就是空的。见 <see cref="RefillSystem"/>。</summary>
        internal int[] Placed { get; }
        /// <summary>每张「份数」的补充表，每样一共放了几颗。先后和 <see cref="LevelDef.Tables"/> 一样。</summary>
        internal int[][] Used { get; }
        /// <summary>备战道具和买步送的，还没有地方放的，先送的在前面；是横是竖已经抽好了。每走完一步再试着放，见 <see cref="RewardSystem"/>。</summary>
        internal Queue<(int Piece, Axes Axis)> Gifts { get; } = new Queue<(int, Axes)>();
        /// <summary>连胜奖励，还没有放的。要放就全部一起放，所以不是全都在，就是空的。</summary>
        internal List<(int Piece, Axes Axis)> Streak { get; } = new List<(int, Axes)>();
        /// <summary>还有几颗送的等着放。</summary>
        public int GiftsWaiting => Streak.Count + Gifts.Count;
        /// <summary>正在演胜利秀：这时补下来的普通棋子不会连成形状。一步走完时总是 false。</summary>
        internal bool Showing { get; set; }
        /// <summary>开局时颜色不能动的：关卡里单独设了颜色的，连同照补充表补下来的。只有 <see cref="OpeningSystem"/> 要看，开局算完就清空。</summary>
        internal HashSet<Entity> ColorsSet { get; } = new HashSet<Entity>();
        /// <summary>开局已经算完。在那以前发生的不报数，见 <see cref="Counts"/>。不算局面。</summary>
        internal bool Opened { get; set; }
        /// <summary>已经开始过几批动作，见 <see cref="BoardActions.NewBatch"/>。只给画面认哪些是同时的，不算局面。</summary>
        internal int Batches { get; set; }
        /// <summary>已经报过几笔数，见 <see cref="Counts"/>。只用来看某个时刻里有没有又报数，不算局面。</summary>
        internal int Reports { get; set; }
        /// <summary>这一步里发生的事。</summary>
        public EventLog<GameEvent> Events { get; } = new EventLog<GameEvent>();

        /// <summary>它是因为交换才触发的，就是交换的另一格；不是就是 −1。</summary>
        internal int OtherCellOf(Entity entity)
        {
            foreach (var (swapped, other) in SetOffBySwap) if (swapped == entity) return other;
            return -1;
        }

        /// <summary>盘面校验码：状态完全一样时才相同。</summary>
        public ulong Checksum()
        {
            var checksum = new Checksum();
            checksum.Add(Rng.State);
            checksum.Add(MovesLeft);
            checksum.Add(StepCount);
            checksum.Add((int)Outcome);
            Board.AddTo(ref checksum);
            World.AddTo(ref checksum);
            foreach (var progress in GoalList)
            {
                checksum.Add(progress.Left);
                checksum.Add(progress.Told ? 1 : 0);
            }
            foreach (int piece in Owed) checksum.Add(piece);
            foreach (int piece in Enough) checksum.Add(~piece);   // 取反，和上面的分开
            foreach (var (piece, axis) in Gifts)
            {
                checksum.Add(piece);
                checksum.Add((int)axis);
            }
            foreach (var (piece, axis) in Streak)
            {
                checksum.Add(~piece);   // 也和上面的分开
                checksum.Add((int)axis);
            }
            foreach (int count in Placed) checksum.Add(count);
            foreach (var table in Used) foreach (int count in table) checksum.Add(count);
            return checksum.Value;
        }
    }
}
