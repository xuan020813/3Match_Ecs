using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>一局里可能出现哪几种棋子。画面照它决定载入谁的预制体、备谁的特效，所以宁可多算，不能漏。</summary>
    public static class PiecesInPlay
    {
        /// <summary>摆的、装在里面的、补充的（补充表里的也算）、匹配生成的、胜利秀放的，开局送的，和由它们组合、转换、放出、变成的。</summary>
        /// <param name="anyKey">不管带着哪些 key 开局都够用：「替换」里换成的也算上。不勾就是照这份配置，不再换。</param>
        public static HashSet<int> Of(GameConfig config, bool anyKey = false)
        {
            var used = new HashSet<int>(config.Level.Spawns.Select(spawn => spawn.Piece));
            foreach (var placement in config.Level.Placements)
            {
                used.Add(placement.Piece);
                AddInside(placement.Openings, used);
            }
            foreach (var item in config.Level.Tables.SelectMany(table => table.Items))
            {
                used.Add(item.Piece);
                AddInside(item.Openings, used);
            }
            foreach (var rule in config.Rules.Matches) if (rule.Product != MatchRule.Nothing) used.Add(rule.Product);
            foreach (var rule in config.Rules.Show) used.Add(rule.Piece);
            used.UnionWith(config.Level.StreakGifts);
            used.UnionWith(config.Level.PreBoosts);
            foreach (var booster in config.Boosters) if (booster.Effects.TryGet(out ColorBall ball) && !ball.Into.IsNone) used.Add(ball.Into.Index);
            for (int before = -1; before != used.Count;)   // 组合、放出来的还能再组合、再放，找到不再变多为止
            {
                before = used.Count;
                foreach (var rule in config.Rules.Combines) if (used.Contains(rule.A) && used.Contains(rule.B)) used.Add(rule.Product);
                if (anyKey) foreach (var rule in config.Rules.Replaces) if (used.Contains(rule.From)) used.Add(rule.To);
                foreach (int piece in used.ToList()) used.UnionWith(MadeBy(config, config.Pieces[piece].Components));
            }
            return used;
        }

        /// <summary>它能变出哪几种来。新加的组件能变出棋子的，也要写在这里。</summary>
        static IEnumerable<int> MadeBy(GameConfig config, Blueprint piece)
        {
            if (piece.TryGet(out ColorBall ball) && !ball.Into.IsNone) yield return ball.Into.Index;   // 「转换为」不跟着 key 换
            var made = new List<int>();
            if (piece.TryGet(out Becomes becomes))
                made.AddRange(new[] { becomes.EachTurn.Into, becomes.GoalDone.Into, becomes.Spent.Into }.Where(into => !into.IsNone).Select(into => into.Index));
            if (piece.TryGet(out Producer producer)) made.AddRange(producer.Pieces.ToList());
            if (piece.TryGet(out Container container) && container.Random == YesNo.Yes) made.AddRange(container.Allowed.ToList());
            foreach (int one in made) yield return config.Replaced(one);
        }

        static void AddInside(IReadOnlyList<Opening> openings, HashSet<int> used)
        {
            foreach (var opening in openings)
            {
                if (opening.Value is PieceRef inside && !inside.IsNone) used.Add(inside.Index);
                AddInside(opening.Inner, used);
            }
        }
    }
}
