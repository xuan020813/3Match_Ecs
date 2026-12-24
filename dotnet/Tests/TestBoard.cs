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
    /// <c>@</c> 是彩球，<c>&amp;</c> 是彩球+彩球；<c>1</c>、<c>2</c>、<c>3</c> 是彩球加炸弹、横火箭、无人机，<c>4</c> 是竖着的彩球加火箭，<c>f</c> 是只飞、不炸的无人机。
    /// <c>%</c> 是超级彩球，<c>$</c> 是全盘炸两遍的，<c>5</c> 是超级彩球加炸弹。
    /// <c>x</c> 吃溅射的箱子，<c>t</c> 只吃爆炸的铁块，<c>q</c> 吃溅射的绿箱子；覆盖层上 <c>i</c> 是冰，<c>w</c> 是 2×2 的冰，<c>b</c> 是吃溅射的罩子；地面层上 <c>s</c> 是雪，<c>u</c> 是 2×2 的雪。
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

        static ComponentValue Blast(AreaShape shape, int size, int times = 1) => C.Value(new Explosion { Area = new Area(shape, size), Damage = 1, Count = times });
        static ComponentValue Fly(int count, DamageKinds kind = DamageKinds.Explosion, Area? area = null, params SeekRule[] order)
            => C.Value(new Seek { Order = new SeekOrder(order), Count = count, Kind = kind, Area = area ?? new Area(AreaShape.Cell), Damage = 1 });

        /// <summary>点一下就飞一次的棋子，终点规则和伤害范围由测试定。在盘面里写成 <c>?</c>。</summary>
        public static PieceDef Seeker(Area area, params SeekRule[] order)
            => new PieceDef("seeker", "寻路", new Blueprint(Fragile, C.Value(new Trigger { OnClick = YesNo.Yes }), Fly(1, area: area, order: order)));

        /// <summary>同上，它朝着一个方向。</summary>
        public static PieceDef Seeker(Area area, Axes axis, params SeekRule[] order)
            => new PieceDef("seeker", "寻路", new Blueprint(Fragile, C.Value(new Trigger { OnClick = YesNo.Yes }), Ways(axis), Fly(1, area: area, order: order)));

        static ComponentValue Ways(Axes axes = Axes.Horizontal | Axes.Vertical) => C.Value(new PieceAxis { Options = axes });

        /// <summary>点一下就炸 3×3，连着炸 <paramref name="times"/> 遍。在盘面里写成 <c>?</c>。</summary>
        public static PieceDef Blaster(int times)
            => new PieceDef("blaster", "连炸", new Blueprint(Fragile, C.Value(new Trigger { OnClick = YesNo.Yes }), Blast(AreaShape.Square, 3, times)));

        /// <summary>和内容里的无人机一样。</summary>
        public static readonly SeekRule[] Usual = { SeekRule.Cover, SeekRule.Obstacle, SeekRule.ExplosionOnly, SeekRule.LowestHealth };

        static readonly (char Letter, PieceDef Piece)[] Basic =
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
            ('s', new PieceDef("snow", "雪", new Blueprint(
                C.Value(new Health { Max = 2, Takes = DamageKinds.Match | DamageKinds.Explosion })), Layer.Ground)),
            ('u', new PieceDef("wide-snow", "大雪", new Blueprint(Tough), Layer.Ground, 2, 2)),
            ('/', new PieceDef("rocket", "火箭", new Blueprint(
                Fragile, C.Value<Swappable>(), C.Value<Fallable>(), ClickOrSwap, Blast(AreaShape.Line, 1), Ways()))),
            ('+', new PieceDef("rocket-rocket", "火箭+火箭", new Blueprint(Fragile, Blast(AreaShape.LineCross, 1)))),
            ('#', new PieceDef("rocket-bomb", "火箭+炸弹", new Blueprint(Fragile, Blast(AreaShape.LineCross, 3)))),
            ('~', new PieceDef("drone-rocket", "无人机+火箭", new Blueprint(
                Fragile, Blast(AreaShape.Cross, 3), Fly(1, area: new Area(AreaShape.Line), order: Usual), Ways()))),
            ('f', new PieceDef("flyer", "只飞的无人机", new Blueprint(Fragile, C.Value<Swappable>(), C.Value<Fallable>(), ClickOrSwap, Fly(1, order: Usual)))),
            ('@', new PieceDef("ball", "彩球", new Blueprint(Fragile, C.Value<Swappable>(), C.Value<Fallable>(), ClickOrSwap, C.Value(new ColorBall { Count = 1 })))),
            ('&', new PieceDef("ball-ball", "彩球+彩球", new Blueprint(Fragile, Blast(AreaShape.Board, 1)))),
            ('%', new PieceDef("super-ball", "超级彩球", new Blueprint(Fragile, C.Value<Swappable>(), C.Value<Fallable>(), ClickOrSwap, C.Value(new ColorBall { Count = 2 })))),
            ('$', new PieceDef("super-both", "超级彩球+彩球", new Blueprint(Fragile, Blast(AreaShape.Board, 1, times: 2)))),
        };

        static readonly (char Letter, PieceDef Piece)[] Extra = Basic.Concat(new[]
        {
            ('1', new PieceDef("ball-bomb", "彩球+炸弹", new Blueprint(Fragile, Turn("bomb")))),
            ('2', new PieceDef("ball-rocket", "彩球+火箭", new Blueprint(Fragile, Turn("rocket"), Ways()))),
            ('3', new PieceDef("ball-drone", "彩球+无人机", new Blueprint(Fragile, Turn("flyer")))),
            ('5', new PieceDef("super-bomb", "超级彩球+炸弹", new Blueprint(Fragile, Turn("bomb", colors: 2)))),
        }).ToArray();

        /// <summary>把选中的颜色转换为这种棋子。水果排在最前面，所以要加一。</summary>
        static ComponentValue Turn(string id, int colors = 1) => C.Value(new ColorBall { Count = colors, Into = PieceRef.To(1 + Array.FindIndex(Basic, basic => basic.Piece.Id == id)) });

        /// <summary>同一种棋子，方向不同就写成不同的字符。</summary>
        static readonly (char Letter, char Piece, Axes Axis)[] Directed =
        {
            ('-', '/', Axes.Horizontal), ('|', '/', Axes.Vertical), ('!', '~', Axes.Vertical), ('~', '~', Axes.Horizontal), ('2', '2', Axes.Horizontal), ('4', '2', Axes.Vertical),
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

        /// <summary>五个一条生成彩球，加上彩球的四种组合；别的和 <see cref="RocketRules"/> 一样。</summary>
        public static readonly BoardRules BallRules = new BoardRules(
            RocketRules.Matches.Prepend(new MatchRule(new MatchShape(new[] { "#####" }), IndexOf("ball"))).ToArray(),
            RocketRules.Combines.Concat(new[]
            {
                new CombineRule(IndexOf("ball"), IndexOf("ball"), IndexOf("ball-ball")),
                new CombineRule(IndexOf("ball"), IndexOf("bomb"), IndexOf("ball-bomb")),
                new CombineRule(IndexOf("ball"), IndexOf("rocket"), IndexOf("ball-rocket")),
                new CombineRule(IndexOf("ball"), IndexOf("drone"), IndexOf("ball-drone")),
            }).ToArray());

        /// <summary>带着 super 开局，彩球就换成超级彩球；别的和 <see cref="BallRules"/> 一样，再加上超级彩球的组合。</summary>
        public static readonly BoardRules SuperRules = new BoardRules(BallRules.Matches, BallRules.Combines.Concat(new[]
        {
            new CombineRule(IndexOf("super-ball"), IndexOf("super-ball"), IndexOf("super-both")),
            new CombineRule(IndexOf("super-ball"), IndexOf("ball"), IndexOf("super-both")),
            new CombineRule(IndexOf("super-ball"), IndexOf("bomb"), IndexOf("super-bomb")),
        }).ToArray(), new[] { Replace("super", "ball", "super-ball") });

        public static ReplaceRule Replace(string key, string from, string to) => new ReplaceRule(key, IndexOf(from), IndexOf(to));

        public static GameConfig Config(string[] main, string[] cover = null, bool refill = false, int moves = 10, BoardRules rules = null, PieceDef custom = null, string[] ground = null)
        {
            int width = main[0].Length, height = main.Length;
            var placements = new List<Placement>();
            foreach (var grid in new[] { main, cover, ground }.Where(grid => grid != null))
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        char letter = grid[y][x];
                        if (letter == '.' || letter == ' ') continue;
                        int color = ColorLetters.IndexOf(letter);
                        var directed = Directed.FirstOrDefault(d => d.Letter == letter);
                        if (directed.Axis != Axes.None) letter = directed.Piece;
                        placements.Add(color >= 0
                            ? new Placement(0, y * width + x, Opening<PieceColor>(1 << color))
                            : new Placement(letter == '?' ? Pieces.Count : 1 + Array.FindIndex(Extra, e => e.Letter == letter), y * width + x, directed.Axis == Axes.None ? new Opening[0] : new[] { Opening<PieceAxis>((int)directed.Axis) }));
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

        /// <summary>这个组件上可以单独设的那一项，设成这样。</summary>
        public static Opening Opening<T>(int value) where T : unmanaged => new Opening(GameComponents.All.Get<T>().Openings.Single(), value);

        /// <summary>全是随机水果的盘面；<paramref name="bombs"/> 是百分之几换成炸弹，<paramref name="also"/> 里的各再加几个。</summary>
        public static GameConfig Random(int width, int height, int moves = 1000, Colors colors = AllColors, int bombs = 0, BoardRules rules = null, params string[] also) => new GameConfig(Pieces, rules ?? Rules, new LevelDef
        {
            Id = "random",
            Width = width,
            Height = height,
            Moves = moves,
            Colors = colors,
            Exists = Enumerable.Repeat(true, width * height).ToArray(),
            RandomCells = Enumerable.Range(0, width * height).ToArray(),
            Spawns = new[] { new SpawnWeight(0, 100 - bombs), new SpawnWeight(1, bombs) }.Concat(also.Select(id => new SpawnWeight(IndexOf(id), 4))).Where(spawn => spawn.Weight > 0).ToArray(),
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

        static char LetterOf(GameState state, Entity e) => state.World.Get<Unit>(e).Piece is var piece && piece < Pieces.Count ? Extra[piece - 1].Letter : '?';

        static int ColorIndex(Colors color) => System.Numerics.BitOperations.TrailingZeroCount((int)color);

        /// <summary>地面还剩几点血，已经没有了就是 0。</summary>
        public static int GroundAt(GameState state, int cell) 
        {
            var ground = state.Board.At(Layer.Ground, cell);
            return ground.IsNone ? 0 : state.World.Get<Health>(ground).Current;
        }

        public static int HealthAt(GameState state, int x, int y) => state.World.Get<Health>(state.Board.Top(state.Board.Cell(x, y))).Current;

        /// <summary>写成 <c>?</c> 的那几颗，在关卡里单独设过这几项。</summary>
        public static GameConfig Set(this GameConfig config, params Opening[] openings)
        {
            config.Level.Placements = config.Level.Placements.Select(p => p.Piece == Pieces.Count ? new Placement(p.Piece, p.Cell, openings) : p).ToArray();
            return config;
        }
    }
}
