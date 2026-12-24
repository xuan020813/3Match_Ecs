using System;
using Match3.Ecs;

namespace Match3.Game
{
    public enum ProduceWhen
    {
        [Label("被消除时", "怎么消除的都算")] Cleared,
        [Label("每挨一下", "给打一下短一节的链条用")] Struck,
        [Label("打空时", "血扣光了也不消除，放完以后血量回满，可以接着打")] Emptied,
    }

    public enum ProduceWhere
    {
        [Label("周围一片", "以它为中心，多大看「范围」")] Around,
        [Label("全盘随机")] Anywhere,
        [Label("从最上面往下", "先放满最上面一行，再放下一行")] FromTop,
    }

    /// <summary>
    /// 一张卡片从上往下就是一句话：什么时候，放出什么，几个，放在哪。都等一轮打完才放，先到的先放，后一个看前一个放完的盘面。
    /// <para>放到棋子层：换掉普通棋子，见 <see cref="BoardActions.CanBeReplaced"/>，或者放进没有盖着东西的空格。
    /// 放到地面层：地面要空着，也没有水，已经有同一种就把它补满。放到覆盖层：那一格要没有覆盖物。</para>
    /// </summary>
    [Serializable, Component("产出", "该组件允许棋子放出别的棋子。选了几种就每种都放，格子不够就少放。"), Requires(typeof(Health))]
    public struct Producer
    {
        [Field("什么时候")] public ProduceWhen When;
        [Field("放出什么", Optional = true)] public PieceSet Pieces;
        /// <summary>不放棋子，把「范围」里铺得上的格都铺上，见 <see cref="WaterSystem"/>。</summary>
        [Field("铺上草地", Optional = true)] public YesNo Waters;
        /// <summary>放出来的和它一个颜色，而且不换掉本来就是这个颜色的。</summary>
        [Field("和自己同色", Optional = true)] public YesNo SameColor;
        /// <summary>每种几个，0 是放满。</summary>
        [Field("几个", Min = 0, Optional = true)] public int Count;
        [Field("放在哪")] public ProduceWhere Where;
        /// <summary>只有「周围一片」用得到。</summary>
        [Field("范围", Optional = true)] public Area Area;
        /// <summary>还能放几个。同一组的合用，每颗存一份一样的。</summary>
        [NonSerialized, Opening("一共能放几个", "不限")] public int Left;
        /// <summary>有没有写「一共能放几个」。没有写的，<see cref="Left"/> 一直是 0。</summary>
        [NonSerialized] public YesNo Limited;
        /// <summary>不用再放了：总数放完了；没有总数的，是有一颗刚放完时，场上的已经够完成目标，全场同一种的一起。给 <see cref="Becomes"/> 看。</summary>
        [NonSerialized] public YesNo Spent;
    }
}
