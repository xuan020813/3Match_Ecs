using System;
using System.Collections.Generic;
using System.Reflection;

namespace Match3.Ecs
{
    /// <summary>
    /// 标出一个组件，并给出它的名字。内容文件和编辑器里用的都是这个名字，所以改名要连内容文件一起改。
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class ComponentAttribute : Attribute
    {
        public ComponentAttribute(string name, string about = "") { Name = name; About = about; }
        public string Name { get; }
        /// <summary>一句话说清它的作用，写给策划看，只在编辑器里显示。</summary>
        public string About { get; }
    }

    /// <summary>这个组件依赖的其他组件，缺了就不成立。</summary>
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class RequiresAttribute : Attribute
    {
        public RequiresAttribute(params Type[] components) { Components = components; }
        public Type[] Components { get; }
    }

    /// <summary>
    /// 组件上由人来填的参数。没有标这个的字段是运行时状态（例如当前血量），不出现在内容文件和编辑器里。
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class FieldAttribute : Attribute
    {
        public FieldAttribute(string name) { Name = name; }
        public string Name { get; }
        /// <summary>整数参数的取值范围，两端都包含。</summary>
        public int Min { get; set; } = int.MinValue;
        public int Max { get; set; } = int.MaxValue;
        /// <summary>这种枚举平常可以多选，在这里只能选一个。</summary>
        public bool One { get; set; }
        /// <summary>枚举里不能在这里选的那一项。不写就是都能选。</summary>
        public int Except { get; set; } = Labels.All;
        /// <summary>
        /// 内容文件里可以不写，那就是 0、否、空。给已有的组件加参数时都要标：旧的文件照样读得进，
        /// 是默认值时不写出来，也不算进校验码，所以旧的内容、版本号和录像都不变。
        /// </summary>
        public bool Optional { get; set; }
    }

    /// <summary>
    /// 参数的类型是自己的结构时，标在后来才给它加的字段上：是 0 就不算进校验码，所以没有用到它的，旧的录像不变。
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class AddedLaterAttribute : Attribute { }

    /// <summary>
    /// 标在运行时状态上：同一种的每一个，开始时可以单独设这一项。没有单独设的，照平常由系统填。
    /// 可以是 int，不小于 1；枚举，从标了名字的里面选一个；或者实现了 <see cref="IOpeningValue"/> 的结构。
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class OpeningAttribute : Attribute
    {
        /// <param name="limit">同一个组件里的哪个参数管着它：整数是上限，枚举是可以选哪些，结构见 <see cref="IOpeningValue.LimitType"/>。</param>
        /// <param name="otherwise">没有单独设时是什么样，写给策划看。</param>
        public OpeningAttribute(string name, string limit, string otherwise) { Name = name; Limit = limit; Otherwise = otherwise; }
        /// <summary>没有参数管着它，怎么设都行。</summary>
        public OpeningAttribute(string name, string otherwise) : this(name, null, otherwise) { }
        /// <summary>内容文件和编辑器里都用这个名字，全部组件里不能重复。</summary>
        public string Name { get; }
        public string Limit { get; }
        public string Otherwise { get; }
    }

    /// <summary>可以单独设的状态，不是 int 也不是枚举的，由它自己说能不能这样设。</summary>
    public interface IOpeningValue
    {
        /// <summary>管着它的参数是什么类型。</summary>
        Type LimitType { get; }
        /// <param name="limit">管着它的参数，没有就是 null。</param>
        bool Fits(object limit);
    }

    /// <summary>枚举选项的名字，用在内容文件和编辑器里；也可以标在画面组件和它的参数上，只给编辑器显示。</summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Class)]
    public sealed class LabelAttribute : Attribute
    {
        public LabelAttribute(string name, string about = "") { Name = name; About = about; }
        public string Name { get; }
        /// <summary>一句话说清选它会怎样，只在编辑器里显示。</summary>
        public string About { get; }
    }

    public static class Labels
    {
        /// <summary>给 <c>except</c>：哪一项都不去掉。</summary>
        public const int All = int.MinValue;

        /// <summary>枚举里标了名字的选项，按代码里的先后，去掉 <paramref name="except"/> 那一项。</summary>
        public static List<(string Name, int Value)> Of(Type type, int except = All)
        {
            var result = new List<(string, int)>();
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var label = field.GetCustomAttribute<LabelAttribute>();
                if (label != null && (int)field.GetValue(null) != except) result.Add((label.Name, (int)field.GetValue(null)));
            }
            return result;
        }

        /// <summary>某个选项的说明，没有写就是空的。</summary>
        public static string AboutOf(Type type, int value)
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
                if ((int)field.GetValue(null) == value) return field.GetCustomAttribute<LabelAttribute>()?.About ?? "";
            return "";
        }
    }
}
