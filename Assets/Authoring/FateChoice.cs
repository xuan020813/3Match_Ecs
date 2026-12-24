using System;
using Match3.Ecs;
using Match3.Game;
using UnityEngine;

namespace Match3.Authoring
{
    /// <summary>卡片上怎么存 <see cref="Fate"/>：组件里写的是第几个棋子，只有运行时才有，这里存的是选的那个棋子资产。</summary>
    [Serializable]
    public struct FateChoice
    {
        public enum Kinds
        {
            [Label(Fate.StaysName)] Stays,
            [Label(Fate.LeavesName)] Leaves,
            [Label("某种棋子")] Turns,
        }

        [SerializeField] Kinds kind;
        [SerializeField] PieceAsset into;

        public bool Turns => kind == Kinds.Turns;
        /// <summary>变成哪一种。没有选「某种棋子」时用不到。</summary>
        public PieceAsset Into => into;

        public Fate ToFate(Func<PieceAsset, PieceRef> find) => kind == Kinds.Leaves ? Fate.Leaves : kind == Kinds.Turns ? Fate.Turns(find(into)) : Fate.Stays;
    }
}
