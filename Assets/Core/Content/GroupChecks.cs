using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>关卡里的一组一组配得对不对。只有一颗一颗摆好、编好组号以后才看得出来，所以不能在读棋子时查。</summary>
    static class GroupChecks
    {
        /// <param name="all">关卡里的每一颗，连同里面装着的。</param>
        public static void Run(IReadOnlyList<(int Piece, IReadOnlyList<Opening> Openings)> all, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            foreach (var group in all.GroupBy(one => GroupOf(one.Openings)).Where(group => group.Key != 0).OrderBy(group => group.Key))
            {
                var kinds = group.Select(one => one.Piece).Distinct().ToList();
                foreach (int piece in kinds)
                    if (pieces[piece].Components.TryGet(out ClearTogether together) && together.When == ClearWhen.KindGone && !kinds.Contains(together.Kind.Index))
                        error("组号 " + group.Key + " 里有" + pieces[piece].Name + "，却没有" + pieces[together.Kind.Index].Name + "，它永远不会消除。加上一颗，或者去掉" + pieces[piece].Name + "的组号");
            }
        }

        /// <summary>单独设的组号，没有设就是 0。</summary>
        static int GroupOf(IReadOnlyList<Opening> openings)
            => openings.Where(opening => opening.Field.Component.Type == typeof(PieceGroup)).Select(opening => (int)opening.Value).FirstOrDefault();
    }
}
