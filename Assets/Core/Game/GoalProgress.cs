namespace Match3.Game
{
    /// <summary>一条目标现在还差几个。</summary>
    public struct GoalProgress
    {
        internal GoalProgress(Goal goal, int left) { Goal = goal; Left = left; Told = false; }

        public Goal Goal { get; }
        /// <summary>写了数量的，数够了就是 0，只减不增；清除全部的，是现在还剩几个，中途多出来就跟着变多。</summary>
        public int Left { get; internal set; }
        public bool Done => Left == 0;
        /// <summary>已经通知过它完成了，见 <see cref="IOnGoalDone"/>。</summary>
        internal bool Told;
    }
}
