using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>「藏着东西」：拿出来时报数；回合结束时重新藏，或者跑到旁边的同种棋子里。</summary>
    sealed class HidesSystem : IOnHurt, IOnDied, IOnTurnEnd
    {
        /// <summary>跑第一步、第二步、第三步，各有百分之几。</summary>
        static readonly int[] Chances = { 100, 75, 50 };

        /// <summary>在跑的一个。</summary>
        sealed class Runner
        {
            public readonly List<int> Path = new List<int>();   // 走过哪几格，第一格是出发的那格
            public bool Stopped;
            public int At => Path[Path.Count - 1];
        }

        public void OnHurt(GameState state, Entity entity, in Attack attack, DamageKinds kind, int cell) => TakeOut(state, entity, FindWhen.Struck);
        public void OnDied(GameState state, Entity entity) => TakeOut(state, entity, FindWhen.Cleared);

        static void TakeOut(GameState state, Entity entity, FindWhen when)
        {
            if (!state.World.TryGet(entity, out Hides hides) || hides.When != when || hides.Has == YesNo.No) return;
            state.World.Get<Hides>(entity).Has = YesNo.No;
            state.Events.Add(GameEvent.Found(entity, CellOf(state, entity)));
            Counts.Report(state, CountKind.Found, entity);
        }

        public void OnTurnEnd(GameState state)
        {
            for (int piece = 0; piece < state.Config.Pieces.Count; piece++)
            {
                if (!state.Config.Pieces[piece].Components.TryGet(out Hides hides) || hides.Next == HideNext.Stays) continue;
                var holders = Holders(state, piece);
                if (holders.Count == 0) continue;
                if (hides.Next == HideNext.Runs) Run(state, holders);
                else HideAgain(state, piece, holders);
            }
        }

        /// <summary>棋盘上这种棋子的每一颗，一列一列来，每列从下到上。</summary>
        static List<Entity> Holders(GameState state, int piece)
        {
            var (board, layer) = (state.Board, state.Config.Pieces[piece].Layer);
            var holders = new List<Entity>();
            for (int x = 0; x < board.Width; x++)
                for (int y = board.Height - 1; y >= 0; y--)
                {
                    var entity = board.At(layer, board.Cell(x, y));
                    if (!entity.IsNone && state.World.Get<Unit>(entity).Piece == piece && CellOf(state, entity) == board.Cell(x, y)) holders.Add(entity);
                }
            return holders;
        }

        /// <summary>目标还差几个，最多就藏几颗；完成了就不再藏。</summary>
        static void HideAgain(GameState state, int piece, List<Entity> holders)
        {
            int count = Math.Max(1, state.World.Get<Hides>(holders[0]).Count);
            var goals = state.GoalList.Where(progress => progress.Goal.Kind == CountKind.Found && progress.Goal.Piece == piece).ToList();
            if (goals.Count > 0) count = Math.Min(count, goals.Max(progress => progress.Left));
            if (count == 0) return;
            foreach (var holder in holders) if (state.World.Get<Hides>(holder).Has == YesNo.Yes) Hide(state, holder, YesNo.No);
            for (; count > 0 && holders.Count > 0; count--)
            {
                int at = holders.Count > count ? state.Rng.Range(holders.Count) : 0;
                Hide(state, holders[at], YesNo.Yes);
                holders.RemoveAt(at);
            }
        }

        static void Hide(GameState state, Entity entity, YesNo has)
        {
            state.World.Get<Hides>(entity).Has = has;
            state.Events.Add(GameEvent.Hid(entity, CellOf(state, entity), has == YesNo.Yes));
        }

        /// <summary>一轮一轮地跑，每一轮每一个最多走一步，谁都走不了就结束。血还多的没有露出来，里面的不跑，别的也进不去；里面空着的，剩几点血都进得去。</summary>
        static void Run(GameState state, List<Entity> holders)
        {
            var open = holders.ToDictionary(holder => CellOf(state, holder));
            var runners = new List<Runner>();
            foreach (var holder in holders.Where(holder => state.World.Get<Hides>(holder).Has == YesNo.Yes))
            {
                if (state.World.Get<Health>(holder).Current == 1) runners.Add(new Runner { Path = { CellOf(state, holder) } });
                else open.Remove(CellOf(state, holder));
            }
            bool moved = true;
            for (int round = 1; moved; round++)
            {
                moved = false;
                foreach (var runner in runners)
                {
                    int step = runner.Path.Count - 1, from = runner.At;
                    if (runner.Stopped) continue;
                    if (step == Chances.Length || (Chances[step] < 100 && state.Rng.Range(100) >= Chances[step])) { runner.Stopped = true; continue; }
                    var ways = Ways(state.Board, runner, runners, open.ContainsKey);
                    if (ways.Count == 0) continue;
                    int to = ways[state.Rng.Range(ways.Count)];
                    runner.Path.Add(to);
                    state.World.Get<Hides>(open[from]).Has = YesNo.No;
                    state.World.Get<Hides>(open[to]).Has = YesNo.Yes;
                    state.Events.Add(GameEvent.Ran(open[from], open[to], from, to, round));
                    moved = true;
                }
            }
        }

        /// <summary>
        /// 下一步能走哪几格。一定要是空着的同种棋子，自己也没有走过。后面三条尽量做到，做不到就算了，前面的先顾：
        /// 不去别的出发的那格，不挨着别的，接着往前直走。
        /// </summary>
        static List<int> Ways(Board board, Runner runner, List<Runner> runners, Func<int, bool> isOpen)
        {
            int from = runner.At;
            var others = runners.Where(other => other != runner).ToList();
            var ways = new[] { from - board.Width, from + board.Width, from - 1, from + 1 }
                .Where(to => isOpen(to) && board.Adjacent(from, to) && !runner.Path.Contains(to) && others.All(other => other.At != to)).ToList();

            void Prefer(Func<int, bool> fits)
            {
                var better = ways.Where(fits).ToList();
                if (better.Count > 0) ways = better;
            }
            Prefer(to => others.All(other => other.Path[0] != to));
            Prefer(to => others.All(other => !board.Adjacent(other.At, to)));
            if (runner.Path.Count > 1) Prefer(to => to - from == from - runner.Path[runner.Path.Count - 2]);
            return ways;
        }

        static int CellOf(GameState state, Entity entity) => state.World.Get<Unit>(entity).Cell;
    }
}
