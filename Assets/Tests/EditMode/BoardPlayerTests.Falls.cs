using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Match3.Tests.EditMode
{
    /// <summary>
    /// 一批下落照同一个时钟播。盘面还是用文字摆，另外 <c>#</c> 是打不掉的石头，<c>o</c> 是下落通道，<c>h</c>、<c>v</c> 是横的、竖的占两格的（写在左上角那一格，另一格写点），
    /// 点是空着，空格是没有格子。覆盖层上 <c>k</c> 跟着走，<c>l</c> 留在原格，<c>i</c> 压住下面的。别的字符用 <see cref="Say"/> 说明。
    /// </summary>
    public partial class BoardPlayerTests
    {
        const string Marks = "#ohvkli";
        static readonly string[] MarkIds = { "rock", "arch", "wide", "tall", "frost", "leaves", "ice" };

        static IEnumerable<PieceDef> Obstacles()
        {
            var set = GameComponents.All;
            var health = set.Value(new Health { Max = 1, Takes = DamageKinds.Splash | DamageKinds.Explosion });
            yield return new PieceDef("rock", "石头", new Blueprint());
            yield return new PieceDef("arch", "桥洞", new Blueprint(set.Value(new Passage())));
            yield return new PieceDef("wide", "横盒", new Blueprint(health, set.Value(new Fallable())), width: 2);
            yield return new PieceDef("tall", "竖盒", new Blueprint(health, set.Value(new Fallable())), height: 2);
            yield return new PieceDef("frost", "冻冰", new Blueprint(health, set.Value(new LooseCover { Itself = CoverMove.Follows })), Layer.Cover);
            yield return new PieceDef("leaves", "树叶", new Blueprint(health, set.Value(new LooseCover { Itself = CoverMove.Stays })), Layer.Cover);
        }

        GameState falling;
        // 每一帧，这一步里有过的每一颗在哪里（列、行，占两格的是左上角）。不在画面上的不写。
        readonly List<(float Time, Dictionary<Entity, Vector2> At)> frames = new List<(float, Dictionary<Entity, Vector2>)>();
        // 死亡的占着哪几格，到什么时候为止至少还占着。
        readonly List<(float Time, float Until, Vector2 At)> held = new List<(float, float, Vector2)>();
        // 哪一刻，正从棋盘中间的补充口进来的，这一行以上的不画。
        readonly Dictionary<(float Time, Entity Entity), float> hidden = new Dictionary<(float, Entity), float>();
        readonly Dictionary<Entity, PieceDef> cast = new Dictionary<Entity, PieceDef>();

        readonly Dictionary<char, Placement> legend = new Dictionary<char, Placement>();
        Action<LevelDef> tweak;   // 关卡里别的，例如出口、组的要求

        void Say(char mark, string id, params Opening[] openings) => legend[mark] = new Placement(KindOf(id), 0, openings);

        GameConfig Laid(string[] main, string[] cover = null, bool refill = false, string[] ground = null)
        {
            const string Letters = "RYGBPK";
            var color = GameComponents.All.Get<PieceColor>().Openings.Single();
            var placements = new List<Placement>();
            foreach (var grid in new[] { main, cover ?? new string[0], ground ?? new string[0] })
                for (int cell = 0; cell < grid.Length * main[0].Length; cell++)
                {
                    char mark = grid[cell / main[0].Length][cell % main[0].Length];
                    if (mark == '.' || mark == ' ') continue;
                    if (legend.TryGetValue(mark, out var one)) placements.Add(new Placement(one.Piece, cell, one.Openings.ToArray()));
                    else if (Letters.Contains(mark)) placements.Add(new Placement(KindOf("fruit"), cell, new Opening(color, 1 << Letters.IndexOf(mark))));
                    else placements.Add(new Placement(KindOf(mark == '?' ? "fruit" : mark == 'x' ? "box" : mark == '*' ? "bomb" : MarkIds[Marks.IndexOf(mark)]), cell));
                }
            var level = new LevelDef
            {
                Id = "test", Width = main[0].Length, Height = main.Length, Moves = 1000, Colors = (Colors)63,
                Exists = string.Concat(main).Select(mark => mark != ' ').ToArray(), Placements = placements, Spawns = refill ? new[] { new SpawnWeight(KindOf("fruit"), 1) } : new SpawnWeight[0], Goals = goals,
            };
            tweak?.Invoke(level);
            return new GameConfig(pieces, rules, level, boosters: content.Boosters);
        }

        /// <summary>打掉 <paramref name="destroyed"/> 那一格的，一帧一帧播完。</summary>
        void Destroy(int destroyed, string[] main, string[] cover = null, bool refill = false)
        {
            var sandbox = Set(Laid(main, cover, refill));
            var result = sandbox.Destroy(destroyed);
            Assert.IsTrue(result.Legal);
            Watch(result.Events, Frame);
        }

        /// <summary>摆好，还没有动。</summary>
        Sandbox Set(GameConfig config)
        {
            var sandbox = new Sandbox(config);
            falling = sandbox.State;
            player.Show(falling);
            Meet();
            return sandbox;
        }

        /// <summary>走一步之前，记下盘面上有谁。</summary>
        void Meet()
        {
            cast.Clear();
            for (int i = 0; i < falling.World.Count; i++) cast.Add(falling.World.At(i), pieces[falling.World.Get<Unit>(falling.World.At(i)).Piece]);
        }

        /// <param name="each">每一帧播完看一眼。</param>
        void Watch(IReadOnlyList<GameEvent> events, float frame, Action each = null)
        {
            frames.Clear();
            held.Clear();
            hidden.Clear();
            all.Clear();
            var seen = new Dictionary<PieceView, Entity>();
            foreach (var e in events) if (e.Kind == EventKind.Spawned || e.Kind == EventKind.Released) cast[e.Entity] = pieces[e.Piece];
            now = 0f;
            player.Acted += Mourn;
            player.Play(events);
            Look();
            while (player.Busy && now < 20f)
            {
                now += frame;
                player.Advance(frame);
                Look();
            }
            player.Acted -= Mourn;
            Assert.IsFalse(player.Busy);

            void Look()
            {
                var at = new Dictionary<Entity, Vector2>();
                foreach (var entity in cast.Keys)
                {
                    if (!player.TryGetView(entity, out var view)) continue;
                    at.Add(entity, PlaceOf(view, cast[entity]));
                    seen[view] = entity;
                    if (MaskOf(view) is SpriteMask mask) hidden.Add((now, entity), -root.InverseTransformPoint(mask.transform.position).y);
                }
                frames.Add((now, at));
                each?.Invoke();
            }

            void Mourn(PieceView piece, PieceAct act, float _)
            {
                if (act != PieceAct.Die || !seen.TryGetValue(piece, out var entity)) return;
                foreach (var offset in CellsOf(cast[entity])) held.Add((now, now - frame + Hold, PlaceOf(piece, cast[entity]) + offset));
            }
        }

        /// <summary>只画一部分的，它用的遮罩；整个都画的是 null。</summary>
        static SpriteMask MaskOf(PieceView view) => view.GetComponentsInChildren<SpriteMask>().FirstOrDefault(mask => mask.enabled);

        static Vector2 PlaceOf(PieceView view, PieceDef piece)
        {
            var at = view.transform.localPosition;
            return new Vector2(at.x - (piece.Width - 1) / 2f, -at.y - (piece.Height - 1) / 2f);
        }

        /// <summary>这一颗每次开始掉的时间和掉多久。</summary>
        List<(float Start, float Seconds)> DropsOf(Entity entity) => all.Where(one => one.Act == PieceAct.Drop && player.TryGetView(entity, out var view) && view == one.Piece).Select(one => (one.Time, one.Seconds)).ToList();

        int LandingsOf(Entity entity) => all.Count(one => one.Act == PieceAct.Land && player.TryGetView(entity, out var view) && view == one.Piece);

        static readonly BoardTiming Timing = new BoardTiming();
        /// <summary>打掉一颗以后，它那一格要占多久。</summary>
        static float Hold => 0.15f;

        void AssertDrops(Entity entity, params (float Start, float Seconds)[] expected)
        {
            var drops = DropsOf(entity);
            Assert.AreEqual(expected.Length, drops.Count);
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i].Start, drops[i].Start, Frame, "第 " + i + " 段什么时候开始");
                Assert.AreEqual(expected[i].Seconds, drops[i].Seconds, 0.001f, "第 " + i + " 段多久");
            }
            Assert.AreEqual(1, LandingsOf(entity), "只在最后停下时落地一次");
        }

        /// <summary>绕过石头：直落，斜着滑，再直落，一口气掉完，越来越快，只落地一次。斜着滑的走直线。</summary>
        [Test]
        public void A_piece_slides_around_an_obstacle_in_one_go()
        {
            Destroy(3, new[] { "#R", "#x", "#.", ".#", ".#" });
            var piece = Main(falling, 8);
            AssertDrops(piece, (Hold, Timing.Fall(2)), (Hold + Timing.Fall(2), Timing.Fall(3) - Timing.Fall(2)), (Hold + Timing.Fall(3), Timing.Fall(4) - Timing.Fall(3)));
            foreach (var (time, at) in frames)
            {
                // 从头到尾就是一次自由下落，横着走的正好在第 3 行里。
                float rows = Mathf.Clamp(Mathf.Pow((time - Hold) / Timing.Fall(1), 2f), 0f, 4f) * (time < Hold ? 0f : 1f);
                Assert.AreEqual(rows, at[piece].y, 0.02f, "第 " + time + " 秒");
                Assert.AreEqual(1f - Mathf.Clamp01(rows - 2f), at[piece].x, 0.02f, "第 " + time + " 秒");
            }
        }

        /// <summary>顶上补进来的，直落一格就斜着滑到石头下面；后面补进来的紧跟着，隔着一格。</summary>
        [Test]
        public void New_pieces_slide_in_one_after_another()
        {
            Destroy(1, new[] { "#x", ".#" }, refill: true);
            Entity first = Main(falling, 2), second = Main(falling, 1);
            AssertDrops(first, (Hold, Timing.Fall(1)), (Hold + Timing.Fall(1), Timing.Fall(2) - Timing.Fall(1)));
            AssertDrops(second, (Hold, Timing.Fall(2)));
            Assert.AreEqual(new Vector2(1f, -1f), frames.First(frame => frame.At.ContainsKey(first)).At[first]);
            CheckFrames();
        }

        /// <summary>
        /// R 要滑进刚打空的那一格，等它空出来才动；G 走进 R 让出来的地方，Y 又走进 G 让出来的，它们自己的路上没有东西占着，也跟着等。
        /// </summary>
        [Test]
        public void Whoever_follows_waits_as_long_as_the_one_in_front()
        {
            Destroy(6, new[] { "#Y", "#G", "#R", "x#" });
            foreach (int cell in new[] { 6, 5, 3 }) AssertDrops(Main(falling, cell), (Hold, Timing.Fall(1)));
            CheckFrames();
        }

        /// <summary>炸弹波及得有早有晚：每一列等自己那几格，互不相干的不等。</summary>
        [Test]
        public void Only_what_passes_a_held_cell_waits_for_it()
        {
            Destroy(22, new[] { "RYGBR", "GBYRG", "RYGBR", "GBYRG", "RY*BR", "GBYRG", "RYGBR" });
            for (int x = 0; x < 5; x++)
            {
                float farthest = Timing.Spread * Vector2.Distance(new Vector2(2f, 4f), new Vector2(x, 2f));
                for (int y = 5; y < 7; y++) AssertDrops(Main(falling, y * 5 + x), (farthest + Hold, Timing.Fall(5)));
            }
            CheckFrames();
        }

        /// <summary>占两格的一起掉；两格上各有一个跟着走的，也一直盖在上面。</summary>
        [Test]
        public void A_piece_of_two_cells_and_its_covers_fall_as_one()
        {
            Destroy(5, new[] { "Rh.", ".Yx", "...", "..." }, new[] { ".kk", "...", "...", "..." });
            CheckFrames();
        }

        /// <summary>跟着走的覆盖物，斜着滑、停一停、再掉，都和下面那一颗在一起。</summary>
        [Test]
        public void A_cover_that_follows_is_never_apart_from_its_piece()
        {
            Destroy(3, new[] { "#R", "#x", "#.", ".#", ".#" }, new[] { ".k", "..", "..", "..", ".." });
            Entity piece = Main(falling, 8), frost = falling.Board.At(Layer.Cover, 8);
            Assert.AreEqual(3, DropsOf(frost).Count);
            foreach (var (time, at) in frames) Assert.AreEqual(0f, Vector2.Distance(at[piece], at[frost]), 0.001f, "第 " + time + " 秒");
        }

        /// <summary>空着的格子上等着的冰：棋子从上面一口气穿过来，它从半路上跟着走，速度一样。</summary>
        [Test]
        public void A_waiting_cover_joins_a_piece_that_is_already_falling()
        {
            Destroy(1, new[] { "R", "x", ".", ".", "." }, new[] { ".", ".", ".", "k", "." });
            Entity piece = Main(falling, 4), frost = falling.Board.At(Layer.Cover, 4);
            Assert.AreEqual((1, 1), (DropsOf(piece).Count, DropsOf(frost).Count));
            foreach (var (time, at) in frames) Assert.AreEqual(Mathf.Max(3f, at[piece].y), at[frost].y, 0.001f, "第 " + time + " 秒");
        }

        /// <summary>打一颗炸弹，空出三格，从中间的补充口一颗跟着一颗补进来。补充口上面是洞，或者是别的棋子。</summary>
        /// <param name="each">每一帧，看每一颗补进来的。</param>
        /// <returns>补充口在第几行。</returns>
        int EnterInTheMiddle(bool hole, Action<PieceView> each)
        {
            var main = hole ? new[] { "#", " ", "R", "*", "Y", "#" } : new[] { "#", "R", "*", "Y", "#" };
            int first = hole ? 2 : 1;
            tweak = level => level.Entrances = new[] { new Entrance(first) };
            var sandbox = Set(Laid(main, refill: true));
            var result = sandbox.Destroy(first + 1);
            Assert.IsTrue(result.Legal);
            var entered = result.Events.Where(e => e.Kind == EventKind.Spawned && e.Value > 0).Select(e => e.Entity).ToList();
            Assert.GreaterOrEqual(entered.Count, 3);
            Watch(result.Events, Frame, () => { foreach (var entity in entered) if (player.TryGetView(entity, out var view)) each(view); });
            CheckFrames();
            return first;
        }

        /// <summary>从棋盘中间的补充口进来的，整个到了补充口里以前，只画补充口上边以下的；以后和平常一样。</summary>
        [Test]
        public void A_new_piece_shows_only_what_is_through_an_entrance_in_the_middle([Values] bool hole)
        {
            var rows = new List<(float Row, float? Line)>();
            int first = EnterInTheMiddle(hole, view =>
            {
                var mask = MaskOf(view);
                rows.Add((-view.transform.localPosition.y, mask == null ? (float?)null : -root.InverseTransformPoint(mask.transform.position).y));
                bool grouped = view.TryGetComponent(out SortingGroup group) && group.enabled;
                Assert.AreEqual(mask != null, grouped, "遮罩只管同一组里的");
                foreach (var one in view.GetComponentsInChildren<Renderer>().Where(one => one != mask))
                {
                    var how = one is SpriteRenderer sprite ? sprite.maskInteraction : one is ParticleSystemRenderer particles ? particles.maskInteraction : SpriteMaskInteraction.None;
                    Assert.AreEqual(mask != null, one.forceRenderingOff || how == SpriteMaskInteraction.VisibleInsideMask, one.name);
                }
            });
            Assert.IsTrue(rows.Exists(one => one.Row > first - 0.9f && one.Row < first - 0.1f), "要看得到进来的半路上");
            foreach (var (row, line) in rows)
                if (row < first - 0.01f) Assert.AreEqual(first - 0.5f, line.Value, 0.001f, "在第 " + row + " 行");
                else if (row >= first) Assert.IsNull(line, "在第 " + row + " 行");
        }

        /// <summary>真的画出来看：还没进补充口的那一截，在上面的洞里一点也没有画。有它没有它，画出来的一样。</summary>
        [Test]
        public void Nothing_of_a_new_piece_is_drawn_above_an_entrance_in_the_middle()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("没有显卡，画不出来");
            var camera = new GameObject("Camera").AddComponent<Camera>();
            SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
            camera.scene = scene;
            camera.cameraType = CameraType.Preview;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.orthographic = true;
            camera.orthographicSize = 0.45f;   // 只看洞那一格
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 20f;
            var target = camera.targetTexture = RenderTexture.GetTemporary(64, 64, 24);
            var picture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            try
            {
                PieceView last = null;
                int looked = 0;
                EnterInTheMiddle(hole: true, view =>
                {
                    last = view;
                    if (MaskOf(view) == null) return;
                    looked++;
                    Assert.AreEqual(0, PixelsOf(view), "棋子在第 " + -view.transform.localPosition.y + " 行");
                });
                Assert.Greater(looked, 3);
                last.transform.localPosition = new Vector3(0f, -1f);
                Assert.Greater(PixelsOf(last), 400, "不遮的话，放在洞里是看得见的");
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(picture);
            }

            // 这一颗在洞里画了多少点。
            int PixelsOf(PieceView view)
            {
                var with = Draw();
                var shown = view.GetComponentsInChildren<Renderer>().Where(one => !one.forceRenderingOff).ToList();
                foreach (var one in shown) one.forceRenderingOff = true;
                var without = Draw();
                foreach (var one in shown) one.forceRenderingOff = false;
                return with.Zip(without, (a, b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b)).Count(far => far > 6);
            }

            Color32[] Draw()
            {
                SortingGroup.UpdateAllSortingGroups();   // 不等 Unity 下一帧自己更新
                camera.transform.position = root.TransformPoint(new Vector3(0f, -1f, -10f));   // 开局时棋盘才居中，所以这时才对准
                camera.Render();
                var before = RenderTexture.active;
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0f, 0f, 64f, 64f), 0, 0);
                RenderTexture.active = before;
                return picture.GetPixels32();
            }
        }

        /// <summary>补充口写在一列的最上面，和没有写一样：从棋盘外面掉进来，一直都看得见。</summary>
        [Test]
        public void An_entrance_at_the_top_of_a_column_looks_as_it_always_did()
        {
            var main = new[] { " x", "R.", ".#" };
            Destroy(1, main, refill: true);
            var before = Seen();
            tweak = level => level.Entrances = new[] { new Entrance(1), new Entrance(2) };
            Destroy(1, main, refill: true);
            CollectionAssert.AreEqual(before, Seen());
            Assert.IsEmpty(hidden);
            Assert.IsTrue(frames.Exists(frame => frame.At.Values.Any(at => at.y < 0f)));

            List<string> Seen() => frames.Select(frame => frame.Time + " " + string.Join(" ", frame.At.Select(one => one.Key + "" + one.Value))).ToList();
        }

        /// <summary>随便摆的盘面、随便玩：每一帧都没有两颗撞在一起，没有穿过还没消失的，覆盖物不离开它盖着的，播完和局面一样。</summary>
        /// <param name="middle">洞下面的几格也是补充口。</param>
        [Test]
        public void Falling_pieces_never_run_into_anything([Values(Frame, 0.07f)] float frame, [Values] bool middle)
        {
            var (slides, waits, entered) = FallAnyhow(1, 25, frame, middle);
            Assert.Greater(slides, 300);
            Assert.Greater(waits, 300);
            Assert.That(entered, middle ? Is.GreaterThan(100) : Is.Zero);
        }

        /// <returns>斜着滑了几次，不是一开始就动身的几次，从中间进来了几颗。</returns>
        (int Slides, int Waits, int Entered) FallAnyhow(ulong first, ulong last, float frame, bool middle)
        {
            int slides = 0, waits = 0, entered = 0;
            if (middle) tweak = level => level.Entrances = Enumerable.Range(0, level.Exists.Length).Where(cell => level.Exists[cell] && (cell < level.Width || !level.Exists[cell - level.Width])).Select(cell => new Entrance(cell)).ToArray();
            for (ulong seed = first; seed <= last; seed++)
            {
                var picker = new Rng(seed);
                string[] main = Paired(Dug(Scatter("RYGBPKRYGBPK...***xx##ohv"))), cover = main.Select(row => string.Concat(row.Select(mark => mark == ' ' || picker.Range(5) > 0 ? '.' : "ilkk"[picker.Range(4)]))).ToArray();
                falling = runner.NewGame(Laid(main, cover, seed % 4 != 0), seed);
                player.Show(falling);
                for (int step = 0; step < 8; step++)
                {
                    Meet();
                    if (!RandomPlayer.TryStep(runner, falling, ref picker, out _, out var result)) break;
                    Watch(result.Events, frame);
                    slides += result.Events.Count(e => e.Kind == EventKind.Fell && falling.Board.X(e.From) != falling.Board.X(e.To));
                    waits += result.Events.Count(e => e.Kind == EventKind.Fell && e.Value > 1);
                    entered += hidden.Keys.Select(one => one.Entity).Distinct().Count();
                    try { CheckFrames(); }
                    catch (Exception) { Debug.Log("种子 " + seed + " 第 " + step + " 步\n" + string.Join("\n", main) + "\n" + string.Join("\n", cover) + "\n" + string.Join("\n", result.Events)); throw; }
                }

                string[] Scatter(string letters) => Enumerable.Range(0, 8).Select(y => string.Concat(Enumerable.Range(0, 7).Select(x => letters[picker.Range(letters.Length)]))).ToArray();
            }
            return (slides, waits, entered);
        }

        /// <summary>挖掉固定的几格。</summary>
        static string[] Dug(string[] rows) => rows.Select((row, y) => string.Concat(row.Select((mark, x) => (x, y) == (0, 0) || (x, y) == (2, 3) || (x, y) == (3, 3) || (x, y) == (5, 6) ? ' ' : mark))).ToArray();

        /// <summary>给占两格的腾出另外那一格，腾不出来的换成普通的。</summary>
        static string[] Paired(string[] rows)
        {
            var cells = rows.Select(row => row.ToCharArray()).ToArray();
            var taken = new HashSet<(int, int)>();
            for (int y = 0; y < cells.Length; y++)
                for (int x = 0; x < cells[y].Length; x++)
                {
                    if (taken.Contains((x, y)) || (cells[y][x] != 'h' && cells[y][x] != 'v')) continue;
                    var (column, row) = cells[y][x] == 'h' ? (x + 1, y) : (x, y + 1);
                    if (row == cells.Length || column == cells[y].Length || cells[row][column] == ' ' || !taken.Add((column, row))) cells[y][x] = 'R';
                    else cells[row][column] = '.';
                }
            return cells.Select(row => new string(row)).ToArray();
        }

        /// <summary>
        /// 棋子层的两颗，中心最近是斜着擦过去的 0.707 格，再近就是撞上了；下落通道除外，正从棋盘中间进来的和补充口上面的也除外，那一截不画。
        /// 死亡的格子，占用的时间里谁也不能过。
        /// 覆盖物动的时候，下面总有一颗和它在一起。
        /// </summary>
        void CheckFrames()
        {
            const float Closest = 0.7f;
            var ends = all.Where(one => one.Act == PieceAct.Drop).Select(one => (one.Time, End: one.Time + one.Seconds)).ToList();
            foreach (var (time, at) in frames)
            {
                if (!ends.Any(drop => time >= drop.Time && time <= drop.End)) continue;   // 交换、合成的时候本来就会叠在一起
                var cells = at.Where(one => cast[one.Key].Layer == Layer.Main && cast[one.Key].Id != "arch")
                    .SelectMany(one => CellsOf(cast[one.Key]).Select(offset => (Entity: one.Key, At: one.Value + offset))).ToList();
                for (int i = 0; i < cells.Count; i++)
                    for (int j = i + 1; j < cells.Count; j++)
                        if (cells[i].Entity != cells[j].Entity && Vector2.Distance(cells[i].At, cells[j].At) < Closest && !Behind(cells[i], cells[j]) && !Behind(cells[j], cells[i]))
                            Assert.Fail("第 " + time + " 秒，" + cells[i] + " 和 " + cells[j] + " 撞上了");
                foreach (var one in cells.Where(cell => cell.At != Vector2Int.RoundToInt(cell.At)))
                    Assert.IsFalse(held.Any(dead => time >= dead.Time && time < dead.Until && Vector2.Distance(one.At, dead.At) < Closest && !Behind(one, (default, dead.At))), "第 " + time + " 秒，" + one + " 穿过了刚死亡的");
                foreach (var one in at.Where(one => cast[one.Key].Id == "frost" && one.Value != Vector2Int.RoundToInt(one.Value)))
                    Assert.IsTrue(cells.Any(cell => Vector2.Distance(cell.At, one.Value) < 0.001f), "第 " + time + " 秒，" + one.Key + " 在 " + one.Value + " 离开了它盖着的");

                // 一颗正在进来，另一颗在它的补充口上面。
                bool Behind((Entity Entity, Vector2 At) one, (Entity, Vector2 At) other) => hidden.TryGetValue((time, one.Entity), out float line) && other.At.y < line;
            }
        }

        static IEnumerable<Vector2> CellsOf(PieceDef piece)
        {
            for (int y = 0; y < piece.Height; y++) for (int x = 0; x < piece.Width; x++) yield return new Vector2(x, y);
        }
    }
}
