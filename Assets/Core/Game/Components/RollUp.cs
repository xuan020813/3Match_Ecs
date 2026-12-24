using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>
    /// 组号相同又上下左右连在一起的是一片，没有连着的各算各的一片。没有组号的，一颗就是一片。
    /// 挨打收掉的是一排，不是血量，所以「血量」要勾「不扣血」。
    /// </summary>
    [Serializable, Component("整片收起", "该组件允许棋子和挨着的同组连成一片：打到哪一颗，都是整片最下面的一排一起消除，别的不动。同一次攻击打中几颗都只收一排。"), Requires(typeof(Health), typeof(PieceGroup))]
    public struct RollUp { }
}
