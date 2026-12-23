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
                if (item.Boxed is T found) { value = found; return true; }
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
