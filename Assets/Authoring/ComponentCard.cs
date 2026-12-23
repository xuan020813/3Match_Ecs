using System;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>棋子资产上的一张组件卡片。每种组件在 Cards 目录下有一个自己的文件，面板也写在那里。</summary>
    [Serializable]
    public abstract class ComponentCard
    {
        /// <summary>子类里存参数的字段名，面板靠它找到数据。</summary>
        internal const string ValueField = "value";

        public abstract ComponentType Component { get; }
        public abstract ComponentValue ToValue();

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

        public sealed override ComponentType Component => GameComponents.All.Get<T>();
        public sealed override ComponentValue ToValue() => GameComponents.All.Value(value);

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
