using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 只看那一格最上面是什么：没有被盖住的普通棋子，消掉它，旁边四格各受一次溅射，和匹配到它一样；没有被盖住、带「触发」的，像点了它一样触发；
    /// 别的都只打这一格，一次 1 点爆炸伤害。
    /// </summary>
    [Serializable, Component("敲一下")]
    public struct Knock { }

    /// <summary>和没有能走的时候自动洗牌一样，见 <see cref="ShuffleSystem"/>。</summary>
    [Serializable, Component("洗牌")]
    public struct Reshuffle { }

    /// <summary>两颗直接换位置，消不掉也不换回。交换时触发、组合都不会发生。</summary>
    [Serializable, Component("自由交换")]
    public struct FreeSwap { }

    /// <summary>
    /// 道具能有哪些效果。「爆炸」「彩球」就是棋子的那两个组件，不过道具没有血量，不看它们依赖谁。
    /// 有好几个时，照这里的先后发动，全部排好再一起结算。
    /// </summary>
    public static class BoosterEffects
    {
        static readonly ComponentSet Own = new ComponentSet().Add<Knock>().Add<Reshuffle>().Add<FreeSwap>();

        static readonly (ComponentType Type, BoosterPick Pick, string About)[] Known =
        {
            (Own.Get<Knock>(), BoosterPick.Cell, "普通棋子：消掉，旁边四格各受一次溅射。带「触发」的：像点它一样触发。别的：只打这一格一下。"),
            (GameComponents.All.Get<Explosion>(), BoosterPick.Cell, "以选的那一格为中心，对范围内每一格造成爆炸伤害。"),
            (GameComponents.All.Get<ColorBall>(), BoosterPick.Cell, "和选的那一颗同色的全部消掉，邻格受溅射；被盖住的只打掉盖着它的。"),
            (Own.Get<Reshuffle>(), BoosterPick.None, "普通棋子在它们自己占的格子里重新排一遍，洗完一定有能走的。洗不出来就用不了。"),
            (Own.Get<FreeSwap>(), BoosterPick.Pair, "挨着的两颗直接换，消不掉也不换回。带「触发」的也只换位置，不触发、不组合。"),
        };

        /// <summary>照编辑器里的先后。</summary>
        public static readonly IReadOnlyList<ComponentType> All = Known.Select(one => one.Type).ToArray();

        public static ComponentType Find(string name) => All.FirstOrDefault(type => type.Name == name);

        /// <summary>这种效果要怎么选才用得上。</summary>
        public static BoosterPick PickOf(ComponentType effect) => Of(effect).Pick;

        /// <summary>一句话说清它在道具上做什么，给编辑器显示。</summary>
        public static string AboutOf(ComponentType effect) => Of(effect).About;

        static (ComponentType Type, BoosterPick Pick, string About) Of(ComponentType effect) => Known.First(one => one.Type == effect);

        /// <summary>棋子的组件，或者只有道具才有的效果，按类型找它的说明。</summary>
        public static ComponentType TypeOf(Type type) => GameComponents.All.Find(type) ?? Own.Find(type) ?? throw new ArgumentException("组件没有登记：" + type.Name);

        public static ComponentValue Value<T>(T value = default) where T : unmanaged => TypeOf(typeof(T)).ToValue(value);
    }
}
