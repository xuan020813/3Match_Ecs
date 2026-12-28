using System;
using System.Collections.Generic;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>棋子或道具资产上的一张组件卡片。每种组件在 Cards 目录下有一个自己的文件，面板也写在那里。</summary>
    [Serializable]
    public abstract class ComponentCard
    {
        /// <summary>子类里存参数的字段名，面板靠它找到数据。</summary>
        internal const string ValueField = "value";

        public abstract ComponentType Component { get; }
        /// <param name="pieces">参数里选的棋子，变成它在这里排第几个。不在里面的当作没有选。</param>
        public abstract ComponentValue ToValue(IReadOnlyList<PieceAsset> pieces);

        /// <summary>参数里选的别的棋子，没有选的是 null。</summary>
        public virtual IEnumerable<PieceAsset> References => Array.Empty<PieceAsset>();

#if UNITY_EDITOR
        /// <summary>画参数。不重写就按 [Field] 逐个画；没有参数的组件什么也不画。</summary>
        public virtual void DrawInspector(CardGui gui) => gui.AllFields();

        /// <summary>给组件配一张新卡片，参数先填好能用的。</summary>
        public static ComponentCard New(ComponentType component)
        {
            foreach (var type in UnityEditor.TypeCache.GetTypesDerivedFrom<ComponentCard>())
            {
                if (type.IsAbstract) continue;
                var card = (ComponentCard)Activator.CreateInstance(type);
                if (card.Component != component) continue;
                card.Reset();
                return card;
            }
            throw new InvalidOperationException("组件「" + component.Name + "」还没有卡片，要在 Assets/Authoring/Cards 下写一个。");
        }

        protected abstract void Reset();
#endif
    }

    [Serializable]
    public abstract class ComponentCard<T> : ComponentCard where T : unmanaged
    {
        [SerializeField] T value;

        /// <summary>面板上填的。选棋子的不在里面，见 <see cref="Resolve"/>。</summary>
        protected T Value => value;

        public sealed override ComponentType Component => BoosterEffects.TypeOf(typeof(T));
        public sealed override ComponentValue ToValue(IReadOnlyList<PieceAsset> pieces) => BoosterEffects.Value(Resolve(value, piece => PieceRef.To(IndexOf(pieces, piece))));

        /// <summary>参数里有选棋子的，或者有时用不到的，才要重写：卡片上存的是资产，用 <paramref name="find"/> 换成组件认识的，填进 <paramref name="value"/>；用不到的清空，导出时就不写。</summary>
        protected virtual T Resolve(T value, Func<PieceAsset, PieceRef> find) => value;

        static int IndexOf(IReadOnlyList<PieceAsset> pieces, PieceAsset piece)
        {
            for (int i = 0; piece != null && pieces != null && i < pieces.Count; i++) if (pieces[i] == piece) return i;
            return -1;
        }

#if UNITY_EDITOR
        protected sealed override void Reset() => value = Blank;

        /// <summary>新卡片里先填什么。不重写就是整数取允许的最小值，其余取第一个选项。</summary>
        protected virtual T Blank
        {
            get
            {
                object boxed = default(T);
                foreach (var field in Component.Fields)
                    if (field.Type == typeof(int) && field.Min > int.MinValue) field.Set(boxed, field.Min);
                return (T)boxed;
            }
        }
#endif
    }
}
