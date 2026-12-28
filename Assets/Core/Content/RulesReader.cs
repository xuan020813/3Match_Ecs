using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>读棋盘规则：匹配表、替换表、组合表和胜利秀。</summary>
    static class RulesReader
    {
        public static BoardRules Read(Reader file, IReadOnlyList<PieceDef> pieces)
        {
            var matches = ReadMatches(file.Children("匹配"), pieces);
            var replaces = ReadReplaces(file.Children("替换"), pieces);
            var combines = ReadCombines(file.Children("组合"), pieces);
            var show = ReadShow(file.Children("胜利秀", required: false), pieces, replaces);
            file.Done();
            return new BoardRules(matches, combines, replaces, shuffles: true, show: show);
        }

        static List<MatchRule> ReadMatches(List<Reader> rows, IReadOnlyList<PieceDef> pieces)
        {
            var rules = new List<MatchRule>();
            var numbers = new List<int>();   // 每条规则在表里是第几行
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var lines = row.Lines("形状");
                bool rotate = row.Flag("可旋转", true), mirror = row.Flag("可镜像", false), trigger = row.Flag("立即触发", false);
                var product = row.Take("生成", required: false);
                var axis = ReadAxis(row);
                int piece = product == null ? MatchRule.Nothing : FindProduct(row, product, pieces, trigger);
                if (product == null && trigger) row.Error("没有「生成」棋子，就不能「立即触发」");
                if (axis != Axes.None && product == null) row.Error("没有「生成」棋子，就不能写「方向」");
                CheckAxis(row, axis, piece, pieces);
                row.Done();
                if (lines == null) continue;
                MatchShape shape;
                try { shape = new MatchShape(lines, rotate, mirror); }
                catch (System.ArgumentException e) { row.Error(e.Message); continue; }
                int above = rules.FindIndex(rule => shape.AlwaysHas(rule.Shape));
                if (above >= 0) row.Error("永远轮不到：有这个形状的地方，一定先符合第 " + numbers[above] + " 行。把它排到第 " + numbers[above] + " 行上面");
                rules.Add(new MatchRule(shape, piece, trigger, axis));
                numbers.Add(i + 1);
            }
            return rules;
        }

        /// <summary>生成的棋子是横是竖。可以不写，那就随机。</summary>
        static Axes ReadAxis(Reader row)
        {
            var token = row.Take("方向", required: false);
            if (token == null) return Axes.None;
            if (!FieldCodec.TryReadOne(token, out Axes axis, out string problem)) row.Error("「方向」" + problem);
            return axis;
        }

        static void CheckAxis(Reader row, Axes axis, int piece, IReadOnlyList<PieceDef> pieces)
        {
            if (piece >= 0 && !new Traits(axis: axis).Suits(pieces[piece])) row.Error(pieces[piece].Name + "不能写这个「方向」，它的「方向-横竖」里没有");
        }

        static List<ReplaceRule> ReadReplaces(List<Reader> rows, IReadOnlyList<PieceDef> pieces)
        {
            var rules = new List<ReplaceRule>();
            foreach (var row in rows)
            {
                string key = row.Text("key");
                var before = row.Take("棋子");
                var after = row.Take("换成");
                row.Done();
                if (key != null && (key.Length == 0 || key.Any(char.IsWhiteSpace))) row.Error("「key」不能是空的，里面也不能有空格");
                if (key == null || before == null || after == null) continue;
                int from = FindProduct(row, before, pieces, trigger: false);
                if (from < 0) continue;
                // 原来能触发的，换完也要能触发；原来能用的颜色，换完也要能用。这样匹配、组合和每一关都不用再查一遍。
                int to = FindProduct(row, after, pieces, trigger: pieces[from].Components.Has(GameComponents.All.Get<Health>()));
                if (to < 0) continue;
                if (from == to) row.Error("换成的就是它自己");
                pieces[from].Components.TryGet(out PieceColor had);
                if (pieces[to].Components.TryGet(out PieceColor has) && (had.Options == Colors.None || (had.Options & ~has.Options) != 0))
                    row.Error(pieces[to].Name + "有颜色，就要包括" + pieces[from].Name + "的全部颜色，不然有的关卡里没有它能用的");
                if (rules.Any(rule => rule.Key == key && rule.From == from)) row.Error("同一个 key，" + pieces[from].Name + "写了两次");
                rules.Add(new ReplaceRule(key, from, to));
            }
            return rules;
        }

        static List<CombineRule> ReadCombines(List<Reader> rows, IReadOnlyList<PieceDef> pieces)
        {
            var rules = new List<CombineRule>();
            foreach (var row in rows)
            {
                var pair = row.Take("棋子");
                var product = row.Take("生成");
                row.Done();
                if (pair == null || product == null) continue;
                if (!(pair is JArray array) || array.Count != 2) { row.Error("「棋子」要写两个编号"); continue; }
                int a = Find(row, array[0], pieces), b = Find(row, array[1], pieces), made = FindProduct(row, product, pieces, trigger: true);
                if (a < 0 || b < 0 || made < 0) continue;
                foreach (int piece in new[] { a, b }.Distinct())
                    if (!pieces[piece].Components.Has(GameComponents.All.Get<Swappable>())) row.Error(pieces[piece].Name + "没有「可交换」，换不了就组合不了");
                if (rules.Any(rule => rule.Matches(a, b))) row.Error(pieces[a].Name + "和" + pieces[b].Name + "的组合写了两次");
                rules.Add(new CombineRule(a, b, made));
            }
            return rules;
        }

        static List<ShowRule> ReadShow(List<Reader> rows, IReadOnlyList<PieceDef> pieces, List<ReplaceRule> replaces)
        {
            const int Most = 1000000;   // 加起来不会超出整数
            var rules = new List<ShowRule>();
            foreach (var row in rows)
            {
                var id = row.Take("棋子");
                var axis = ReadAxis(row);
                int share = row.Int("份数", 1);
                row.Done();
                if (share > Most) row.Error("「份数」最多 " + Most);
                int piece = id == null ? -1 : FindProduct(row, id, pieces, trigger: true);
                CheckAxis(row, axis, piece, pieces);
                if (piece < 0) continue;
                foreach (var needed in new ComponentType[] { GameComponents.All.Get<Trigger>(), GameComponents.All.Get<Swappable>() })
                    if (!pieces[piece].Components.Has(needed)) row.Error(pieces[piece].Name + "没有「" + needed.Name + "」，放好以后不会一起引爆");
                foreach (var rule in replaces)
                    if (rule.From == piece && !BoardRules.CanReward(pieces[rule.To])) row.Error("带着 " + rule.Key + " 开局，它会换成" + pieces[rule.To].Name + "，放好以后不会一起引爆");
                if (rules.Any(rule => rule.Piece == piece && rule.Axis == axis)) row.Error(pieces[piece].Name + "写了两次");
                rules.Add(new ShowRule(piece, share, axis));
            }
            return rules;
        }

        /// <summary>生成的棋子要能放进一格；要触发的，还得有血量。</summary>
        static int FindProduct(Reader row, JToken id, IReadOnlyList<PieceDef> pieces, bool trigger)
        {
            int at = Find(row, id, pieces);
            if (at < 0) return at;
            var piece = pieces[at];
            if (!BoardRules.CanMake(piece)) row.Error("只能生成棋子层上占 1x1 的棋子，" + piece.Name + "不行");
            if (trigger && !piece.Components.Has(GameComponents.All.Get<Health>())) row.Error(piece.Name + "没有「血量」，生成以后触发不了");
            return at;
        }

        static int Find(Reader row, JToken id, IReadOnlyList<PieceDef> pieces)
        {
            for (int i = 0; i < pieces.Count; i++) if (id.Type == JTokenType.String && pieces[i].Id == (string)id) return i;
            row.Error("没有「" + id + "」这个棋子，有的是：" + string.Join("、", pieces.Select(p => p.Id)));
            return -1;
        }
    }
}
