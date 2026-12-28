using Match3.Ecs;

namespace Match3.Game
{
    public enum EventKind
    {
        /// <summary>Entity 和 Other 交换了位置，Entity 从 From 到 To。组合成新棋子的不换位置，只有 <see cref="Merged"/>。</summary>
        Swapped,
        /// <summary>玩家点了 To 格的 Entity。</summary>
        Clicked,
        /// <summary>
        /// 开始结算一次攻击：Entity 是来源（匹配没有来源），To 是发起的格子，Damage 是伤害类型，Traits 是匹配或彩球选中的颜色（彩球可以选好几种），和来源的方向。
        /// 同一个来源可以连着爆炸好几次。勾了「打到空」的只有一条，后面的 <see cref="Damaged"/> 照它走过的格子排，同一格可以有好几条。
        /// 有来源又有颜色的，就是彩球。后面紧跟着它的全部结果：挨打、死亡，还有被转换的先离场再出现新的。
        /// </summary>
        Attacked,
        /// <summary>To 格的 Entity 挨了一下，Value 是剩下的血量，Damage 是它受的哪类伤害。</summary>
        Damaged,
        /// <summary>To 格的 Entity 死亡，随即从棋盘上拿走。Value 平常是 0；被放出来的棋子顶替时是那一批的批号，后面有同一批的 <see cref="Released"/> 落在它占的格上。</summary>
        Died,
        /// <summary>To 格的 Entity 离场，但不是死亡。紧接着就是同一格的 <see cref="Spawned"/>，又没有 <see cref="Merged"/> 的，是原地变成了那一种；紧接着是别的 <see cref="Moved"/> 到这一格的，是被它吃掉了；都不是的，就是自己走了，后面从补充口补到这一格的 <see cref="Spawned"/>（Value 大于 0）和它无关。</summary>
        Left,
        /// <summary>From 格的 Entity 合成到了 To 格，它自己已经死亡或马上离场。同一批都记完以后，To 格出现新棋子。</summary>
        Merged,
        /// <summary>寻路：已经死亡的 Entity 从 From 飞到 To，紧接着在那里结算一次攻击。Piece 是它的种类，Traits 是它的颜色和方向。</summary>
        Flew,
        /// <summary>
        /// Entity 从 From 掉到 To，这是它这次下落里的一段：同一列的是一路直落，中间有下落通道就穿过去；差一列的是往斜下方滑一格。
        /// Value 是从第几步开始走，一步走一行，走完就到。占两格的，From 和 To 都是左上角那一格。跟着走的覆盖物有它自己的，走法和下面那一颗一样。
        /// <para>一次下落是连着的一批：全部的 <see cref="Fell"/>，和从补充口进来的 <see cref="Spawned"/>。步数每一批从 1 数起，
        /// 照同一个时钟播，同一层里什么时候都不会有两颗在同一格，只有下落通道那一格会有别的穿过去。一颗棋子可以有好几段，先发生的记在前面，中间可以停。</para>
        /// </summary>
        Fell,
        /// <summary>
        /// 新棋子 Entity 出现在 To 格，Piece 是它的种类，Traits 是它的颜色和方向。直接出现在格子里的，From 和 Value 都是 0。
        /// <para>从补充口进来的，Value 大于 0：从第 Value 步起，由第 From 行（是行，不是格）一步走一行，直落到 To。之后还可以有它的 <see cref="Fell"/>。
        /// 补充口是这一列最上面那一格的，都从第 1 步起一起往下走，From 是负数，就是它排在棋盘上面第几行，−1 紧挨着第 0 行。
        /// 上面还有格子的补充口，From 是补充口正上方那一行，不是负数；后面的一颗等前面的走开了才动身，Value 就大一些。那一行上可能还停着别的棋子，走进补充口以前不该看得见它。</para>
        /// </summary>
        Spawned,
        /// <summary>
        /// Other 在 From 格放出了新棋子 Entity，落到 To 格；From 和 To 相同就是原地出现。Other 可能早就死亡了；在出生格补一只的，没有 Other。
        /// 装在壳里的露出来也是这一条，Other 是刚死亡的壳。
        /// Piece 是它的种类，Traits 是它的颜色和方向，Value 是批号：批号相同的同时放出。
        /// </summary>
        Released,
        /// <summary>Entity 从 From 搬到 To，不是玩家换的，也不是下落。Value 是批号：批号相同的同时动，两颗换位置就是同一批的两条。</summary>
        Moved,
        /// <summary>To 格的 Entity 回了血，Value 是回完以后的血量。</summary>
        Healed,
        /// <summary>To 格的 Entity 换了颜色，Traits 是换完以后的颜色和方向。</summary>
        Recolored,
        /// <summary>
        /// 第 To 条目标（从 0 数）还差 Value 个了。是哪一颗推进的，Entity 就是它，From 是它在哪一格，紧跟在它挨打、死亡这些事的后面；
        /// 铺满草地的没有 Entity，From 是刚铺上的那一格；重新清点出来的也没有 Entity，From 是 −1，数可能变多，见 <see cref="GoalSystem"/>。
        /// </summary>
        GoalChanged,
        /// <summary>
        /// From 格的 Other 被消除，算进了一组的收集要求：Piece 和 Traits 的颜色是那一条写的（没有颜色就是什么颜色都算），Value 是那一条还差几个。
        /// Entity 是那一组里编号最小的一颗，在 To 格；同组的都一样变了，见 <see cref="PieceGoal"/>。
        /// </summary>
        Collected,
        /// <summary>To 格的 Entity 挨了这一下，用掉了一次颜色：Traits 是哪种颜色，Value 是这种颜色还剩几次。紧跟在那一条 <see cref="Damaged"/> 后面。</summary>
        ColorSpent,
        /// <summary>To 格铺上了水，原来没有。Entity 是谁铺的，可以已经死了；匹配铺的没有 Entity。连着的几条是同时铺的；攻击铺的，排在那一次攻击的全部结果后面。</summary>
        Watered,
        /// <summary>To 格的 Entity 到了出口，被收走。后面紧跟着它推进的 <see cref="GoalChanged"/> 和它的 <see cref="Left"/>。</summary>
        Exited,
        /// <summary>To 格的 Entity 里面藏着的东西被拿出来了。紧跟在它挨打或死亡那一条后面。</summary>
        Found,
        /// <summary>回合结束时重新藏：To 格的 Entity 里面，Value 是 1 就是刚藏进去，0 就是清空了。连着的几条同时发生，先清空再藏。</summary>
        Hid,
        /// <summary>回合结束时，藏着的东西从 From 格的 Entity 跑到了 To 格的 Other 里。Value 是第几轮，从 1 数，同一轮的同时跑。</summary>
        Ran,
        /// <summary>玩家用了道具，后面是它引起的。Piece 是第几种道具，见 <see cref="GameConfig.Boosters"/>；选的是 From 和 To 格，只选一格的两个相同，不用选的都是 −1。</summary>
        Used,
        /// <summary>没有能走的了，或者用了洗牌的道具，洗牌。紧跟着同一批的 <see cref="Moved"/>，就是换了格子的那些；没有换的不记。</summary>
        Shuffled,
        /// <summary>赢了，胜利秀开始：Value 是还剩几步没有用，后面一步换一颗。一步都没有剩、只引爆场上现成的，也有这一条。</summary>
        ShowStarted,
        /// <summary>
        /// 奖励 To 格一颗 Piece，紧跟着就是原来那颗的 <see cref="Left"/> 和新的 <see cref="Spawned"/>。
        /// 胜利秀里的，Value 是放完这一颗还剩几步没有用；开局送的、买步送的都是 −1。
        /// </summary>
        Rewarded,
        /// <summary>胜利秀里，奖励都放好了，场上能触发的一起引爆：后面紧跟着它们各自的 <see cref="Attacked"/>。放到一半没有地方了，也会先来一次。</summary>
        AllSetOff,
        /// <summary>买了 Value 步，接着玩。当场放得下的赠送，后面就是它们的 <see cref="Rewarded"/>。</summary>
        Bought,
        /// <summary>连胜奖励有地方放了，一次全部放下：Value 是几颗，后面紧跟着它们各自的 <see cref="Rewarded"/>。平常在开局时，那时放不下的，就在后来的某一步。</summary>
        StreakGiven,
        /// <summary>外面要数的，数到了 To 格的 Entity，跟在它死亡或合成出来那一条后面：From 是数的哪一样，见 <see cref="Tally.Id"/>，Value 是这一局到现在一共几个。</summary>
        Tallied,
    }

    /// <summary>核心里发生的一件事。画面只照着这些播放，不参与计算。</summary>
    public readonly struct GameEvent
    {
        public readonly EventKind Kind;
        public readonly Entity Entity;
        public readonly Entity Other;
        public readonly int From;
        public readonly int To;
        public readonly int Value;
        public readonly DamageKinds Damage;
        public readonly int Piece;
        public readonly Traits Traits;

        GameEvent(EventKind kind, Entity entity, int to, int from = 0, Entity other = default, int value = 0,
            DamageKinds damage = DamageKinds.None, int piece = 0, Traits traits = default)
        {
            Kind = kind;
            Entity = entity;
            Other = other;
            From = from;
            To = to;
            Value = value;
            Damage = damage;
            Piece = piece;
            Traits = traits;
        }

        internal static GameEvent Swapped(Entity a, Entity b, int from, int to) => new GameEvent(EventKind.Swapped, a, to, from, b);
        internal static GameEvent Clicked(Entity entity, int cell) => new GameEvent(EventKind.Clicked, entity, cell);
        internal static GameEvent Attacked(in Attack attack) => new GameEvent(EventKind.Attacked, attack.Source, attack.Origin, value: attack.Damage, damage: attack.Kind, traits: new Traits(attack.Color, attack.Axis, attack.Start.Direction));
        internal static GameEvent Damaged(Entity entity, int cell, int left, DamageKinds kind) => new GameEvent(EventKind.Damaged, entity, cell, value: left, damage: kind);
        internal static GameEvent Died(Entity entity, int cell, int batch) => new GameEvent(EventKind.Died, entity, cell, value: batch);
        internal static GameEvent Left(Entity entity, int cell) => new GameEvent(EventKind.Left, entity, cell);
        internal static GameEvent Merged(Entity entity, int from, int to) => new GameEvent(EventKind.Merged, entity, to, from);
        internal static GameEvent Flew(Entity entity, int piece, Traits traits, int from, int to) => new GameEvent(EventKind.Flew, entity, to, from, piece: piece, traits: traits);
        internal static GameEvent Fell(Entity entity, int from, int to, int step) => new GameEvent(EventKind.Fell, entity, to, from, value: step);
        internal static GameEvent Spawned(Entity entity, int from, int to, int step, int piece, Traits traits)
            => new GameEvent(EventKind.Spawned, entity, to, from, value: step, piece: piece, traits: traits);
        internal static GameEvent Released(Entity entity, Entity source, int from, int to, int piece, Traits traits, int batch)
            => new GameEvent(EventKind.Released, entity, to, from, source, batch, piece: piece, traits: traits);
        internal static GameEvent Moved(Entity entity, int from, int to, int batch) => new GameEvent(EventKind.Moved, entity, to, from, value: batch);
        internal static GameEvent Healed(Entity entity, int cell, int health) => new GameEvent(EventKind.Healed, entity, cell, value: health);
        internal static GameEvent Recolored(Entity entity, int cell, Traits traits) => new GameEvent(EventKind.Recolored, entity, cell, traits: traits);
        internal static GameEvent GoalChanged(int goal, int left, Entity entity, int cell) => new GameEvent(EventKind.GoalChanged, entity, goal, cell, value: left);
        internal static GameEvent Collected(Entity member, int cell, Entity cleared, int from, int left, in Collect collect)
            => new GameEvent(EventKind.Collected, member, cell, from, cleared, left, piece: collect.Piece, traits: new Traits(collect.Color));
        internal static GameEvent ColorSpent(Entity entity, int cell, Colors color, int left) => new GameEvent(EventKind.ColorSpent, entity, cell, value: left, traits: color);
        internal static GameEvent Watered(Entity source, int cell) => new GameEvent(EventKind.Watered, source, cell);
        internal static GameEvent Exited(Entity entity, int cell) => new GameEvent(EventKind.Exited, entity, cell);
        internal static GameEvent Found(Entity entity, int cell) => new GameEvent(EventKind.Found, entity, cell);
        internal static GameEvent Hid(Entity entity, int cell, bool has) => new GameEvent(EventKind.Hid, entity, cell, value: has ? 1 : 0);
        internal static GameEvent Ran(Entity from, Entity to, int fromCell, int toCell, int round) => new GameEvent(EventKind.Ran, from, toCell, fromCell, to, round);

        internal static GameEvent Used(int booster, int from, int to) => new GameEvent(EventKind.Used, Entity.None, to, from, piece: booster);
        internal static GameEvent Shuffled() => new GameEvent(EventKind.Shuffled, Entity.None, 0);

        internal static GameEvent ShowStarted(int left) => new GameEvent(EventKind.ShowStarted, Entity.None, 0, value: left);
        internal static GameEvent Rewarded(int cell, int piece, int left) => new GameEvent(EventKind.Rewarded, Entity.None, cell, value: left, piece: piece);
        internal static GameEvent AllSetOff() => new GameEvent(EventKind.AllSetOff, Entity.None, 0);
        internal static GameEvent Bought(int moves) => new GameEvent(EventKind.Bought, Entity.None, 0, value: moves);
        internal static GameEvent StreakGiven(int count) => new GameEvent(EventKind.StreakGiven, Entity.None, 0, value: count);

        internal static GameEvent Tallied(int id, int total, Entity entity, int cell) => new GameEvent(EventKind.Tallied, entity, cell, id, value: total);

        /// <summary>同一件事，只是它的样子后来定了别的。</summary>
        internal GameEvent With(Traits traits) => new GameEvent(Kind, Entity, To, From, Other, Value, Damage, Piece, traits);

        /// <summary>同一件事，只是接着落到了更下面。</summary>
        internal GameEvent Onto(int to) => new GameEvent(Kind, Entity, to, From, Other, Value, Damage, Piece, Traits);

        public override string ToString()
        {
            switch (Kind)
            {
                case EventKind.Swapped: return "交换 " + Entity + "↔" + Other + " " + From + "→" + To;
                case EventKind.Attacked: return "攻击 " + Damage + " 来自 " + Entity + " @" + To;
                case EventKind.Damaged: return "挨打 " + Entity + " @" + To + " 剩 " + Value;
                case EventKind.Merged: return "合成 " + Entity + " " + From + "→" + To;
                case EventKind.Flew: return "寻路 " + Entity + " " + From + "→" + To;
                case EventKind.Fell: return "下落 " + Entity + " " + From + "→" + To + " 第 " + Value + " 步起";
                case EventKind.Spawned: return "补充 " + Entity + " " + From + "→" + To + " 棋子 " + Piece + " " + Traits;
                case EventKind.Released: return "放出 " + Entity + " 来自 " + Other + " " + From + "→" + To + " 棋子 " + Piece + " " + Traits + " 第 " + Value + " 批";
                case EventKind.Moved: return "搬动 " + Entity + " " + From + "→" + To + " 第 " + Value + " 批";
                case EventKind.Healed: return "回血 " + Entity + " @" + To + " 到 " + Value;
                case EventKind.Recolored: return "换色 " + Entity + " @" + To + " " + Traits;
                case EventKind.GoalChanged: return "目标 第 " + To + " 条还差 " + Value + "，因为 " + Entity + " @" + From;
                case EventKind.Collected: return "收集 " + Other + " @" + From + " 给 " + Entity + " @" + To + " 棋子 " + Piece + " " + Traits + " 还差 " + Value;
                case EventKind.ColorSpent: return "用掉颜色 " + Entity + " @" + To + " " + Traits + " 剩 " + Value;
                case EventKind.Watered: return "铺水 @" + To + " 来自 " + Entity;
                case EventKind.Hid: return (Value == 1 ? "藏进 " : "清空 ") + Entity + " @" + To;
                case EventKind.Ran: return "跑动 " + Entity + "→" + Other + " " + From + "→" + To + " 第 " + Value + " 轮";
                case EventKind.Used: return "用道具 " + Piece + " " + From + "→" + To;
                case EventKind.Shuffled: return "洗牌";
                case EventKind.ShowStarted: return "胜利秀 还剩 " + Value + " 步";
                case EventKind.Rewarded: return "奖励 棋子 " + Piece + " @" + To + (Value < 0 ? "" : " 还剩 " + Value + " 步");
                case EventKind.AllSetOff: return "一起引爆";
                case EventKind.Bought: return "买了 " + Value + " 步";
                case EventKind.StreakGiven: return "连胜奖励 " + Value + " 颗";
                case EventKind.Tallied: return "数到 第 " + From + " 样 " + Entity + " @" + To + " 共 " + Value;
                default: return Kind + " " + Entity + " @" + To;
            }
        }
    }
}
