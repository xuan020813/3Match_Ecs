using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Match3.Authoring;
using Match3.Client;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Match3.Tests.EditMode
{
    /// <summary>
    /// 谁等谁：一件事只等引起它的，和它要碰的；不相干的同时演。
    /// 盘面用文字摆：大写字母是水果，<c>d</c> 无人机，<c>@</c> 彩球，<c>*</c> 炸弹，<c>x</c> 吃溅射的箱子（只在测试里有）。不补充，水果上面空了也没有新的掉下来。
    /// </summary>
    public partial class BoardPlayerTests
    {
        const float Frame = 1f / 60f;

        GameConfig content;
        List<PieceDef> pieces;
        List<PieceView> views;
        Scene scene;
        Transform root;
        BoardPlayer player;
        BoardRunner runner;
        BoardTiming pace;   // player 用的那一份
        Goal[] goals;   // 下一次点击用的关卡目标
        BoardRules rules;   // 手搭的盘面用的。和正式的一样，只是不洗牌：它们常常本来就没有能走的

        // 开局时在哪一格的棋子，什么时候做了什么。
        readonly Dictionary<PieceView, Vector2Int> places = new Dictionary<PieceView, Vector2Int>();
        readonly List<(Vector2Int Place, PieceAct Act, float Time)> acts = new List<(Vector2Int, PieceAct, float)>();
        // 从头到尾全部的，包括这一步里才出现的。
        readonly List<(PieceView Piece, PieceAct Act, float Time, float Seconds)> all = new List<(PieceView, PieceAct, float, float)>();
        float now;

        static SpriteRenderer Cell => AssetDatabase.LoadAssetAtPath<SpriteRenderer>("Assets/Client/Cell.prefab");
        static BoardGround Ground => AssetDatabase.LoadAssetAtPath<BoardGround>(GameAssets.Root + LevelAssets.GroundPlace);

        [SetUp]
        public void SetUp()
        {
            runner = new BoardRunner();
            goals = new Goal[0];
            content = new ContentPack(ContentFiles.FromDirectory("Assets/HotUpdate/Content")).Level("demo");
            rules = new BoardRules(content.Rules.Matches, content.Rules.Combines, content.Rules.Replaces);
            var health = new Health { Max = 3, Takes = DamageKinds.Splash | DamageKinds.Explosion };
            pieces = content.Pieces.Append(new PieceDef("box", "箱子", new Blueprint(GameComponents.All.Value(health))))
                .Append(new PieceDef("wide-box", "大箱子", new Blueprint(GameComponents.All.Value(health)), width: 3, height: 2))
                .Append(new PieceDef("snow", "雪", new Blueprint(GameComponents.All.Value(new Health { Max = 2, Takes = DamageKinds.Match | DamageKinds.Explosion })), Layer.Ground))
                .Append(new PieceDef("ice", "冰", new Blueprint(GameComponents.All.Value(new Health { Max = 1, Takes = DamageKinds.Match | DamageKinds.Explosion })), Layer.Cover)).Concat(Obstacles()).ToList();
            pieces.AddRange(Kinds(pieces));
            legend.Clear();
            tweak = null;
            var fallback = AssetDatabase.LoadAssetAtPath<GameObject>(GameAssets.Root + LevelAssets.Fallback);
            views = content.Pieces.Select(piece => AssetDatabase.LoadAssetAtPath<PieceAsset>(PieceAsset.PathOf(piece.Id)).Prefab)
                .Concat(Enumerable.Repeat(fallback, pieces.Count - content.Pieces.Count)).Select(prefab => prefab.GetComponent<PieceView>()).ToList();
            scene = EditorSceneManager.NewPreviewScene();
            root = new GameObject("Board").transform;
            SceneManager.MoveGameObjectToScene(root.gameObject, scene);
            player = new BoardPlayer(root, Cell, Ground, Color.white, Color.white, pace = new BoardTiming(), views, preparedFx: 0);
            player.Acted += (piece, act, seconds) =>
            {
                all.Add((piece, act, now, seconds));
                if (places.TryGetValue(piece, out var place)) acts.Add((place, act, now));
            };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root.gameObject);
            EditorSceneManager.ClosePreviewScene(scene);
        }

        /// <summary>这里现造的和工程里的同名时，用现造的。</summary>
        int KindOf(string id) => pieces.FindLastIndex(piece => piece.Id == id);

        /// <summary>棋盘上的，装在别的里面的不算。</summary>
        static IEnumerable<Entity> OnBoard(GameState state) => Enumerable.Range(0, state.World.Count).Select(state.World.At).Where(one => state.World.Get<Unit>(one).OnBoard);

        /// <summary>点这一格，一帧一帧播完。</summary>
        void Click(int x, int y, params string[] rows) => Click(x, y, new int[0], rows);

        /// <param name="snow">哪些格子下面铺着雪，血量 2。它们记在 (列, 行 + 100)。</param>
        /// <param name="each">每一帧播完看一眼。</param>
        void Click(int x, int y, int[] snow, string[] rows, Action each = null)
        {
            const string Letters = "RYGBPK";
            int width = rows[0].Length;
            var color = GameComponents.All.Get<PieceColor>().Openings.Single();
            var placements = rows.SelectMany(row => row).Select((letter, cell) => Letters.Contains(letter)
                ? new Placement(KindOf("fruit"), cell, new Opening(color, 1 << Letters.IndexOf(letter)))
                : new Placement(KindOf(letter == 'd' ? "drone" : letter == '@' ? "rainbow" : letter == '*' ? "bomb" : "box"), cell));
            var state = runner.NewGame(new GameConfig(pieces, rules, new LevelDef
            {
                Id = "test", Width = width, Height = rows.Length, Moves = 9, Colors = (Colors)63,
                Exists = Enumerable.Repeat(true, width * rows.Length).ToArray(), Placements = placements.Concat(snow.Select(cell => new Placement(KindOf("snow"), cell))).ToArray(), Goals = goals,
            }), 1);
            Assert.AreEqual(width * rows.Length + snow.Length, OnBoard(state).Count(), "盘面一开局就消掉了一些");
            player.Show(state);
            places.Clear();
            acts.Clear();
            all.Clear();
            for (int cell = 0; cell < width * rows.Length; cell++)
            {
                Assert.IsTrue(player.TryGetView(state.Board.Top(cell), out var view));
                places.Add(view, new Vector2Int(cell % width, cell / width));
                if (player.TryGetView(state.Board.At(Layer.Ground, cell), out var ground)) places.Add(ground, new Vector2Int(cell % width, cell / width + 100));
            }
            now = 0f;
            var result = runner.Step(state, PlayerInput.Click(y * width + x));
            Assert.IsTrue(result.Legal);
            player.Play(result.Events);
            for (; player.Busy && now < 20f; now += Frame)
            {
                player.Advance(Frame);
                each?.Invoke();
            }
            Assert.IsFalse(player.Busy);
        }

        float TimeOf(int x, int y, PieceAct act) => acts.First(one => one.Place == new Vector2Int(x, y) && one.Act == act).Time;

        /// <summary>
        /// 点无人机，十字炸到彩球：彩球还在射，无人机已经飞出去，打完了远处的箱子。十字空出来的那一列马上就掉，彩球要射的那一列等它射完。
        /// 选了等全盘的，每一列都等到彩球射完。
        /// </summary>
        [Test]
        public void A_drone_does_not_wait_for_a_ball_that_is_none_of_its_business([Values] bool all)
        {
            WaitForAll(falls: all);
            Click(1, 2,
                "xYGBYG",
                "YGBGRB",
                "Bd@YRG",
                "GYRBGR",
                "RBRGRY");
            float left = TimeOf(1, 2, PieceAct.Die), over = TimeOf(2, 2, PieceAct.Die);
            Assert.AreEqual(0f, left);
            Assert.Less(TimeOf(1, 2, PieceAct.Fly), left + 0.1f);
            Assert.Less(TimeOf(1, 2, PieceAct.Hit), over - 0.5f);
            Assert.AreEqual(TimeOf(1, 2, PieceAct.Hit), TimeOf(0, 0, PieceAct.Hurt), Frame / 2f, "箱子没有死，被打中的那一刻要换样子");
            Assert.Greater(over, 1.5f, "彩球要射七根");
            Assert.AreEqual(!all, TimeOf(1, 0, PieceAct.Drop) < 0.5f);
            foreach (var drop in acts.Where(one => one.Act == PieceAct.Drop && (all || one.Place.x == 5))) Assert.GreaterOrEqual(drop.Time, over, "第 " + drop.Place + " 格的");
        }

        /// <summary>箱子挨着被射中的，要先受溅射，才轮到无人机打它：早早起飞，慢慢飞，射完的那一刻落地。</summary>
        [Test]
        public void A_drone_flies_slower_when_its_target_is_not_ready()
        {
            Click(1, 2,
                "GYGBYG",
                "YGBGRB",
                "Bd@YRG",
                "xYRBGR",
                "GBRGRY");
            Assert.Less(TimeOf(1, 2, PieceAct.Fly), 0.1f);
            Assert.AreEqual(TimeOf(2, 2, PieceAct.Die), TimeOf(1, 2, PieceAct.Hit), Frame * 1.5f);
        }

        /// <summary>炸弹炸到两个彩球，选中的颜色不一样：一起射，各射各的。炸弹炸到的水果也不等它们。</summary>
        [Test]
        public void Two_balls_shoot_at_the_same_time()
        {
            Click(4, 2,
                "YR@RGRBYG",
                "GYRBRGRBY",
                "YGGR*RGYB",
                "BYRGRBRGY",
                "RBBRGR@YR");
            Assert.AreEqual(TimeOf(2, 0, PieceAct.Shoot), TimeOf(6, 4, PieceAct.Shoot), Frame * 1.5f);
            Assert.AreEqual((3, 9), (Rays(2, 0), Rays(6, 4)));
            Assert.Greater(TimeOf(6, 4, PieceAct.Die), TimeOf(2, 0, PieceAct.Die) + 0.5f);
            Assert.Less(TimeOf(4, 0, PieceAct.Die), 0.15f);

            int Rays(int x, int y) => acts.Count(one => one.Place == new Vector2Int(x, y) && one.Act == PieceAct.Ray);
        }

        /// <summary>雪跟着上面的一起挨打，不多射一根光线；它没了，也不拦着上面的往下掉。</summary>
        [Test]
        public void The_ground_is_hurt_together_with_what_lies_on_it()
        {
            var rows = new[] { "GYB", "R@R", "BGG" };   // 三个绿的，消掉以后不会再连上
            Click(1, 1, new int[0], rows);
            int rays = acts.Count(one => one.Act == PieceAct.Ray);
            float fell = acts.Where(one => one.Act == PieceAct.Drop).Min(one => one.Time);
            Click(1, 1, Enumerable.Range(0, 9).ToArray(), rows);
            Assert.AreEqual(rays, acts.Count(one => one.Act == PieceAct.Ray));
            Assert.AreEqual(fell, acts.Where(one => one.Act == PieceAct.Drop).Min(one => one.Time), Frame / 2f);
            var hurt = acts.Where(one => one.Act == PieceAct.Hurt && one.Place.y >= 100).ToList();
            var died = acts.Where(one => one.Act == PieceAct.Die && one.Place != new Vector2Int(1, 1)).ToList();
            CollectionAssert.AreEquivalent(died.Select(one => one.Place + new Vector2Int(0, 100)).Append(new Vector2Int(1, 101)), hurt.Select(one => one.Place));
            Assert.AreEqual(died[0].Time, hurt.Min(one => one.Time), Frame / 2f);
        }

        /// <summary>地面在格子和棋子之间，覆盖的在棋子上面；棋子层不并组，还是各画各的。换了别的棋子用过的，也要重新排。</summary>
        [Test]
        public void Layers_are_drawn_one_above_the_other()
        {
            player.Show(new Sandbox(new GameConfig(pieces, rules, new LevelDef
            {
                Id = "test", Width = 1, Height = 1, Moves = 9, Colors = (Colors)63, Exists = new[] { true },
                Placements = new[] { new Placement(KindOf("bomb"), 0), new Placement(KindOf("snow"), 0), new Placement(KindOf("ice"), 0) },
            })).State);
            var groups = player.Pieces.Select(piece => piece.GetComponent<SortingGroup>()).ToList();
            Assert.AreEqual(3, groups.Count);
            Assert.IsTrue(groups[0] == null || !groups[0].enabled);
            int cell = SortingLayer.GetLayerValueFromName("Field"), gems = SortingLayer.GetLayerValueFromName("Gems"), special = SortingLayer.GetLayerValueFromName("SuperGem"), effects = SortingLayer.GetLayerValueFromName("VFX");
            Assert.That(SortingLayer.GetLayerValueFromID(groups[1].sortingLayerID), Is.GreaterThan(cell).And.LessThan(gems));
            Assert.That(SortingLayer.GetLayerValueFromID(groups[2].sortingLayerID), Is.GreaterThan(special).And.LessThan(effects));
        }

        /// <summary>占几格的棋子放在那几格的正中，边框正好盖住它们。打中哪一格都算打中它。</summary>
        [Test]
        public void A_piece_of_several_cells_sits_in_the_middle_of_them()
        {
            var sandbox = new Sandbox(new GameConfig(pieces, rules, new LevelDef
            {
                Id = "test", Width = 5, Height = 4, Moves = 9, Colors = (Colors)63, Exists = Enumerable.Repeat(true, 20).ToArray(),
                Placements = new[] { new Placement(KindOf("wide-box"), 6) },
            }));
            player.Show(sandbox.State);
            now = 0f;
            places.Clear();
            acts.Clear();
            Assert.IsTrue(player.TryGetView(sandbox.State.Board.Top(6), out var view));
            Assert.AreEqual(new Vector3(2f, -1.5f, 0f), view.transform.localPosition, "左上角在第 2 列第 2 行，占 3×2");
            var border = view.GetComponentsInChildren<SpriteRenderer>().Single();
            Assert.AreEqual(view.transform.position, border.transform.position);
            Assert.That(border.size.x, Is.InRange(2.8f, 3f));

            places.Add(view, new Vector2Int(1, 1));
            Assert.IsTrue(sandbox.Hit(13, DamageKinds.Explosion));
            player.Play(sandbox.State.Events);
            for (; player.Busy && now < 5f; now += Frame) player.Advance(Frame);
            Assert.AreEqual(1, acts.Count(one => one.Act == PieceAct.Hurt));
        }

        /// <summary>特效只备这一关用得到的：补充的水果，匹配生成的，和它们组合、转换出来的；关卡里摆了别的，再加上那几种。</summary>
        [Test]
        public void Effects_are_prepared_only_for_what_the_level_can_use()
        {
            var special = pieces.Where(piece => (piece.Components.Has(GameComponents.All.Get<Explosion>()) || piece.Components.Has(GameComponents.All.Get<Seek>()) || piece.Components.Has(GameComponents.All.Get<ColorBall>()))
                && piece.Components.TryGet(out Health health) && (health.Takes & DamageKinds.Splash) == 0).Select(piece => piece.Id);   // 怕溅射的是障碍，匹配生成不出来
            var usual = special.Where(id => !id.StartsWith("super-")).Append("fruit").ToList();
            Check(new string[0], new string[0], usual);
            Check(new[] { "vase" }, new string[0], usual.Append("vase"));
            Check(new[] { "nest" }, new string[0], usual.Append("vase").Append("haystack"));   // 放出来的，变成的
            Check(new[] { "super-rainbow" }, new string[0], usual.Concat(special.Where(id => id.StartsWith("super-"))));
            Check(new string[0], new[] { "super_ball" }, special.Where(id => !id.StartsWith("rainbow")).Append("fruit"));   // 彩球全换成了超级彩球

            void Check(string[] placed, string[] keys, IEnumerable<string> expected)
            {
                var level = new LevelDef
                {
                    Id = "test", Width = 5, Height = 5, Moves = 9, Colors = Colors.Red | Colors.Green | Colors.Blue | Colors.Yellow, Exists = Enumerable.Repeat(true, 25).ToArray(),
                    Placements = placed.Select((id, i) => new Placement(KindOf(id), i)).ToArray(), RandomCells = Enumerable.Range(5, 20).ToArray(), Spawns = new[] { new SpawnWeight(KindOf("fruit"), 1) },
                };
                var board = new GameObject("Prepared").transform;
                var other = new GameObject("Expected").transform;
                try
                {
                    var one = new BoardPlayer(board, Cell, Ground, Color.white, Color.white, new BoardTiming(), views, preparedFx: 2);
                    var state = new BoardRunner().NewGame(new GameConfig(pieces, content.Rules, level), 1, keys);
                    one.Show(state);
                    one.Show(state);
                    var pool = new FxPool(other);
                    foreach (string id in expected) views[KindOf(id)].PrepareFx(pool, 2);
                    CollectionAssert.AreEquivalent(Names(other), Names(board), string.Join("、", placed.Concat(keys)));
                }
                finally
                {
                    Object.DestroyImmediate(board.gameObject);
                    Object.DestroyImmediate(other.gameObject);
                }
            }

            List<string> Names(Transform parent) => parent.Find("Fx").Cast<Transform>().Select(child => child.name).ToList();
        }

        // ---- 放出、搬动、回血、换色，和关卡目标 ----

        /// <summary>
        /// 放出、搬动这些还没有正式的组件用，造一个系统来做。它们不对外公开，所以用反射。
        /// </summary>
        sealed class Doer : IOnDied, IOnAttacksDone, IOnFirstFall, IOnTurnEnd
        {
            public delegate Entity Releasing(GameState state, Entity source, int from, int piece, int to, Traits traits, int batch);
            public delegate void Moving(GameState state, ReadOnlySpan<(Entity Entity, int To)> moves);

            public static readonly Releasing Release = Find<Releasing>("Release");
            public static readonly Moving Move = Find<Moving>("Move");
            public static readonly Func<GameState, int> NewBatch = Find<Func<GameState, int>>("NewBatch");
            public static readonly Func<GameState, int, bool> CanBeReplaced = Find<Func<GameState, int, bool>>("CanBeReplaced");
            public static readonly Action<GameState, Entity, Entity> Exchange = Find<Action<GameState, Entity, Entity>>("Exchange");
            public static readonly Action<GameState, Entity, int> Heal = Find<Action<GameState, Entity, int>>("Heal");
            public static readonly Action<GameState, Entity, Colors> Recolor = Find<Action<GameState, Entity, Colors>>("Recolor");

            static T Find<T>(string name) where T : Delegate => (T)Delegate.CreateDelegate(typeof(T), typeof(BoardRunner).Assembly.GetType("Match3.Game.BoardActions"), name);

            public Action<GameState, Entity> Died;
            public Action<GameState> AttacksDone, FirstFall, TurnEnd;

            public void OnDied(GameState state, Entity entity) => Died?.Invoke(state, entity);
            public void OnAttacksDone(GameState state) => AttacksDone?.Invoke(state);
            public void OnFirstFall(GameState state) => FirstFall?.Invoke(state);
            public void OnTurnEnd(GameState state) => TurnEnd?.Invoke(state);

            /// <summary>平常的系统，后面加上它。</summary>
            public BoardRunner Runner()
            {
                var usual = (IReadOnlyList<IReaction>)typeof(BoardRunner).Assembly.GetType("Match3.Game.GameSystems").GetField("Reactions").GetValue(null);
                return (BoardRunner)Activator.CreateInstance(typeof(BoardRunner), BindingFlags.NonPublic | BindingFlags.Instance, null, new object[] { usual.Append(this).ToList() }, null);
            }
        }

        static Entity Main(GameState state, int cell) => state.Board.At(Layer.Main, cell);

        /// <summary>炸弹死后放出两个：一起起飞，走抛物线，盖在别的上面，同时落地；被顶替的等落到了才不见。要落到的那两列，落地了才开始下落。</summary>
        [Test]
        public void Released_pieces_fly_together_and_take_the_place_of_others_when_they_land()
        {
            var timing = new BoardTiming();
            var source = Entity.None;
            var doer = new Doer();
            doer.Died = (state, entity) => source = source.IsNone ? entity : source;
            doer.AttacksDone = state =>
            {
                if (Main(state, 6).IsNone || state.World.Get<Unit>(Main(state, 6)).Piece != KindOf("fruit")) return;
                int batch = Doer.NewBatch(state);
                foreach (int to in new[] { 6, 26 }) Doer.Release(state, source, 27, KindOf("rocket"), to, default, batch);
            };
            runner = doer.Runner();
            float highest = float.MinValue;
            Click(0, 3, new int[0], new[] { "GYRYRBGRY", "YRYRYGRYB", "GYRGRBYGB", "*RYRYGRBY" }, () =>
            {
                foreach (var one in all.Where(one => one.Act == PieceAct.Release && now < one.Time + one.Seconds - Frame))
                {
                    highest = Mathf.Max(highest, one.Piece.transform.localPosition.y);
                    Assert.IsTrue(one.Piece.TryGetComponent(out SortingGroup raised) && raised.enabled);
                }
            });

            var flights = all.Where(one => one.Act == PieceAct.Release).ToList();
            float start = TimeOf(0, 3, PieceAct.Die);
            CollectionAssert.AreEqual(new[] { (start, timing.Release), (start, timing.Release) }, flights.Select(one => (one.Time, one.Seconds)));
            Assert.AreEqual(start + timing.Release, TimeOf(6, 0, PieceAct.Die), Frame);
            Assert.AreEqual(TimeOf(6, 0, PieceAct.Die), TimeOf(8, 2, PieceAct.Die));
            Assert.AreEqual(2, all.Count(one => one.Act == PieceAct.Land && one.Time == TimeOf(6, 0, PieceAct.Die) && flights.Any(flight => flight.Piece == one.Piece)));
            Assert.That(highest, Is.InRange(0.1f, timing.ReleaseHeight), "从第 4 行飞到第 1 行，要拱到第 1 行上面");
            Assert.IsFalse(flights[0].Piece.GetComponent<SortingGroup>().enabled, "落地以后放回平常的层");
            foreach (var drop in acts.Where(one => one.Act == PieceAct.Drop && (one.Place.x == 6 || one.Place.x == 8))) Assert.GreaterOrEqual(drop.Time, TimeOf(6, 0, PieceAct.Die));
        }

        /// <summary>箱子打掉以后在原地放出一个：没有等别的，从小变大。</summary>
        [Test]
        public void A_piece_released_in_place_grows()
        {
            var doer = new Doer();
            doer.Died = (state, entity) =>
            {
                var unit = state.World.Get<Unit>(entity);
                if (unit.Piece == KindOf("bomb")) Doer.Release(state, entity, unit.Cell, KindOf("box"), unit.Cell, default, 0);
            };
            runner = doer.Runner();
            var sizes = new List<float>();
            Click(1, 1, new int[0], new[] { "GYR", "Y*Y", "GYR" }, () => sizes.AddRange(all.Where(one => one.Act == PieceAct.Release).Select(one => one.Piece.transform.localScale.x)));
            var grown = all.Single(one => one.Act == PieceAct.Release);
            Assert.AreEqual((TimeOf(1, 1, PieceAct.Die), new BoardTiming().Grow), (grown.Time, grown.Seconds));
            Assert.Less(sizes[0], 0.3f);
            CollectionAssert.IsOrdered(sizes);
            Assert.AreEqual(1f, sizes.Last());
        }

        /// <summary>打完以后几颗转一圈，同时走，同时到。和它们不相干的爆炸照常。</summary>
        [Test]
        public void Pieces_of_one_batch_move_at_the_same_time()
        {
            var doer = new Doer();
            bool done = false;
            doer.AttacksDone = state =>
            {
                if (done) return;
                done = true;
                Doer.Move(state, new[] { (Main(state, 6), 7), (Main(state, 7), 16), (Main(state, 16), 6) });
            };
            runner = doer.Runner();
            Click(0, 1, "GYRYRBGRY", "*RYRYGRYB", "GYRGRBYGB");
            var moves = all.Where(one => one.Act == PieceAct.Move).ToList();
            Assert.AreEqual(3, moves.Count);
            Assert.AreEqual(1, moves.Select(one => (one.Time, one.Seconds)).Distinct().Count());
            Assert.AreEqual(new BoardTiming().Move, moves[0].Seconds);
            Assert.GreaterOrEqual(moves[0].Time, TimeOf(0, 1, PieceAct.Die));
        }

        /// <summary>挨打、死亡中间夹着目标进度：射线、起飞这些的时间都和没有写目标时一样。</summary>
        [Test]
        public void Goals_do_not_change_when_things_are_played()
        {
            var rows = new[] { "YR@RGRBYG", "GYRBRGRBY", "YGGR*RGYB", "BYRGRBRGY", "RBBRGR@YR" };
            Click(4, 2, rows);
            var usual = acts.ToList();
            Assert.AreEqual(12, usual.Count(one => one.Act == PieceAct.Ray));
            goals = new[] { new Goal(KindOf("fruit"), CountKind.Cleared, 100), new Goal(KindOf("fruit"), CountKind.Struck, 100), new Goal(KindOf("fruit"), CountKind.HealthLost, 100, Colors.Red), new Goal(KindOf("rainbow"), CountKind.Cleared, Goal.All) };
            Click(4, 2, rows);
            CollectionAssert.AreEqual(usual, acts);
        }

        /// <summary>换了色就画那种颜色，死亡特效也跟着换。</summary>
        [Test]
        public void A_recolored_piece_looks_like_its_new_color()
        {
            var doer = new Doer();
            bool done = false;
            doer.AttacksDone = state =>
            {
                if (!done) Doer.Recolor(state, Main(state, 8), Colors.Pink);
                done = true;
            };
            runner = doer.Runner();
            Click(0, 1, "GYRYRBGRY", "*RYRYGRYB", "GYRGRBYGB");
            var piece = all.Single(one => one.Act == PieceAct.Recolor).Piece;
            var expected = Object.Instantiate(views[KindOf("fruit")], root);
            expected.Prepare();
            expected.Show(pieces[KindOf("fruit")], Colors.Pink, 1);
            Assert.IsNotNull(expected.Look.Shown);
            Assert.AreEqual(expected.Look.Shown, piece.Look.Shown);
        }

        /// <summary>
        /// 特殊棋子很多的盘面随便玩，每一步播完，画面都和局面一样（不一样会报错误日志，测试就不通过）。
        /// 一帧很长的时候，一帧里要演好几件事，也一样。
        /// </summary>
        /// <param name="stir">每一步还随便放出、搬动、回血、换色，关卡也写了目标；播完和重新摆一遍比，样子、大小、层次也要一样。</param>
        [Test]
        public void The_screen_always_ends_up_like_the_board([Values(Frame, 0.35f)] float frame, [Values(false, true)] bool stir)
        {
            var seen = new HashSet<EventKind>();
            var mixer = new Mixer(KindOf);
            if (stir)
            {
                runner = mixer.Doer.Runner();
                goals = new[] { new Goal(KindOf("fruit"), CountKind.Cleared, 500), new Goal(KindOf("box"), CountKind.Struck, 100), new Goal(KindOf("bomb"), CountKind.Cleared, Goal.All) };
            }
            for (ulong seed = 1; seed <= 15; seed++)
            {
                var picker = new Rng(seed);
                var cells = Enumerable.Range(0, 81).ToList();
                var special = new List<Placement>();
                (mixer.Rng, mixer.On) = (new Rng(seed + 100), false);
                if (stir)   // 一个占 3×2 的
                {
                    special.Add(new Placement(KindOf("wide-box"), 30));
                    cells.RemoveAll(cell => cell % 9 >= 3 && cell % 9 < 6 && cell / 9 >= 3 && cell / 9 < 5);
                }
                foreach (var id in new[] { "rainbow", "rainbow", "rainbow", "drone", "drone", "drone", "drone", "bomb", "bomb", "rocket", "rocket", "box", "box", "box" })
                {
                    int cell = cells[picker.Range(cells.Count)];
                    cells.Remove(cell);
                    special.Add(new Placement(KindOf(id), cell));
                }
                // 一半铺雪，再冻住几格。
                special.AddRange(Enumerable.Range(0, 81).Where(cell => (cell + (int)seed) % 2 == 0).Select(cell => new Placement(KindOf("snow"), cell)));
                special.AddRange(Enumerable.Range(0, 6).Select(i => new Placement(KindOf("ice"), 5 + i * 13)));
                var state = runner.NewGame(new GameConfig(pieces, content.Rules, new LevelDef
                {
                    Id = "test", Width = 9, Height = 9, Moves = 12, Colors = (Colors)31,
                    Exists = Enumerable.Repeat(true, 81).ToArray(), Placements = special.ToArray(), RandomCells = cells.ToArray(), Spawns = new[] { new SpawnWeight(KindOf("fruit"), 1) }, Goals = goals,
                }), seed, seed % 3 == 0 ? new[] { "super_ball" } : null);
                player.Show(state);
                mixer.On = true;
                while (RandomPlayer.TryStep(runner, state, ref picker, out _, out var result))
                {
                    player.Play(result.Events);
                    float left = 30f;
                    for (; player.Busy && left > 0f; left -= frame) player.Advance(frame);
                    Assert.IsFalse(player.Busy);
                    if (!stir) continue;
                    foreach (var e in result.Events) seen.Add(e.Kind);
                    var played = Looks(state);
                    player.Show(state);
                    CollectionAssert.AreEqual(Looks(state), played, "第 " + seed + " 局第 " + state.StepCount + " 步");
                }
            }
            if (stir) CollectionAssert.IsSubsetOf(new[] { EventKind.Released, EventKind.Moved, EventKind.Healed, EventKind.Recolored, EventKind.GoalChanged }, seen);
        }

        /// <summary>画面上的每一颗：在哪里，多大，什么样子，哪一层。</summary>
        List<string> Looks(GameState state)
        {
            var looks = new List<string>();
            for (int i = 0; i < state.World.Count; i++)
            {
                var entity = state.World.At(i);
                bool seen = player.TryGetView(entity, out var view);
                if (!seen) Assert.IsFalse(state.World.Get<Unit>(entity).OnBoard);   // 装在不透明的壳里
                if (!seen) continue;
                bool grouped = view.TryGetComponent(out SortingGroup group) && group.enabled;
                looks.Add(entity + " " + pieces[state.World.Get<Unit>(entity).Piece].Id + " " + view.transform.localPosition + " " + view.transform.localScale + " " + (view.Look.Shown == null ? "" : view.Look.Shown.name) + " " + JoinsOf(view) + " " + (grouped ? group.sortingLayerName + group.sortingOrder : ""));
            }
            Assert.AreEqual(looks.Count, player.Pieces.Count());
            return looks;
        }

        /// <summary>每一步随便做几件核心允许做的事。</summary>
        sealed class Mixer
        {
            public readonly Doer Doer = new Doer();
            public Rng Rng;
            public bool On;   // 开局的时候不捣乱
            readonly Func<string, int> kindOf;
            int step, left;

            public Mixer(Func<string, int> kindOf)
            {
                this.kindOf = kindOf;
                Doer.AttacksDone = Stir;
                Doer.FirstFall = Stir;
                Doer.TurnEnd = Stir;
                // 箱子死了，有时在原地留下一个水果。
                Doer.Died = (state, entity) =>
                {
                    var unit = state.World.Get<Unit>(entity);
                    if (On && unit.Piece == kindOf("box") && Rng.Range(2) == 0) Doer.Release(state, entity, unit.Cell, kindOf("fruit"), unit.Cell, default, 0);
                };
            }

            void Stir(GameState state)
            {
                if (step != state.StepCount) (step, left) = (state.StepCount, 4);
                if (!On || left-- <= 0) return;
                var fruits = Enumerable.Range(0, state.Board.CellCount).Where(cell => Doer.CanBeReplaced(state, cell)).ToList();
                if (fruits.Count < 8) return;
                var others = Enumerable.Range(0, state.World.Count).Select(state.World.At).Where(one => state.World.Get<Unit>(one).Layer == Layer.Main && !state.World.Has<PieceColor>(one)).ToList();
                var source = others.Count == 0 || Rng.Range(4) == 0 ? Entity.None : others[Rng.Range(others.Count)];
                int from = source.IsNone ? fruits[0] : state.World.Get<Unit>(source).Cell;
                switch (Rng.Range(7))
                {
                    case 0:
                        int batch = Doer.NewBatch(state);
                        var kinds = new[] { "bomb", "fruit", "rocket", "box" };
                        for (int i = 0; i < 3; i++) Doer.Release(state, source, from, kindOf(kinds[Rng.Range(kinds.Length)]), Take(fruits), default, batch);
                        break;
                    case 1:   // 占 3×2 的，一下顶替好几个
                        int corner = Enumerable.Range(0, state.Board.CellCount).FirstOrDefault(cell => cell % 9 < 7 && cell / 9 < 8 && Wide(cell).All(one => fruits.Contains(one) || Main(state, one).IsNone));
                        if (corner > 0) Doer.Release(state, source, from, kindOf("wide-box"), corner, default, 0);
                        break;
                    case 2:
                        Doer.Exchange(state, Main(state, Take(fruits)), Main(state, Take(fruits)));
                        break;
                    case 3:   // 占 3×2 的往旁边挪一格，那里原来的绕到它后面
                        foreach (var wide in others.Where(one => !state.World.Get<Unit>(one).IsSingleCell))
                        {
                            int at = state.World.Get<Unit>(wide).Cell;
                            if (at % 9 >= 6 || !fruits.Contains(at + 3) || !fruits.Contains(at + 12)) continue;
                            Doer.Move(state, new[] { (wide, at + 1), (Main(state, at + 3), at), (Main(state, at + 12), at + 9) });
                            break;
                        }
                        break;
                    case 4:
                        for (int i = 0; i < 4; i++) Doer.Recolor(state, Main(state, Take(fruits)), (Colors)(1 << Rng.Range(5)));
                        break;
                    case 5:
                        foreach (var one in others) if (state.World.Has<Health>(one)) Doer.Heal(state, one, 1);
                        break;
                    default:   // 地面上的，顶替了旧的雪，也飞过去
                        Doer.Release(state, source, from, kindOf("snow"), Take(fruits), default, 0);
                        break;
                }
            }

            static IEnumerable<int> Wide(int cell) => new[] { cell, cell + 1, cell + 2, cell + 9, cell + 10, cell + 11 };

            int Take(List<int> cells)
            {
                int at = Rng.Range(cells.Count), cell = cells[at];
                cells.RemoveAt(at);
                return cell;
            }
        }
    }
}
