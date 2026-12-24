using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Match3.Ecs
{
    /// <summary>组件上的一个参数。</summary>
    public sealed class ComponentField
    {
        internal ComponentField(FieldInfo info, FieldAttribute attribute)
        {
            Info = info;
            Name = attribute.Name;
            Min = attribute.Min;
            Max = attribute.Max;
            One = attribute.One;
            Except = attribute.Except;
            Optional = attribute.Optional;
            blank = Activator.CreateInstance(info.FieldType);
        }

        readonly object blank;

        public string Name { get; }
        /// <summary>代码里的字段名，编辑器用它找到要改的数据。</summary>
        public string MemberName => Info.Name;
        public Type Type => Info.FieldType;
        public int Min { get; }
        public int Max { get; }
        /// <summary>可以多选的枚举，在这里只能选一个。</summary>
        public bool One { get; }
        /// <summary>枚举里不能在这里选的那一项。−1 就是都能选。</summary>
        public int Except { get; }
        /// <summary>内容文件里可以不写，不写就是 0、否、空。</summary>
        public bool Optional { get; }
        FieldInfo Info { get; }

        /// <summary><paramref name="component"/> 是装箱的组件，直接改它。</summary>
        public void Set(object component, object value) => Info.SetValue(component, value);
        public object Get(object component) => Info.GetValue(component);
        /// <summary>写文件时不用写出来：可以省略，又正好是默认值。</summary>
        public bool IsOmitted(object component) => Optional && Get(component).Equals(blank);
    }

    /// <summary>组件上可以逐个单独设的一项开局状态，见 <see cref="OpeningAttribute"/>。</summary>
    public sealed class OpeningField
    {
        readonly FieldInfo info, limit;
        readonly int[] choices;   // 枚举能选的那些

        internal OpeningField(FieldInfo info, OpeningAttribute attribute)
        {
            this.info = info;
            Name = attribute.Name;
            Otherwise = attribute.Otherwise;
            string where = info.DeclaringType.Name + "." + info.Name + " 的 [Opening] ";
            var own = Activator.CreateInstance(Type) as IOpeningValue;
            if (Type.IsEnum) choices = Labels.Of(Type).Select(label => label.Value).ToArray();
            else if (Type != typeof(int) && own == null) throw new ArgumentException(where + "只能标在 int、枚举，或者实现了 IOpeningValue 的结构上。");
            if (attribute.Limit == null) return;
            var limitType = own == null ? Type : own.LimitType;
            limit = info.DeclaringType.GetField(attribute.Limit);
            if (limit == null || limit.FieldType != limitType || limit.GetCustomAttribute<FieldAttribute>() == null)
                throw new ArgumentException(where + "要写一个 " + limitType.Name + " 类型的参数当限制。");
        }

        public string Name { get; }
        /// <summary>没有单独设时是什么样。</summary>
        public string Otherwise { get; }
        /// <summary>int、枚举，或者一个 <see cref="IOpeningValue"/>。</summary>
        public Type Type => info.FieldType;
        /// <summary>它在哪个组件上。</summary>
        public ComponentType Component { get; internal set; }

        /// <summary>管着它的参数在这个组件上是多少，没有限制就是 null。整数是最大能设多少，枚举是能选的那几位。</summary>
        public object LimitOf(object component) => limit?.GetValue(component);

        /// <summary>参数是这样的组件，能不能设成 <paramref name="value"/>。</summary>
        /// <param name="value">类型和 <see cref="Type"/> 一样；枚举也可以给数字。</param>
        public bool Allows(object component, object value)
        {
            object most = LimitOf(component);
            if (value is IOpeningValue own) return own.Fits(most);
            int number = (int)value;
            if (Type == typeof(int)) return number >= 1 && (most == null || number <= (int)most);
            return Array.IndexOf(choices, number) >= 0 && (most == null || (number & ~(int)most) == 0);
        }

        /// <summary><paramref name="component"/> 是装箱的组件，直接改它。</summary>
        internal void Set(object component, object value) => info.SetValue(component, value);
    }

    /// <summary>单独设的一项开局状态，和它的值。</summary>
    public readonly struct Opening
    {
        readonly Opening[] inner;

        /// <param name="value">类型和 <see cref="OpeningField.Type"/> 一样；枚举也可以给数字。</param>
        /// <param name="inner">见 <see cref="Inner"/>。</param>
        public Opening(OpeningField field, object value, params Opening[] inner)
        {
            Field = field;
            Value = value is int number && field.Type.IsEnum ? Enum.ToObject(field.Type, number) : value;
            this.inner = inner;
        }

        public readonly OpeningField Field;
        /// <summary>装箱的值，类型就是 <see cref="OpeningField.Type"/>。int 和枚举都能直接转成 <c>(int)</c>。</summary>
        public readonly object Value;
        /// <summary>值选的是另一种实体时，那一个自己单独设的几项。组件里存不下，要用的系统到这里取。</summary>
        public IReadOnlyList<Opening> Inner => inner ?? Array.Empty<Opening>();
    }

    /// <summary>一种组件的说明：名字、参数、依赖。读内容文件和编辑器画卡片都靠它。</summary>
    public abstract class ComponentType
    {
        protected ComponentType(Type type, ComponentAttribute attribute, int index, IReadOnlyList<ComponentField> fields, IReadOnlyList<OpeningField> openings, IReadOnlyList<ComponentType> requires)
        {
            Type = type;
            Name = attribute.Name;
            About = attribute.About;
            Index = index;
            Bit = 1UL << index;
            Fields = fields;
            Openings = openings;
            foreach (var opening in openings) opening.Component = this;
            Requires = requires;
        }

        public Type Type { get; }
        public string Name { get; }
        /// <summary>一句话说清它的作用，给编辑器显示。</summary>
        public string About { get; }
        /// <summary>登记的先后。遍历和校验码都按它排。</summary>
        public int Index { get; }
        internal ulong Bit { get; }
        public IReadOnlyList<ComponentField> Fields { get; }
        /// <summary>可以逐个单独设的开局状态。</summary>
        public IReadOnlyList<OpeningField> Openings { get; }
        public IReadOnlyList<ComponentType> Requires { get; }

        /// <summary>一份全空的组件，装箱后可以用 <see cref="ComponentField.Set"/> 逐个填参数。</summary>
        public abstract object NewBoxed();
        /// <summary>把填好的组件变成可以放进 <see cref="Blueprint"/> 的值。</summary>
        public abstract ComponentValue ToValue(object boxed);

        internal abstract int TypeId { get; }
        internal abstract Pool NewPool(int capacity);
        public override string ToString() => Name;
    }

    sealed class ComponentType<T> : ComponentType where T : unmanaged
    {
        internal ComponentType(ComponentAttribute attribute, int index, IReadOnlyList<ComponentField> fields, IReadOnlyList<OpeningField> openings, IReadOnlyList<ComponentType> requires)
            : base(typeof(T), attribute, index, fields, openings, requires)
        {
            // 每次只填一个 int，看哪个字段变了，就知道它属于谁。
            var one = new T[1];
            var ints = MemoryMarshal.Cast<T, int>(one);
            Optional = new bool[ints.Length];
            for (int i = 0; i < ints.Length; i++)
            {
                ints[i] = 1;
                Optional[i] = IsOptional(one[0], default(T));
                ints[i] = 0;
            }
        }

        static bool IsOptional(object one, object blank)
        {
            if (one is int || one is Enum) return false;
            foreach (var info in ComponentSet.InstanceFields(one.GetType()))
            {
                object value = info.GetValue(one), none = info.GetValue(blank);
                if (value.Equals(none)) continue;
                return info.GetCustomAttribute<FieldAttribute>()?.Optional == true || info.IsDefined(typeof(AddedLaterAttribute)) || IsOptional(value, none);
            }
            return false;
        }

        /// <summary>组件里的第几个 int 属于可省略的参数，或者标了 <see cref="AddedLaterAttribute"/>。</summary>
        internal readonly bool[] Optional;

        public override object NewBoxed() => default(T);
        public override ComponentValue ToValue(object boxed) => new ComponentValue<T>(this, (T)boxed);
        internal override int TypeId => TypeId<T>.Value;
        internal override Pool NewPool(int capacity) => new Pool<T>(this, capacity);
    }

    /// <summary>每种组件类型一个进程内的编号，只用来快速找到存放它的地方；先后不定，不能参与任何结果。</summary>
    static class TypeId<T>
    {
        public static readonly int Value = TypeIds.Next();
    }

    static class TypeIds
    {
        static int count;
        public static int Next() => System.Threading.Interlocked.Increment(ref count) - 1;
    }

    /// <summary>
    /// 一套登记好的组件。登记的顺序是固定的，被依赖的先登记。
    /// <para>组件的字段只能是 int、int 枚举，或由它们组成的结构：这样没有浮点数，内存里也没有空隙，
    /// 校验码可以直接按内容算，不用每个组件自己写。</para>
    /// </summary>
    public sealed class ComponentSet
    {
        const int MaxTypes = 64;
        readonly List<ComponentType> types = new List<ComponentType>();

        public IReadOnlyList<ComponentType> Types => types;

        public ComponentSet Add<T>() where T : unmanaged
        {
            var type = typeof(T);
            var attribute = type.GetCustomAttribute<ComponentAttribute>()
                ?? throw new ArgumentException(type.Name + " 没有标 [Component]。");
            if (types.Count == MaxTypes) throw new InvalidOperationException("组件最多 " + MaxTypes + " 种。");
            if (Find(attribute.Name) != null || Find(type) != null) throw new ArgumentException("组件重复登记：" + attribute.Name);
            CheckLayout<T>();

            var fields = new List<ComponentField>();
            var openings = new List<OpeningField>();
            foreach (var info in InstanceFields(type))
            {
                var field = info.GetCustomAttribute<FieldAttribute>();
                if (field != null) fields.Add(new ComponentField(info, field));
                var opening = info.GetCustomAttribute<OpeningAttribute>();
                if (opening == null) continue;
                if (FindOpening(opening.Name) != null) throw new ArgumentException("开局状态重名：" + opening.Name);
                openings.Add(new OpeningField(info, opening));
            }

            var requires = new List<ComponentType>();
            var needed = type.GetCustomAttribute<RequiresAttribute>();
            if (needed != null)
                foreach (var other in needed.Components)
                    requires.Add(Find(other) ?? throw new ArgumentException(attribute.Name + " 依赖的 " + other.Name + " 要先登记。"));

            types.Add(new ComponentType<T>(attribute, types.Count, fields, openings, requires));
            return this;
        }

        public ComponentType Find(string name)
        {
            foreach (var type in types) if (type.Name == name) return type;
            return null;
        }

        public ComponentType Find(Type type)
        {
            foreach (var known in types) if (known.Type == type) return known;
            return null;
        }

        /// <summary>按名字找一项开局状态，没有就是 null。</summary>
        public OpeningField FindOpening(string name)
        {
            foreach (var type in types)
                foreach (var opening in type.Openings) if (opening.Name == name) return opening;
            return null;
        }

        public ComponentType Get<T>() where T : unmanaged
            => Find(typeof(T)) ?? throw new ArgumentException("组件没有登记：" + typeof(T).Name);

        /// <summary>一个组件连同它的参数，用来拼 <see cref="Blueprint"/>。</summary>
        public ComponentValue Value<T>(T value = default) where T : unmanaged => new ComponentValue<T>(Get<T>(), value);

        static void CheckLayout<T>() where T : unmanaged
        {
            int ints = CountInts(typeof(T), typeof(T).Name);
            if (ints == 0) return;   // 没有字段的组件只看有没有
            var one = new T[1];
            if (MemoryMarshal.AsBytes<T>(one).Length != ints * sizeof(int))
                throw new ArgumentException(typeof(T).Name + " 的内存布局有空隙，不能用来算校验码。");
        }

        static int CountInts(Type type, string path)
        {
            if (type == typeof(int)) return 1;
            if (type.IsEnum && Enum.GetUnderlyingType(type) == typeof(int)) return 1;
            if (type.IsPrimitive || type.IsEnum || type.IsPointer || !type.IsValueType)
                throw new ArgumentException(path + " 的类型是 " + type.Name + "；组件里只能用 int、int 枚举，或由它们组成的结构。");
            int count = 0;
            foreach (var field in InstanceFields(type)) count += CountInts(field.FieldType, path + "." + field.Name);
            return count;
        }

        internal static FieldInfo[] InstanceFields(Type type)
            => type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    }
}
