using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>
    /// 读一个关卡文件。棋盘用文字画：<c>?</c> 随机放「补充」里的棋子，<c>.</c> 是空格，空格字符是没有格子，其他字符查「图例」。
    /// 占多格的棋子写在左上角，其余几格写 <c>.</c>。「覆盖」是盖在上面的另一张，「地面」是铺在下面的另一张，都可以不写。
    /// 从哪几格补充、补什么，见 <see cref="RefillFile"/>。
    /// 「出口」「出生格」「有水」是给格子做的标记，各是一样大的一张，<c>#</c> 是有，<c>.</c> 是没有，也都可以不写。
    /// 「目标」一行一条：<c>{ "棋子": "a", "颜色": ["红"], "计": "消除", "数量": 20 }</c>，「颜色」可以不写，「数量」可以写 <c>"全部"</c>。
    /// 铺满草地的不看棋子，只有一种写法：<c>{ "计": "铺满草地", "数量": "全部" }</c>。
    /// </summary>
    static class LevelReader
    {
        internal const char Random = '?', Empty = '.', NoCell = ' ', Mark = '#';
        internal const string Exits = "出口", Births = "出生格", Waters = "有水", All = "全部";

        /// <summary>每一颗能单独设的全部几项，文件里照这个先后写。</summary>
        internal static readonly List<OpeningField> Fields = GameComponents.All.Types.SelectMany(type => type.Openings).ToList();

        public static LevelDef Read(Reader file, string id, IReadOnlyList<PieceDef> pieces)
        {
            var level = new LevelDef { Id = id, Name = file.Text("名字"), Moves = file.Int("步数", 1) };
            RefillFile.ReadColors(file, level);
            level.Spawns = ReadSpawns(file.Child("补充"), pieces);
            level.Tables = RefillFile.ReadTables(file.Child(RefillFile.Tables, required: false), pieces);
            var legend = ReadLegend(file.Child("图例", required: false), pieces);
            level.Goals = ReadGoals(file.Children("目标", required: false), level, pieces);
            level.Groups = ReadGroups(file.Children("组", required: false), pieces);
            var main = file.Lines("棋盘");
            var cover = file.Lines("覆盖", required: false);
            var ground = file.Lines("地面", required: false);
            var exits = file.Lines(Exits, required: false);
            var births = file.Lines(Births, required: false);
            var waters = file.Lines(Waters, required: false);
            var entrances = file.Lines(RefillFile.Entrances, required: false);
            file.Done();
            if (main == null) return level;

            level.Height = main.Length;
            level.Width = main[0].Length;
            foreach (var grid in new[] { main, cover, ground, exits, births, waters, entrances })
                if (grid != null && (grid.Length != level.Height || grid.Any(row => row.Length != level.Width)))
                {
                    file.Error("棋盘每一行要一样长，「覆盖」「地面」要和「棋盘」一样大，「出口」「出生格」「有水」「补充口」也是");
                    return level;
                }

            level.Exists = string.Concat(main).Select(c => c != NoCell).ToArray();
            var placements = new List<Placement>();
            var random = new List<int>();
            var taken = Place(file, level, legend, pieces, main, Layer.Main, placements, random);
            if (cover != null) Place(file, level, legend, pieces, cover, Layer.Cover, placements, random);
            var floored = ground == null ? null : Place(file, level, legend, pieces, ground, Layer.Ground, placements, random);
            foreach (int cell in random) if (taken[cell]) file.Error(At(level, cell) + "被占多格的棋子盖住了，要写成 .");
            if (random.Count > 0 && level.Spawns.Count == 0) file.Error("棋盘里有 ?，「补充」就不能是空的");
            var all = placements.SelectMany(p => WithInside(p.Piece, p.Openings)).ToList();
            foreach (int piece in all.Concat(level.Tables.SelectMany(table => table.Items).SelectMany(item => WithInside(item.Piece, item.Openings))).Where(p => p.Openings.All(opening => opening.Field.Component.Type != typeof(PieceColor))).Select(p => p.Piece).Concat(level.Spawns.Select(s => s.Piece)).Distinct())
                if (pieces[piece].Components.TryGet(out PieceColor color) && (color.Options & level.Colors) == 0)
                    file.Error("这一关开放的颜色里，没有一种是" + pieces[piece].Name + "能用的");
            level.Placements = placements;
            level.RandomCells = random;
            level.ExitCells = ReadMarks(file, level, Exits, exits);
            level.BirthCells = ReadMarks(file, level, Births, births);
            level.WaterCells = ReadMarks(file, level, Waters, waters);
            RefillFile.ReadEntrances(file, level, entrances);
            foreach (int cell in level.WaterCells)
                if (floored != null && floored[cell]) file.Error("「" + Waters + "」标在了" + At(level, cell) + "，那里地面上已经铺了棋子，两样只能留一样");
            CheckExits(file, level, pieces);
            CheckBelts(file, level, pieces);
            var numbers = all.SelectMany(p => p.Openings).Where(opening => opening.Field.Component.Type == typeof(PieceGroup)).Select(opening => (int)opening.Value).ToList();
            foreach (var group in level.Groups)
                if (!numbers.Contains(group.Group)) file.Error("「组」里写了组号 " + group.Group + "，盘面上没有哪颗棋子是这个组号");
            GroupChecks.Run(level, all, pieces, file.Error);
            return level;
        }

        /// <summary>这一颗，和里面装着的。</summary>
        static IEnumerable<(int Piece, IReadOnlyList<Opening> Openings)> WithInside(int piece, IReadOnlyList<Opening> openings)
            => openings.Where(opening => opening.Value is PieceRef).SelectMany(opening => WithInside(((PieceRef)opening.Value).Index, opening.Inner)).Prepend((piece, openings));

        static List<int> ReadMarks(Reader file, LevelDef level, string name, string[] grid)
        {
            var cells = new List<int>();
            for (int cell = 0; grid != null && cell < level.Exists.Length; cell++)
            {
                char letter = grid[cell / level.Width][cell % level.Width];
                if (letter == Mark && level.Exists[cell]) cells.Add(cell);
                else if (letter == Mark) file.Error("「" + name + "」标在了" + At(level, cell) + "，那里没有格子");
                else if (letter != Empty) file.Error("「" + name + "」" + At(level, cell) + "的 " + letter + " 看不懂，有就写 #，没有就写 .");
            }
            return cells;
        }

        /// <summary>关卡目标。先后就是显示的先后，所以照原样留着。</summary>
        static List<Goal> ReadGoals(List<Reader> rows, LevelDef level, IReadOnlyList<PieceDef> pieces)
        {
            var goals = new List<Goal>();
            foreach (var row in rows)
            {
                if (row.Peek("计") is JToken kinds && FieldCodec.TryRead(kinds, typeof(CountKind), out object counted, out _) && (CountKind)counted == CountKind.Watered)
                {
                    row.Take("计");
                    if (ReadCount(row) > 0) row.Error("草地要铺满全盘才算完成，「数量」只能写 \"" + All + "\"");
                    row.Done();
                    if (goals.Any(other => other.OfCells)) row.Error(Repeated);
                    goals.Add(Goal.AllWatered);
                    continue;
                }
                string id = row.Text("棋子");
                object colors = Colors.None, kind = null;
                foreach (var (name, type) in new[] { ("颜色", typeof(Colors)), ("计", typeof(CountKind)) })
                {
                    var token = row.Take(name, required: type == typeof(CountKind));
                    if (token == null) continue;
                    if (!FieldCodec.TryRead(token, type, out object value, out string problem)) row.Error("「" + name + "」" + problem);
                    if (type == typeof(Colors)) colors = value;
                    else kind = value;
                }
                int count = ReadCount(row), piece = id == null ? -1 : Find(row, pieces, id);
                row.Done();
                if (piece < 0 || colors == null || kind == null || count < 0) continue;

                var goal = new Goal(piece, (CountKind)kind, count, (Colors)colors);
                string wrong = WhyNever(goal, pieces, level);
                if (wrong != null) row.Error(wrong);
                if (goals.Any(other => other.Piece == goal.Piece && other.Kind == goal.Kind && other.Colors == goal.Colors)) row.Error(Repeated);
                goals.Add(goal);
            }
            return goals;
        }

        const string Repeated = "和前面的重复了，留一条就够";

        /// <returns>写错了就是 −1。</returns>
        static int ReadCount(Reader row)
        {
            var token = row.Take("数量");
            if (token == null) return -1;
            if (token.Type == JTokenType.String && (string)token == All) return Goal.All;
            if (FieldCodec.TryReadInt(token, 1, int.MaxValue, out int count)) return count;
            row.Error("「数量」要写不小于 1 的整数，或者写 \"" + All + "\"");
            return -1;
        }

        /// <summary>这条目标为什么永远完不成，或者数不出来；没有问题就是 null。</summary>
        static string WhyNever(Goal goal, IReadOnlyList<PieceDef> pieces, LevelDef level)
        {
            var piece = pieces[goal.Piece];
            if (!new Traits(goal.Colors).Suits(piece)) return "「颜色」里有" + piece.Name + "没有的颜色";
            bool hurts = piece.Components.TryGet(out Health health);
            if (!hurts && (goal.Kind == CountKind.HealthLost || goal.Kind == CountKind.Struck)) return piece.Name + "没有「血量」，不会挨打，也不会扣血";
            if (goal.Kind == CountKind.HealthLost && health.KeepsHealth == YesNo.Yes) return piece.Name + "勾了「不扣血」，「计」要改成「挨打」";
            if (goal.Kind == CountKind.Exited && !piece.Components.TryGet(out ExitCollect _)) return piece.Name + "没有「到出口收集」，到了出口也不会被收走";
            bool hides = piece.Components.TryGet(out Hides hidden);
            if (goal.Kind == CountKind.Found && !hides) return piece.Name + "没有「藏着东西」，拿不出什么";
            if (goal.Kind == CountKind.Eaten && !ChainOrder.Feeds(piece, pieces)) return piece.Name + "不会被「链条」吃掉";
            if (!goal.IsAll) return null;
            if (goal.Kind == CountKind.Struck || (goal.Kind == CountKind.Found && hidden.Next == HideNext.Again)) return "这样计的数不出一共有几个，「数量」要写整数，不能写「" + All + "」";
            // 盘面暂时清空时就会算完成，掉下来又变成没完成。
            piece.Components.TryGet(out PieceColor color);
            bool refills = level.Spawns.Any(spawn => spawn.Piece == goal.Piece) && (goal.Colors == Colors.None || (goal.Colors & color.Options & level.Colors) != 0);
            if (refills) return "「补充」里还会掉下来" + piece.Name + "，永远清不完。「数量」改成整数，或者从「补充」里去掉它";
            bool listed = level.Tables.SelectMany(table => table.Items).Any(item => item.Piece == goal.Piece && (goal.Colors == Colors.None || (goal.Colors & ColorsOf(item, piece) & level.Colors) != 0));
            return listed ? "「" + RefillFile.Tables + "」里还会掉下来" + piece.Name + "，数不准一共有几个，「数量」要写整数" : null;
        }

        /// <summary>补下来的这一颗可能是什么颜色。</summary>
        static Colors ColorsOf(RefillItem item, PieceDef piece)
            => !piece.Components.With(item.Openings.ToArray()).TryGet(out PieceColor color) ? Colors.None : color.Value != Colors.None ? color.Value : color.Options;

        /// <summary>要走到出口的目标，出口和出生格标了没有。</summary>
        static void CheckExits(Reader file, LevelDef level, IReadOnlyList<PieceDef> pieces)
        {
            foreach (var goal in level.Goals.Where(goal => goal.Kind == CountKind.Exited))
            {
                if (level.ExitCells.Count == 0) file.Error("目标里有「到出口」，就要在「" + Exits + "」里至少标一格");
                if (level.BirthCells.Count > 0 || !pieces[goal.Piece].Components.TryGet(out ExitCollect collect) || collect.Refills == YesNo.No) continue;
                int here = level.Placements.Count(p => p.Piece == goal.Piece);
                if (goal.Count > here) file.Error("目标要 " + goal.Count + " 个" + pieces[goal.Piece].Name + "，盘面上只有 " + here + " 个，收走以后要补，就要在「" + Births + "」里至少标一格");
            }
        }

        /// <summary>传送连好了没有；只容得下指定棋子的格上，有没有放别的。</summary>
        static void CheckBelts(Reader file, LevelDef level, IReadOnlyList<PieceDef> pieces)
        {
            var belts = new BeltCell[level.Exists.Length];
            foreach (var placed in level.Placements)
            {
                var components = pieces[placed.Piece].Components.With(placed.Openings);
                if (!components.TryGet(out Belt belt)) continue;
                components.TryGet(out PieceGroup group);
                components.TryGet(out PieceDirection direction);
                belts[placed.Cell] = new BeltCell(belt.Only, group.Number, direction.Value == Directions.None ? Directions.Up : direction.Value);
            }
            var broken = new List<int>();
            BeltLines.Find(belts, level.Width, broken);
            foreach (int cell in broken)
                file.Error(At(level, cell) + "开始的「传送」连不成一条：每一格最多只能有一格接进来，组号一样的要全部连在一起。挨着的是另一条，就给它们不同的组号");

            foreach (int cell in level.RandomCells.Where(cell => !belts[cell].Only.IsNone)) file.Error(At(level, cell) + "只容得下" + pieces[belts[cell].Only.Index].Name + "，棋盘里要写成 .");
            foreach (var placed in level.Placements.Where(p => pieces[p.Piece].Layer == Layer.Main))
            {
                var (width, height) = pieces[placed.Piece].SizeFacing(GroupChecks.FacingOf(placed.Openings));
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        var belt = belts[placed.Cell + y * level.Width + x];
                        if (!belt.Only.IsNone) file.Error(At(level, placed.Cell + y * level.Width + x) + "只容得下" + pieces[belt.Only.Index].Name + "，不能放" + pieces[placed.Piece].Name);
                    }
            }
        }

        /// <summary>给一组写的收集要求。先后就是优先级，所以照原样留着。</summary>
        static List<GroupGoal> ReadGroups(List<Reader> rows, IReadOnlyList<PieceDef> pieces)
        {
            var groups = new List<GroupGoal>();
            foreach (var row in rows)
            {
                int number = row.Int("组号", 1);
                var collects = new List<Collect>();
                var lines = row.Children("收集");
                foreach (var line in lines)
                {
                    string id = line.Text("棋子");
                    var color = Colors.None;
                    var token = line.Take("颜色", required: false);
                    if (token != null && !FieldCodec.TryReadOne(token, out color, out string problem)) line.Error("「颜色」" + problem);
                    int count = line.Int("数量", 1);
                    line.Done();
                    int piece = id == null ? -1 : Find(line, pieces, id);
                    if (piece < 0) continue;
                    if (!new Traits(color).Suits(pieces[piece])) line.Error(pieces[piece].Name + "没有这种颜色");
                    if (collects.Any(other => other.Piece == piece && other.Color == color)) line.Error("和前面的重复了，把数量加在一起");
                    collects.Add(new Collect(piece, count, color));
                }
                row.Done();
                if (lines.Count == 0) row.Error("「收集」至少要写一条");
                if (groups.Any(group => group.Group == number)) row.Error("组号 " + number + " 前面已经写过了");
                groups.Add(new GroupGoal(number, collects));
            }
            return groups;
        }

        /// <returns>这一层里哪些格子有棋子，包括占多格的盖住的。</returns>
        static bool[] Place(Reader file, LevelDef level, Dictionary<char, Placement> legend, IReadOnlyList<PieceDef> pieces,
            string[] grid, Layer layer, List<Placement> placements, List<int> random)
        {
            var taken = new bool[level.Exists.Length];
            for (int cell = 0; cell < level.Exists.Length; cell++)
            {
                char letter = grid[cell / level.Width][cell % level.Width];
                if (letter == Empty || letter == NoCell) continue;
                if (letter == Random && layer == Layer.Main) { random.Add(cell); continue; }
                if (!legend.TryGetValue(letter, out var item)) { file.Error(At(level, cell) + "的 " + letter + " 在「图例」里没有"); continue; }
                var piece = pieces[item.Piece];
                if (piece.Layer != layer) { file.Error(At(level, cell) + "的" + piece.Name + "不在这一层"); continue; }
                if (!Take(level, piece.SizeFacing(GroupChecks.FacingOf(item.Openings)), cell, taken)) { file.Error(At(level, cell) + "放不下" + piece.Name + "：出了棋盘，或和别的棋子重叠"); continue; }
                placements.Add(new Placement(item.Piece, cell, item.Openings.ToArray()));
            }
            return taken;
        }

        static bool Take(LevelDef level, (int Width, int Height) size, int cell, bool[] taken)
        {
            int left = cell % level.Width, top = cell / level.Width;
            if (left + size.Width > level.Width || top + size.Height > level.Height) return false;
            for (int y = top; y < top + size.Height; y++)
                for (int x = left; x < left + size.Width; x++)
                {
                    int at = y * level.Width + x;
                    if (!level.Exists[at] || taken[at]) return false;
                    taken[at] = true;
                }
            return true;
        }

        internal static string At(LevelDef level, int cell) => "第 " + (cell / level.Width + 1) + " 行第 " + (cell % level.Width + 1) + " 格";

        internal static string CannotRefill(PieceDef piece) => "只能补充棋子层上占 1x1 的棋子，" + piece.Name + "不行";

        static List<SpawnWeight> ReadSpawns(Reader list, IReadOnlyList<PieceDef> pieces)
        {
            var spawns = new List<SpawnWeight>();
            if (list == null) return spawns;
            long total = 0;
            foreach (var id in list.Keys)
            {
                int weight = list.Int(id, 1), piece = Find(list, pieces, id);
                if (piece < 0) continue;
                if (pieces[piece].Layer != Layer.Main || pieces[piece].Width != 1 || pieces[piece].Height != 1)
                    list.Error(CannotRefill(pieces[piece]));
                else spawns.Add(new SpawnWeight(piece, weight));
                total += weight;
            }
            if (total > int.MaxValue) list.Error("份数加起来太大了");
            // 按棋子排，这样文件里换个先后不会改变抽到的结果。
            spawns.Sort((a, b) => a.Piece.CompareTo(b.Piece));
            return spawns;
        }

        /// <summary>图例：一个字符是一颗怎样的棋子，见 <see cref="TryReadPiece"/>。读出来的还没有放到哪一格。</summary>
        static Dictionary<char, Placement> ReadLegend(Reader list, IReadOnlyList<PieceDef> pieces)
        {
            var legend = new Dictionary<char, Placement>();
            if (list == null) return legend;
            foreach (var key in list.Keys)
            {
                if (key.Length != 1 || key[0] == Random || key[0] == Empty || key[0] == NoCell)
                {
                    list.Take(key);
                    list.Error("「" + key + "」要是一个字符，而且不能用 ? . 和空格");
                    continue;
                }
                if (TryReadPiece(list, key, pieces, out int piece, out var openings)) legend[key[0]] = new Placement(piece, 0, openings);
            }
            return legend;
        }

        /// <summary>
        /// 一颗棋子：<c>"bomb"</c>，或者单独设几项 <c>{ "棋子": "fruit", "开局颜色": "红" }</c>。选一种棋子的那几项，里面也是这样写。
        /// 能设哪些，看它的组件上标了哪些 <see cref="OpeningAttribute"/>。
        /// </summary>
        internal static bool TryReadPiece(Reader where, string key, IReadOnlyList<PieceDef> pieces, out int piece, out Opening[] openings)
        {
            var set = new List<Opening>();
            var token = where.Take(key);
            string id = token.Type == JTokenType.String ? (string)token : null;
            if (token is JObject)
            {
                var entry = where.Child(key);
                id = entry.Text("棋子");
                foreach (var field in Fields) if (entry.Take(field.Name, required: false) is JToken value) ReadOpening(entry, field, value, pieces, set);
                entry.Done();
            }
            else if (id == null) where.Error("「" + key + "」要写棋子的编号，或者写成 { \"棋子\": 编号, … }");
            openings = set.ToArray();
            piece = id == null ? -1 : Find(where, pieces, id);
            if (piece < 0) return false;
            foreach (var opening in openings)
                if (!pieces[piece].Components.Allows(opening)) where.Error(WhyNot(pieces[piece], opening.Field, pieces));
            var components = pieces[piece].Components.With(openings);
            if (components.TryGet(out ColorHit hit) && components.TryGet(out Health health))
            {
                int blood = health.Current == 0 ? health.Max : health.Current;
                if (hit.Counts.Total > blood) where.Error(pieces[piece].Name + "的「颜色次数」加起来是 " + hit.Counts.Total + "，开局只有 " + blood + " 点血，多出来的永远用不到");
            }
            return true;
        }

        static void ReadOpening(Reader entry, OpeningField field, JToken token, IReadOnlyList<PieceDef> pieces, List<Opening> openings)
        {
            if (field.Type == typeof(PieceRef))
            {
                if (TryReadPiece(entry, field.Name, pieces, out int piece, out var inner)) openings.Add(new Opening(field, PieceRef.To(piece), inner));
            }
            else if (FieldCodec.TryRead(token, field.Type, out object value, out string problem, min: 1, one: true)) openings.Add(new Opening(field, value));
            else entry.Error("「" + field.Name + "」" + problem);
        }

        static string WhyNot(PieceDef piece, OpeningField field, IReadOnlyList<PieceDef> pieces)
        {
            var component = piece.Components.Values.FirstOrDefault(value => value.Type == field.Component);
            if (component == null) return piece.Name + "没有「" + field.Component.Name + "」，不能写「" + field.Name + "」";
            object most = field.LimitOf(component.Boxed);
            return piece.Name + "的「" + field.Name + "」" + (field.Type == typeof(int) ? "要在 1 到 " + most + " 之间"
                : "能选的有：" + string.Join("、", most is PieceSet set ? set.ToList().Select(at => pieces[at].Name)
                    : Labels.Of(most.GetType()).Where(label => (label.Value & (int)most) != 0).Select(label => label.Name)));
        }

        static int Find(Reader where, IReadOnlyList<PieceDef> pieces, string id)
        {
            for (int i = 0; i < pieces.Count; i++) if (pieces[i].Id == id) return i;
            where.Error("没有「" + id + "」这个棋子，有的是：" + string.Join("、", pieces.Select(p => p.Id)));
            return -1;
        }
    }
}
