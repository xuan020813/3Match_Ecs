using System.Collections.Generic;

namespace Match3.Ecs
{
    /// <summary>一个组件连同它的参数。</summary>
    public abstract class ComponentValue
    {
        protected ComponentValue(ComponentType type) { Type = type; }
        public ComponentType Type { get; }
        public abstract object Boxed { get; }
        internal abstract void Write(World world, Entity entity);
    }

    sealed class ComponentValue<T> : ComponentValue where T : unmanaged
    {
        readonly T value;
        internal ComponentValue(ComponentType type, T value) : base(type) { this.value = value; }
        public override object Boxed => value;
        internal override void Write(World world, Entity entity) => world.Set(entity, value);
    }

    /// <summary>一张组件清单：照着它可以造出任意多个一样的实体。造好以后不再改变，可以多局共用。</summary>
    public sealed class Blueprint
    {
        readonly ComponentValue[] values;

        public Blueprint(IEnumerable<ComponentValue> values)
        {
            var list = new List<ComponentValue>(values);
            list.Sort((a, b) => a.Type.Index.CompareTo(b.Type.Index));
            this.values = list.ToArray();
            for (int i = 1; i < this.values.Length; i++)
                if (this.values[i].Type == this.values[i - 1].Type)
                    throw new System.ArgumentException("组件写了两遍：" + this.values[i].Type.Name);
        }

        public Blueprint(params ComponentValue[] values) : this((IEnumerable<ComponentValue>)values) { }

        public IReadOnlyList<ComponentValue> Values => values;

        public bool Has(ComponentType type) => Find(type) != null;

        public bool TryGet<T>(out T value) where T : unmanaged
        {
            foreach (var item in values)
                if (item.Type.Type == typeof(T)) { value = (T)item.Boxed; return true; }   // 先看类型：Boxed 每读一次都要分配
            value = default;
            return false;
        }

        /// <summary>清单里谁缺了它依赖的组件。</summary>
        public IEnumerable<(ComponentType Component, ComponentType Missing)> MissingRequirements()
        {
            foreach (var item in values)
                foreach (var needed in item.Type.Requires)
                    if (!Has(needed)) yield return (item.Type, needed);
        }

        /// <summary>这一项能不能设成这样：要有那个组件，值也在它的限制里。</summary>
        public bool Allows(Opening opening)
        {
            var item = Find(opening.Field.Component);
            return item != null && opening.Field.Allows(item.Boxed, opening.Value);
        }

        /// <summary>单独设好几项开局状态的一份。没有那个组件的跳过；值在不在限制里不管，要先用 <see cref="Allows"/> 问过。</summary>
        public Blueprint With(IReadOnlyList<Opening> openings)
        {
            if (openings.Count == 0) return this;
            var changed = new List<ComponentValue>(values);
            foreach (var opening in openings)
            {
                int at = changed.FindIndex(item => item.Type == opening.Field.Component);
                if (at < 0) continue;
                object component = changed[at].Boxed;   // 每次都是新装箱的，改它不影响原来那份
                opening.Field.Set(component, opening.Value);
                changed[at] = changed[at].Type.ToValue(component);
            }
            return new Blueprint(changed);
        }

        ComponentValue Find(ComponentType type)
        {
            foreach (var item in values) if (item.Type == type) return item;
            return null;
        }

        internal void Write(World world, Entity entity)
        {
            for (int i = 0; i < values.Length; i++) values[i].Write(world, entity);
        }
    }
}
