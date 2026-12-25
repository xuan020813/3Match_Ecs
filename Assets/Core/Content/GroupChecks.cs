using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>关卡里的一组一组配得对不对。要一颗一颗摆好、编好组号以后才看得出来，所以不能在读棋子时查。</summary>
    static class GroupChecks
    {
        /// <param name="all">关卡里的每一颗，连同里面装着的。</param>
        public static void Run(LevelDef level, IReadOnlyList<(int Piece, IReadOnlyList<Opening> Openings)> all, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            foreach (var group in all.GroupBy(one => GroupOf(one.Openings)).Where(group => group.Key != 0).OrderBy(group => group.Key))
            {
                var kinds = group.Select(one => one.Piece).Distinct().ToList();
                foreach (int piece in kinds)
                    if (pieces[piece].Components.TryGet(out ClearTogether together) && together.When == ClearWhen.KindGone && !kinds.Contains(together.Kind.Index))
                        error("组号 " + group.Key + " 里有" + pieces[piece].Name + "，却没有" + pieces[together.Kind.Index].Name + "，它永远不会消除。加上一颗，或者去掉" + pieces[piece].Name + "的组号");
            }
            CheckGoals(level, all, pieces, error);
            CheckChains(level, pieces, error);
            CheckTotals(all, pieces, error);
            CheckHidden(level, all, pieces, error);
        }

        /// <summary>「藏着东西」：够不够目标要的，一次藏几颗写得一不一样。</summary>
        static void CheckHidden(LevelDef level, IReadOnlyList<(int Piece, IReadOnlyList<Opening> Openings)> all, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            foreach (var kind in all.GroupBy(one => one.Piece).OrderBy(kind => kind.Key))
            {
                if (!pieces[kind.Key].Components.TryGet(out Hides hides)) continue;
                string name = pieces[kind.Key].Name;
                var counts = kind.Select(one => ValueOf(one.Openings, typeof(Hides), 0)).Distinct().ToList();
                if (hides.Next != HideNext.Again && counts.Any(count => count > 0)) error(name + "不能写「每回合藏几颗」，它的「藏着东西」要选「重新藏」才行");
                if (hides.Next == HideNext.Again && counts.Count > 1) error("每一颗" + name + "的「每回合藏几颗」要写得一样，或者都不写");
            }
            foreach (var goal in level.Goals.Where(goal => goal.Kind == CountKind.Found && pieces[goal.Piece].Components.TryGet(out Hides hides) && hides.Next != HideNext.Again))
            {
                int hidden = all.Count(one => one.Piece == goal.Piece && ValueOf(one.Openings, typeof(Hides), YesNo.No) == YesNo.Yes);
                if (hidden < Math.Max(1, goal.Count)) error("目标要从" + pieces[goal.Piece].Name + "里拿出" + (goal.IsAll ? "全部" : " " + goal.Count + " 个") + "，写了「里面有东西」的只有 " + hidden + " 颗");
            }
        }

        /// <summary>「产出」的总数：同一组合用，每颗都要写一样的。</summary>
        static void CheckTotals(IReadOnlyList<(int Piece, IReadOnlyList<Opening> Openings)> all, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            Producer Of(int piece) => pieces[piece].Components.TryGet(out Producer producer) ? producer : default;
            static int TotalOf(IReadOnlyList<Opening> openings) => ValueOf(openings, typeof(Producer), 0);

            foreach (int piece in all.Where(one => TotalOf(one.Openings) > 0 && Of(one.Piece).When != ProduceWhen.Emptied).Select(one => one.Piece).Distinct())
                error(pieces[piece].Name + "不能写「一共能放几个」，它的「产出」要选「打空时」才行");
            foreach (var group in all.Where(one => GroupOf(one.Openings) != 0 && Of(one.Piece).When == ProduceWhen.Emptied).GroupBy(one => GroupOf(one.Openings)).OrderBy(group => group.Key))
                if (group.Select(one => TotalOf(one.Openings)).Distinct().Count() > 1) error("组号 " + group.Key + " 的几颗合用一个总数，「一共能放几个」要写得一样，或者都不写");
        }

        static void CheckGoals(LevelDef level, IReadOnlyList<(int Piece, IReadOnlyList<Opening> Openings)> all, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            var bearers = all.Select(one => (one.Piece, Group: GroupOf(one.Openings))).Where(one => pieces[one.Piece].Components.TryGet(out PieceGoal _)).Distinct().ToList();
            foreach (var (piece, number) in bearers)
            {
                if (number == 0) { error(pieces[piece].Name + "有「棋子目标」，每一颗都要设「组号」，再在「组」里给这一组写要收集什么"); continue; }
                var goal = level.Groups.FirstOrDefault(group => group.Group == number);
                if (goal == null) { error("组号 " + number + " 的" + pieces[piece].Name + "有「棋子目标」，「组」里却没有写这一组要收集什么，它永远不会消除"); continue; }
                pieces[piece].Components.TryGet(out PieceGoal own);
                foreach (var collect in goal.Collects.Where(collect => !own.Allowed.Has(collect.Piece)))
                    error("组号 " + number + " 的" + pieces[piece].Name + "不能收集" + pieces[collect.Piece].Name + "，能收集的有：" + string.Join("、", own.Allowed.ToList().Select(at => pieces[at].Name)));
            }
            foreach (var goal in level.Groups)
            {
                if (goal.Collects.Count > CollectsLeft.Most) error("组号 " + goal.Group + " 的「收集」写了 " + goal.Collects.Count + " 条，最多 " + CollectsLeft.Most + " 条");
                if (all.Any(one => GroupOf(one.Openings) == goal.Group) && bearers.All(one => one.Group != goal.Group)) error("组号 " + goal.Group + " 写了「收集」，这一组里却没有带「棋子目标」的棋子");
            }
        }

        static void CheckChains(LevelDef level, IReadOnlyList<PieceDef> pieces, Action<string> error)
        {
            string NameAt(Placement p) => LevelReader.At(level, p.Cell) + "的" + pieces[p.Piece].Name;
            bool Chained(Placement p) => pieces[p.Piece].Components.TryGet(out Chain _);

            foreach (var group in level.Placements.GroupBy(p => GroupOf(p.Openings)).Where(group => group.Any(Chained)).OrderBy(group => group.Key))
            {
                if (group.Key == 0) { foreach (var alone in group.Where(Chained)) error(NameAt(alone) + "有「链条」，要设「组号」，同一条的每一节都一样"); continue; }
                var members = group.ToList();
                var kinds = members.Where(Chained).Select(p => pieces[p.Piece].Components.TryGet(out Chain chain) ? chain.Kind : default).Distinct().ToList();
                if (kinds.Count > 1) { error("组号 " + group.Key + " 里有好几种类型的「链条」，一组只能是一条"); continue; }

                var first = pieces[members.First(Chained).Piece];
                var odd = members.Where(p => WhyNotInChain(pieces[p.Piece], first, kinds[0]) != null).ToList();
                foreach (var p in odd) error(NameAt(p) + "和「链条」编在一组，" + WhyNotInChain(pieces[p.Piece], first, kinds[0]));
                if (odd.Count > 0) continue;

                var nodes = members.Select(p => new ChainOrder.Node(p.Cell, Chained(p), FacingOf(p.Openings))).ToList();
                if (ChainOrder.Of(kinds[0], nodes, level.Width, out string problem, out int at) == null) error("组号 " + group.Key + " 的「链条」连不成一条：" + NameAt(members[at]) + problem);
            }
        }

        /// <summary>这种棋子为什么当不了链条的一节，当得了就是 null。</summary>
        /// <param name="chained">这一条里带「链条」的那种棋子。</param>
        static string WhyNotInChain(PieceDef piece, PieceDef chained, ChainKind kind)
        {
            if (piece.Width != 1 || piece.Height != 1) return "只能占 1x1";
            if (piece.Layer != chained.Layer) return "要和" + chained.Name + "在同一层";
            if (piece.Components.TryGet(out Swappable _) || piece.Components.TryGet(out Fallable _)) return "不能有「可交换」「可下落」，不然会断开";
            return kind == ChainKind.TailRetracts && !piece.Components.TryGet(out Chain _) ? "选了「从尾巴往回收」的，每一节都要带「链条」" : null;
        }

        /// <summary>单独设的组号，没有设就是 0。</summary>
        static int GroupOf(IReadOnlyList<Opening> openings) => ValueOf(openings, typeof(PieceGroup), 0);

        /// <summary>单独设的朝向，没有设就是朝上。</summary>
        internal static Directions FacingOf(IReadOnlyList<Opening> openings) => ValueOf(openings, typeof(PieceDirection), Directions.Up);

        static T ValueOf<T>(IReadOnlyList<Opening> openings, Type component, T otherwise)
            => openings.Where(opening => opening.Field.Component.Type == component && opening.Value is T).Select(opening => (T)opening.Value).DefaultIfEmpty(otherwise).First();
    }
}
