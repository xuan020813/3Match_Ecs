using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 外面这一颗叫壳。里面那一颗在开局时就照它自己的设置造好了，只是不在棋盘上（<see cref="Unit.OnBoard"/>），壳死亡才放到壳的那一格。
    /// 没露出来以前打不到它，换不动，不会掉，也没有东西能掉进这一格。壳离场时它跟着离场。
    /// </summary>
    [Serializable, Component("内含物", "该组件允许棋子里面装着另一颗棋子，自己被消除后，里面的在原地出现。")]
    public struct Container
    {
        [Field("能装哪几种")] public PieceSet Allowed;
        /// <summary>
        /// 里面是可匹配的，就和旁边同色的照样能连，彩球也看得见它；挨打的是壳，壳不吃「匹配」就留着。
        /// 不勾就当里面没有东西。寻路不管勾没勾，都只看壳。
        /// </summary>
        [Field("里面的参与匹配")] public YesNo Matches;
        [Field("没设就随机", Optional = true)] public YesNo Random;
        [NonSerialized, Opening("里面装着", nameof(Allowed), "空的，勾了「没设就随机」的随机装一种")] public PieceRef Piece;
        /// <summary>里面那一颗，空的就是 None。</summary>
        [NonSerialized] public Entity Held;
    }
}
