using System;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>这个画面组件表现的是哪个数据组件。编辑器靠它提示预制体上还缺什么。</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ViewOfAttribute : Attribute
    {
        public ViewOfAttribute(Type component) { Component = component; }
        public Type Component { get; }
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

        /// <summary>只在刚创建时调用一次，适合登记动画。</summary>
        protected virtual void OnAttached() { }

        /// <summary>上场。棋子物体会重复使用，每次上场都要把上一次的样子换掉。</summary>
        public virtual void OnShow(PieceDef piece, Colors color) { }
        /// <summary>直接出现在格子里，例如合成出来的。在 <see cref="OnShow"/> 之后；开局摆好的和从上面掉下来的没有这一步。</summary>
        public virtual void OnMade() { }
        public virtual void OnSwap(Vector3 direction) { }
        /// <summary>对面的棋子换不动。</summary>
        public virtual void OnBlocked(Vector3 direction) { }
        public virtual void OnDrop() { }
        public virtual void OnLand() { }
        /// <summary>死亡。放了特效就返回 true，棋子立刻不见；否则由棋盘缩小它。</summary>
        public virtual bool OnDied(FxPool fx) => false;

        /// <summary>开局前给特效备几份。在预制体上调用，这时 <see cref="View"/> 还是空的。</summary>
        public virtual void PrepareFx(FxPool fx, int each) { }
    }
}
