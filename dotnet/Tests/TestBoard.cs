using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Tests
{
    /// <summary>
    /// 用文字摆盘面。大写字母是水果（R 红 Y 黄 G 绿 B 蓝 P 紫 K 粉），<c>.</c> 是空格，空格字符是没有格子。
    /// <c>*</c> 是炸弹，<c>n</c> 是不吃爆炸的炸弹，<c>d</c> 是无人机，<c>D</c> 是双无人机，<c>m</c> 是寻路造成「匹配」伤害的。其他棋子只在测试里有，都是用现成的组件拼的：<c>S</c> 石头，<c>o</c> 2×2 障碍，<c>c</c> 按格受伤的 2×2 障碍，<c>g</c> 不可匹配的绿色障碍，
    /// <c>-</c> 是横火箭，<c>|</c> 是竖火箭，<c>/</c> 是没有指定方向的；<c>+</c> 是火箭+火箭，<c>#</c> 是火箭+炸弹，<c>~</c>、<c>!</c> 是横着、竖着的无人机+火箭。
    /// <c>x</c> 吃溅射的箱子，<c>t</c> 只吃爆炸的铁块，<c>q</c> 吃溅射的绿箱子；覆盖层上 <c>i</c> 是冰，<c>w</c> 是 2×2 的冰，<c>b</c> 是吃溅射的罩子。
    /// </summary>
    static class TestBoard
    {
        const string ColorLetters = "RYGBPK";
        public const Colors AllColors = (Colors)63;
        static readonly ComponentSet C = GameComponents.All;

        public static readonly PieceDef Fruit = new PieceDef("fruit", "水果", new Blueprint(
            C.Value(new PieceColor { Options = AllColors, Matchable = YesNo.Yes }),
            C.Value(new Health { Max = 1, Takes = DamageKinds.Match | DamageKinds.Explosion }),
            C.Value<Swappable>(), C.Value<Fallable>()));

        static readonly ComponentValue Tough = C.Value(new Health { Max = 9, Takes = DamageKinds.Match | DamageKinds.Explosion });
        static readonly ComponentValue Thin = C.Value(new Health { Max = 1, Takes = DamageKinds.Match | DamageKinds.Explosion });

        static readonly ComponentValue Beside = C.Value(new Health { Max = 9, Takes = DamageKinds.Splash | DamageKinds.Explosion });

        static readonly ComponentValue Fragile = C.Value(new Health { Max = 1, Takes = DamageKinds.Explosion });
        static readonly ComponentValue ClickOrSwap = C.Value(new Trigger { OnClick = YesNo.Yes, OnSwap = YesNo.Yes });

        static ComponentValue Blast(AreaShape shape, int size) => C.Value(new Explosion { Area = new Area(shape, size), Damage = 1 });
        static ComponentValue Fly(int count, DamageKinds kind = DamageKinds.Explosion, Area? area = null, params SeekRule[] order)
            => C.Value(new Seek { Order = new SeekOrder(order), Count = count, Kind = kind, Area = area ?? new Area(AreaShape.Cell), Damage = 1 });

        /// <summary>点一下就飞一次的棋子，终点规则和伤害范围由测试定。在盘面里写成 <c>?</c>。</summary>
        public static PieceDef Seeker(Area area, params SeekRule[] order)
            => new PieceDef("seeker", "寻路", new Blueprint(Fragile, C.Value(new Trigger { OnClick = YesNo.Yes }), Fly(1, area: area, order: order)));

        /// <summary>同上，它朝着一个方向。</summary>
        public static PieceDef Seeker(Area area, Axes axis, params SeekRule[] order)
            => new PieceDef("seeker", "寻路", new Blueprint(Fragile, C.Value(new Trigger { OnClick = YesNo.Yes }), Ways(axis), Fly(1, area: area, order: order)));

        static ComponentValue Ways(Axes axes = Axes.Horizontal | Axes.Vertical) => C.Value(new PieceAxis { Options = axes });

        /// <summary>和内容里的无人机一样。</summary>
        public static readonly SeekRule[] Usual = { SeekRule.Cover, SeekRule.Obstacle, SeekRule.ExplosionOnly, SeekRule.LowestHealth };

        static readonly (char Letter, PieceDef Piece)[] Extra =
        {
            ('*', new PieceDef("bomb", "炸弹", new Blueprint(
                Fragile, C.Value<Swappable>(), C.Value<Fallable>(), ClickOrSwap, Blast(AreaShape.Square, 5)))),
            ('n', new PieceDef("steady-bomb", "稳炸弹", new Blueprint(
                C.Value(new Health { Max = 1, Takes = DamageKinds.Splash }), C.Value(new Trigger { OnClick = YesNo.Yes }),
                Blast(AreaShape.Square, 3)))),
            ('d', new PieceDef("drone", "无人机", new Blueprint(
                Fragile, C.Value<Swappable>(), C.Value<Fallable>(), ClickOrSwap, Blast(AreaShape.Cross, 3), Fly(1, order: Usual)))),
            ('D', new PieceDef("drones", "双无人机", new Blueprint(Fragile, Blast(AreaShape.Cross, 3), Fly(3, order: Usual)))),
            ('m', new PieceDef("match-seeker", "寻匹配", new Blueprint(Fragile, C.Value(new Trigger { OnClick = YesNo.Yes }), Fly(1, DamageKinds.Match, order: Usual)))),
            ('S', new PieceDef("stone", "石头", new Blueprint())),
            ('o', new PieceDef("block", "障碍", new Blueprint(Tough), width: 2, height: 2)),
            ('c', new PieceDef("block-per-cell", "按格障碍", new Blueprint(Tough, C.Value<HitPerCell>()), width: 2, height: 2)),
            ('g', new PieceDef("green-block", "绿障碍", new Blueprint(C.Value(new PieceColor { Options = Colors.Green }), Thin))),
            ('x', new PieceDef("box", "箱子", new Blueprint(Beside))),
            ('t', new PieceDef("iron", "铁块", new Blueprint(C.Value(new Health { Max = 9, Takes = DamageKinds.Explosion })))),
            ('q', new PieceDef("green-box", "绿箱子", new Blueprint(C.Value(new PieceColor { Options = Colors.Green }), Beside))),
            ('b', new PieceDef("lid", "罩子", new Blueprint(C.Value(new Health { Max = 1, Takes = DamageKinds.Splash })), Layer.Cover)),
            ('i', new PieceDef("ice", "冰", new Blueprint(
                C.Value(new Health { Max = 2, Takes = DamageKinds.Match | DamageKinds.Explosion })), Layer.Cover)),
            ('w', new PieceDef("wide-ice", "大冰", new Blueprint(Thin), Layer.Cover, 2, 2)),
            ('/', new PieceDef("rocket", "火箭", new Blueprint(
                Fragile, C.Value<Swappable>(), C.Value<Fallable>(), ClickOrSwap, Blast(AreaShape.Line, 1), Ways()))),
            ('+', new PieceDef("rocket-rocket", "火箭+火箭", new Blueprint(Fragile, Blast(AreaShape.LineCross, 1)))),
            ('#', new PieceDef("rocket-bomb", "火箭+炸弹", new Blueprint(Fragile, Blast(AreaShape.LineCross, 3)))),
            ('~', new PieceDef("drone-rocket", "无人机+火箭", new Blueprint(
                Fragile, Blast(AreaShape.Cross, 3), Fly(1, area: new Area(AreaShape.Line), order: Usual), Ways()))),
        };

        /// <summary>同一种棋子，方向不同就写成不同的字符。</summary>
        static readonly (char Letter, char Piece, Axes Axis)[] Directed =
        {
            ('-', '/', Axes.Horizontal), ('|', '/', Axes.Vertical), ('!', '~', Axes.Vertical), ('~', '~', Axes.Horizontal),
        };

        public static readonly IReadOnlyList<PieceDef> Pieces = new[] { Fruit }.Concat(Extra.Select(e => e.Piece)).ToArray();

        public static int IndexOf(string id) => Pieces.Select((piece, i) => (piece, i)).First(p => p.piece.Id == id).i;

        /// <summary>只消除，什么也不生成。</summary>
        public static readonly BoardRules Rules = new BoardRules(new[]
        {
            new MatchRule(new MatchShape(new[] { "##", "##" })),
            new MatchRule(new MatchShape(new[] { "###" })),
        });

        /// <summary>田字合成无人机，两个无人机组合成双无人机。</summary>
        public static BoardRules DroneRules(bool trigger = false) => new BoardRules(new[]
        {
            new MatchRule(new MatchShape(new[] { "##", "##" }), IndexOf("drone"), trigger),
            new MatchRule(new MatchShape(new[] { "###" })),
        }, new[] { new CombineRule(IndexOf("drone"), IndexOf("drone"), IndexOf("drones")) });

        /// <summary>横着四个生成竖火箭，竖着四个生成横火箭，加上火箭的三种组合。</summary>
        public static readonly BoardRules RocketRules = new BoardRules(new[]
        {
            new MatchRule(new MatchShape(new[] { "####" }, rotate: false), IndexOf("rocket"), axis: Axes.Vertical),
            new MatchRule(new MatchShape(new[] { "#", "#", "#", "#" }, rotate: false), IndexOf("rocket"), axis: Axes.Horizontal),
            new MatchRule(new MatchShape(new[] { "##", "##" }), IndexOf("drone")),
            new MatchRule(new MatchShape(new[] { "###" })),
        }, new[]
        {
            new CombineRule(IndexOf("rocket"), IndexOf("rocket"), IndexOf("rocket-rocket")),
            new CombineRule(IndexOf("rocket"), IndexOf("bomb"), IndexOf("rocket-bomb")),
            new CombineRule(IndexOf("drone"), IndexOf("rocket"), IndexOf("drone-rocket")),
        });

        public static GameConfig Config(string[] main, string[] cover = null, bool refill = false, int moves = 10, BoardRules rules = null, PieceDef custom = null)
        {
            int width = main[0].Length, height = main.Length;
            var placements = new List<Placement>();
            foreach (var grid in cover == null ? new[] { main } : new[] { main, cover })
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        char letter = grid[y][x];
                        if (letter == '.' || letter == ' ') continue;
                        int color = ColorLetters.IndexOf(letter);
                        var directed = Directed.FirstOrDefault(d => d.Letter == letter);
                        if (directed.Axis != Axes.None) letter = directed.Piece;
                        placements.Add(color >= 0
                            ? new Placement(0, y * width + x, (Colors)(1 << color))
                            : new Placement(letter == '?' ? Pieces.Count : 1 + Array.FindIndex(Extra, e => e.Letter == letter), y * width + x, directed.Axis));
                    }
            return new GameConfig(custom == null ? Pieces : Pieces.Append(custom).ToArray(), rules ?? Rules, new LevelDef
            {
                Id = "test",
                Width = width,
                Height = height,
                Moves = moves,
                Colors = AllColors,
                Exists = main.SelectMany(row => row).Select(c => c != ' ').ToArray(),
                Placements = placements,
                Spawns = refill ? new[] { new SpawnWeight(0, 1) } : new SpawnWeight[0],
            });
        }

        /// <summary>全是随机水果的盘面；<paramref name="bombs"/> 是百分之几换成炸弹。</summary>
        public static GameConfig Random(int width, int height, int moves = 1000, Colors colors = AllColors, int bombs = 0, BoardRules rules = null) => new GameConfig(Pieces, rules ?? Rules, new LevelDef
        {
            Id = "random",
            Width = width,
            Height = height,
            Moves = moves,
            Colors = colors,
            Exists = Enumerable.Repeat(true, width * height).ToArray(),
            RandomCells = Enumerable.Range(0, width * height).ToArray(),
            Spawns = bombs == 0 ? new[] { new SpawnWeight(0, 1) } : new[] { new SpawnWeight(0, 100 - bombs), new SpawnWeight(1, bombs) },
        });

        /// <summary>把棋子层画回文字。</summary>
        public static string[] Draw(GameState state)
        {
            var board = state.Board;
            var rows = new string[board.Height];
            for (int y = 0; y < board.Height; y++)
                for (int x = 0; x < board.Width; x++)
                {
                    int cell = board.Cell(x, y);
                    var e = board.At(Layer.Main, cell);
                    rows[y] += !board.Exists(cell) ? ' '
                        : e.IsNone ? '.'
                        : state.World.TryGet(e, out PieceColor color) ? ColorLetters[ColorIndex(color.Value)]
                        : state.World.TryGet(e, out PieceAxis axis) ? Directed.First(d => d.Piece == LetterOf(state, e) && d.Axis == axis.Value).Letter
                        : LetterOf(state, e);
                }
            return rows;
        }

        static char LetterOf(GameState state, Entity e) => Extra[state.World.Get<Unit>(e).Piece - 1].Letter;

        static int ColorIndex(Colors color) => System.Numerics.BitOperations.TrailingZeroCount((int)color);

        public static int HealthAt(GameState state, int x, int y) => state.World.Get<Health>(state.Board.Top(state.Board.Cell(x, y))).Current;
    }
}
