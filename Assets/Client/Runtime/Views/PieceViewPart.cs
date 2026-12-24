using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>这个画面组件表现的是哪个数据组件。编辑器照着它往预制体上增减；棋子没有那个数据组件，它就不响应。</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ViewOfAttribute : Attribute
    {
        public ViewOfAttribute(Type component) { Component = component; }
        public Type Component { get; }
    }

    /// <summary>这一格不填也行，只给编辑器显示。</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class CanBeEmptyAttribute : Attribute { }

    /// <summary>一组棋子里连在一起的一片，还差几个的牌子挂在哪里。</summary>
    public readonly struct GoalPlace
    {
        public GoalPlace(Vector3 center, int height) { Center = center; Height = height; }
        /// <summary>这一片的正中，从挂牌子的那一颗量起。</summary>
        public readonly Vector3 Center;
        /// <summary>这一片有几格高。</summary>
        public readonly int Height;
    }

    /// <summary>
    /// 棋子画面里的一件事，和 <see cref="PieceView"/> 挂在同一个物体上，一种只挂一个。棋盘播到哪个时刻就调用哪个方法，只重写用得到的。
    /// <para>核心先算完一整步，画面才开始播，所以这里不能去读局面，要用的数据都从参数里来。</para>
    /// </summary>
    [RequireComponent(typeof(PieceView))]
    public abstract class PieceViewPart : MonoBehaviour
    {
        protected PieceView View { get; private set; }

        internal void Attach(PieceView view)
        {
            View = view;
            OnAttached();
        }

        /// <summary>棋子有它要表现的数据组件。</summary>
        internal bool Serves(PieceDef piece)
        {
            var view = GetType().GetCustomAttribute<ViewOfAttribute>();
            return view == null || piece.Components.Values.Any(value => value.Type.Type == view.Component);
        }

        /// <summary>这种棋子用不上的那几格，编辑器里不显示。写字段的名字。</summary>
        public virtual string[] UnusedBy(PieceDef piece) => Array.Empty<string>();

        /// <summary>只在刚创建时调用一次，适合登记动画。</summary>
        protected virtual void OnAttached() { }

        /// <summary>上场。棋子物体会重复使用，每次上场都要把上一次的样子换掉。</summary>
        /// <param name="health">还有几点血，没有血量的是 0。</param>
        public virtual void OnShow(PieceDef piece, Traits traits, int health) { }
        /// <summary>直接出现在格子里，例如合成出来的。在 <see cref="OnShow"/> 之后；开局摆好的和从上面掉下来的没有这一步。</summary>
        public virtual void OnMade() { }
        /// <summary>两颗组合成了它，在 <see cref="OnMade"/> 以后。</summary>
        /// <param name="used">用掉的那颗是横的还是竖的，都不分方向就是没有。</param>
        /// <param name="across">左右换的是横，上下换的是竖。</param>
        public virtual void OnCombined(Axes used, Axes across) { }
        public virtual void OnSwap(Vector3 direction) { }
        /// <summary>对面的棋子换不动。</summary>
        public virtual void OnBlocked(Vector3 direction) { }
        public virtual void OnDrop() { }
        public virtual void OnLand() { }
        /// <summary>挨了一下，没有死。</summary>
        /// <param name="left">还剩几点血。是 0 的，打空了还留着。</param>
        public virtual void OnHurt(int left, FxPool fx) { }
        /// <param name="health">回完以后有几点血。</param>
        public virtual void OnHealed(int health) { }
        /// <summary>还是这种棋子，换了一种颜色。</summary>
        /// <param name="traits">换完以后的颜色和方向。</param>
        public virtual void OnRecolored(Traits traits) { }
        /// <summary>里面藏着东西，或者空了。上场时紧跟在 <see cref="OnShow"/> 后面也说一次，没有说就是空的。</summary>
        /// <param name="opening">是上场时说的那一次。</param>
        public virtual void OnFilled(bool full, bool opening) { }
        /// <summary>回血、换色、藏东西这些，紧跟在说它们各自变成什么样的那一条后面。</summary>
        /// <param name="way">里面的跑走时，往哪边跑；别的都没有。</param>
        public virtual void OnChanged(ChangeKind kind, Directions way, FxPool fx) { }
        /// <summary>和旁边的怎么连着。上场以后说一次，旁边的有变动再说。只有外观要看旁边的，和链条里的才说。</summary>
        public virtual void OnJoined(Joined joined) { }
        /// <summary>自己是链条的头，最末一节开始往回缩。</summary>
        public virtual void OnShortened(FxPool fx) { }
        /// <summary>被别的放出来，已经上场，开始飞过去。</summary>
        /// <param name="flies">是飞过去的，不是在原地变大，也不是从旁边长过来。</param>
        public virtual void OnReleased(bool flies, float seconds, FxPool fx) { }
        /// <summary>飞到了。在 <see cref="OnLand"/> 之后。</summary>
        public virtual void OnReleaseLanded(FxPool fx) { }
        /// <summary>搬到别的格，不是玩家换的，也不是下落。</summary>
        /// <param name="direction">往哪边，y 向上。</param>
        public virtual void OnMove(Vector3 direction, float skipped, FxPool fx) { }
        /// <summary>搬到了。</summary>
        public virtual void OnArrived(FxPool fx) { }
        /// <summary>要变成别的棋子了，开始演之前的那一段。</summary>
        public virtual void OnTurning(FxPool fx) { }
        /// <summary>每种颜色还剩几次。在 <see cref="OnShow"/> 之后说一次，没有说就是不知道。</summary>
        /// <param name="left">null 是没有次数，或者还没定。</param>
        public virtual void OnColorsLeft(ColorCounts? left) { }
        /// <summary>挨的这一下用掉了一次颜色，这种颜色还剩 <paramref name="left"/> 次。紧跟在 <see cref="OnHurt"/> 后面，打死的那一下也有。</summary>
        public virtual void OnColorSpent(Colors color, int left) { }
        /// <summary>它这一组要收集什么。开局时说一次，在 <see cref="OnShow"/> 之后；没有说就是没有要求。</summary>
        /// <param name="left">每一条还差几个。</param>
        /// <param name="place">牌子挂在哪里；null 是挂在同一片的别的棋子上。</param>
        public virtual void OnGoal(IReadOnlyList<Collect> collects, IReadOnlyList<int> left, GoalPlace? place) { }
        /// <summary>它这一组收集到了，第 <paramref name="line"/> 条还差 <paramref name="left"/> 个。</summary>
        public virtual void OnCollected(int line, int left, FxPool fx) { }
        /// <summary>死亡之前要先演一段的，演多久，演完才算死亡；没有就是 0。在预制体上也会问，这时 <see cref="View"/> 是空的。</summary>
        public virtual float SecondsBeforeDying(FxPool fx) => 0f;
        /// <summary>开始演死亡之前的那一段。</summary>
        /// <param name="hit">挨打的就是它，不是跟着别的一起死亡的。</param>
        public virtual void OnDying(bool hit, FxPool fx) { }
        /// <summary>死亡。放了特效就返回 true，棋子立刻不见；否则由棋盘缩小它。</summary>
        public virtual bool OnDied(FxPool fx) => false;

        /// <summary>开局前给特效备几份。在预制体上调用，这时 <see cref="View"/> 还是空的。</summary>
        public virtual void PrepareFx(FxPool fx, int each) { }
    }
}
