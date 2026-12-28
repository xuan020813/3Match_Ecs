namespace Match3.Game
{
    /// <summary>
    /// 一局里另外要数的一样东西，例如收集活动要的。数什么写在外面，这里只管把发生的事告诉它，见 <see cref="TallySystem"/>。
    /// 可以多局共用，所以不能记东西；同样的问题每次都要答得一样。
    /// </summary>
    public abstract class Tally
    {
        /// <param name="id">外面怎么认它，一局里不能重复。</param>
        protected Tally(int id) { Id = id; }

        public int Id { get; }

        /// <summary>消除了一颗，算几个。和关卡目标听的是同一笔报数：几合一时每一格都来问，被放出来的顶替掉的不来。</summary>
        public virtual int OfCleared(PieceDef piece, Colors color) => 0;

        /// <summary>匹配合成出了一颗，算几个。两颗组合成的、彩球变出来的、送的都不来问。</summary>
        public virtual int OfMerged(PieceDef piece) => 0;
    }
}
