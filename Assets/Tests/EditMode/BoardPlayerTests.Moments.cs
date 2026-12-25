using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Match3.Tests.EditMode
{
    /// <summary>死亡之前、变成别的之前、放出来、搬动、缩短这些时刻，和旁边的怎么连着。</summary>
    public partial class BoardPlayerTests
    {
        /// <summary>只有一个名字的特效，放 1 秒。</summary>
        GameObject Effect(string name)
        {
            var one = new GameObject(name);
            one.transform.SetParent(Wardrobe, false);
            one.AddComponent<FxDuration>().duration = 1f;
            return one;
        }

        static SerializedObject Wire(Component part, string field, Object value)
        {
            var data = new SerializedObject(part);
            data.FindProperty(field).objectReferenceValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
            return data;
        }

        IEnumerable<(string Name, Vector3 At)> Effects() => player.Fx.Active.Select(one => (one.Instance.name.Replace("(Clone)", ""), one.Instance.transform.localPosition));

        /// <summary>给这种棋子单独一份画面，配好以后棋盘重新做一个。</summary>
        void Dress(string id, System.Action<PieceView> change)
        {
            var view = Dressed(pieces[KindOf(id)]);
            change(view);
            Wear(id, view);
        }

        // ---- 图没有对准格子 ----

        /// <summary>预制体里挪过 Gem 的，图照着挪；播动画、换样子以后也还在那里。没挪过的不多垫一层。</summary>
        [Test]
        public void A_picture_moved_in_the_prefab_stays_moved()
        {
            Dress("fruit", view => (view.Gem.localPosition, view.Gem.localScale) = (new Vector3(0f, 0.5f), new Vector3(1f, 2f, 1f)));
            Set(Laid(new[] { "RY", "YR" }));
            var fruit = ViewOf(Main(falling, 0));
            void Check(string when)
            {
                var look = fruit.GetComponentInChildren<PieceLook>().transform;
                Assert.AreEqual(new Vector3(0f, 0.5f), fruit.transform.InverseTransformPoint(look.position), when);
                Assert.AreEqual(new Vector3(1f, 2f, 1f), look.lossyScale, when);
            }
            Check("上场");
            Assert.AreEqual((Vector3.zero, Vector3.one), (fruit.Gem.localPosition, fruit.Gem.localScale), "动画从格子正中动起");
            fruit.PlaySwap(Vector3.right);
            Check("播着动画");
            fruit.Show(pieces[KindOf("fruit")], Colors.Blue);
            Check("换了颜色再上场");

            var box = Object.Instantiate(views[KindOf("box")], Wardrobe);
            box.Prepare();
            Assert.IsNull(box.Gem.Find("Offset"));
        }

        /// <summary>占两格的跟着朝向横过来，图在那两格的正中；往前打的从最前面那一格打出去，紧挨着前面的都是晚一格的工夫挨打。</summary>
        [TestCase(Directions.Up, "x../t../...", 0f, -1.5f, 0f, -1f)]
        [TestCase(Directions.Down, "t../.../x..", 0f, -0.5f, 0f, -1f)]
        [TestCase(Directions.Left, "xt./.../...", 1.5f, 0f, 1f, 0f)]
        [TestCase(Directions.Right, "t.x/.../...", 0.5f, 0f, 1f, 0f)]
        public void A_long_piece_turns_and_fires_from_its_front(Directions side, string rows, float x, float y, float frontX, float frontY)
        {
            Dress("tall", view =>
            {
                Wire(Configure<ExplosionView>(view), "fx", Effect("blast"));
                var death = Wire(Configure<DeathView>(view), "fx", Effect("gone"));
                death.FindProperty("drawn").intValue = (int)Directions.Up;
                death.ApplyModifiedPropertiesWithoutUndo();
            });
            Say('t', "tall", With("开局朝向", side));
            var sandbox = Set(Laid(rows.Split('/')));
            string line = rows.Replace("/", "");
            var tall = ViewOf(Main(falling, line.IndexOf('t')));
            var box = ViewOf(Main(falling, line.IndexOf('x')));
            Assert.AreEqual(new Vector3(x, y), tall.transform.localPosition);
            Assert.AreEqual(side == Directions.Left || side == Directions.Right ? (2, 1) : (1, 2), tall.Size);

            Assert.IsTrue(sandbox.Destroy(line.IndexOf('t')).Legal);
            all.Clear();
            player.Play(sandbox.State.Events);
            var seen = new Dictionary<string, (Vector3 At, float Time)>();
            for (now = 0f; player.Busy && now < 9f; now += Frame)
            {
                player.Advance(Frame);
                foreach (var (name, at) in Effects()) seen.TryAdd(name, (at, now));
            }
            foreach (string name in new[] { "blast", "gone" }) Assert.AreEqual(new Vector3(frontX, frontY), seen[name].At, name);
            Assert.AreEqual(new BoardTiming().Spread, ActsOf(box, PieceAct.Hurt).First().Time - seen["blast"].Time, Frame * 1.5f);
        }

        /// <summary>横着的掉下去，也落在那两格的正中。</summary>
        [Test]
        public void A_long_piece_lying_down_falls_with_both_cells()
        {
            Say('p', "pole", With("开局朝向", Directions.Right));
            var sandbox = Set(Laid(new[] { ".p.", ".R.", "###" }));
            var pole = ViewOf(Main(falling, 1));
            Step(sandbox, 4);
            Assert.AreEqual(new Vector3(1.5f, -1f), pole.transform.localPosition);
            Assert.AreEqual((Main(falling, 4), true), (Main(falling, 5), Main(falling, 2).IsNone));
        }

        // ---- 棋盘抖、特效跟着走 ----

        /// <summary>晚一会儿开始抖，抖完正好回到原位；抖的时候点哪一格还是哪一格。</summary>
        [Test]
        public void The_board_shakes_and_comes_back()
        {
            Set(Laid(new[] { "RY", "YR" }));
            var fx = Effect("quake");
            var data = new SerializedObject(fx.AddComponent<FxShake>());
            foreach (var (field, value) in new[] { ("range", 0.2f), ("seconds", 0.3f), ("delay", 0.1f) }) data.FindProperty(field).floatValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
            var home = root.position;
            var center = root.TransformPoint(new Vector3(1f, 0f));
            player.Fx.Play(fx, 1f, Vector3.zero);
            var moved = new List<float>();
            for (float time = Frame; time < 0.6f; time += Frame)
            {
                player.Advance(Frame);
                float off = (root.position - home).magnitude;
                Assert.Less(off, 0.2f * 1.5f);
                if (off > 0f) moved.Add(time);
                Assert.AreEqual(1, player.CellAt(center));
            }
            Assert.That(moved.First(), Is.EqualTo(0.1f).Within(Frame * 1.5f));
            Assert.That(moved.Last(), Is.EqualTo(0.4f).Within(Frame * 1.5f));
            Assert.AreEqual(home, root.position);
        }

        /// <summary>跟着棋子的，棋子到哪里它到哪里；棋子没了，就留在最后那里。</summary>
        [Test]
        public void An_effect_can_follow_its_piece()
        {
            var sandbox = Set(Laid(new[] { "x", "#" }));
            var view = ViewOf(Main(falling, 0));
            player.Fx.PlayWith(view, Effect("smoke"), 1f, new Vector3(0f, 0.5f), seconds: 9f);
            Vector3 At() => Effects().Single(one => one.Name == "smoke").At;
            view.transform.localPosition = new Vector3(2f, 1f);
            player.Advance(Frame);
            Assert.AreEqual(new Vector3(2f, 1.5f), At());
            view.Show(pieces[KindOf("box")], default, 3);   // 又一次上场，已经不是那一颗了
            view.transform.localPosition = Vector3.zero;
            player.Advance(Frame);
            Assert.AreEqual(new Vector3(2f, 1.5f), At());
        }

        // ---- 死亡之前、变成别的之前 ----

        /// <summary>先演完那一段才算死亡，格子才空出来。特效可以一开始演就放，格子也可以一开始演就空。</summary>
        [Test]
        public void A_piece_can_act_before_it_dies([Values] bool early, [Values] bool frees)
        {
            GameObject boom = Effect("boom"), left = Effect("left"), up = Effect("up");
            Dress("cutter", view =>
            {
                Configure<ChainView>(view, ("seconds", 0f));
                var data = Wire(Configure<DeathView>(view, ("before", 0.5f)), "fx", boom);
                data.FindProperty("early").boolValue = early;
                data.FindProperty("frees").boolValue = frees;
                var rows = data.FindProperty("more");
                rows.arraySize = 2;
                foreach (var (i, facing, fx) in new[] { (0, Directions.Left, left), (1, Directions.Up, up) })
                {
                    rows.GetArrayElementAtIndex(i).FindPropertyRelative("direction").intValue = (int)facing;
                    rows.GetArrayElementAtIndex(i).FindPropertyRelative("fx").objectReferenceValue = fx;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
            });
            Say('c', "cutter", With("组号", 1), With("开局朝向", Directions.Left));
            var sandbox = Set(Laid(new[] { "R", "c", "#" }));
            float played = -1f;
            void Look(PieceView piece, PieceAct act, float seconds) { if (played < 0f && Effects().Any()) played = now; }
            player.Acted += Look;
            Hit(sandbox, 1);
            float died = all.Single(one => one.Act == PieceAct.Die).Time, dropped = all.First(one => one.Act == PieceAct.Drop).Time;
            Assert.That(died, Is.EqualTo(0.5f).Within(Frame * 2f));
            Assert.AreEqual(frees, dropped < died);
            CollectionAssert.AreEquivalent(new[] { "boom", "left" }, Effects().Select(one => one.Name));
            Assert.That(played, Is.EqualTo(early ? 0f : 0.5f).Within(Frame * 2f));
        }

        /// <summary>变成别的之前先演一段，中间按时间放特效，演完才换。</summary>
        [Test]
        public void A_piece_can_act_before_it_turns_into_another()
        {
            var puff = Effect("puff");
            Dress("shut", view =>
            {
                var data = new SerializedObject(Configure<TurnView>(view, ("seconds", 0.6f)));
                var cues = data.FindProperty("cues");
                cues.arraySize = 1;
                cues.GetArrayElementAtIndex(0).FindPropertyRelative("fx").objectReferenceValue = puff;
                cues.GetArrayElementAtIndex(0).FindPropertyRelative("at").floatValue = 0.4f;
                data.ApplyModifiedPropertiesWithoutUndo();
            });
            Say('s', "shut");
            var sandbox = Set(Laid(new[] { "sx", "##" }));
            var shut = ViewOf(Main(falling, 0));
            Step(sandbox, 1);
            float began = ActsOf(shut, PieceAct.WindUp).Single().Time;
            var open = ViewOf(Main(falling, 0));
            Assert.AreEqual("open", pieces[falling.World.Get<Unit>(Main(falling, 0)).Piece].Id);
            Assert.AreNotSame(shut, open);
            Assert.That(all.First(one => one.Piece == open).Time, Is.EqualTo(began + 0.6f).Within(Frame * 2f));
            CollectionAssert.AreEqual(new[] { ("puff", Vector3.zero) }, Effects());
        }

        /// <summary>同一时候变的一起变，不排队。</summary>
        [Test]
        public void Those_that_turn_at_the_same_time_turn_together()
        {
            Dress("shut", view => Configure<TurnView>(view, ("seconds", 0.6f)));
            Say('s', "shut");
            var sandbox = Set(Laid(new[] { "s#s#s", "##x##" }));
            Step(sandbox, 7);
            var began = all.Where(one => one.Act == PieceAct.WindUp).Select(one => one.Time).ToList();
            Assert.AreEqual((3, 1), (began.Count, began.Distinct().Count()));
            Assert.That(now, Is.LessThan(began[0] + 0.6f + Frame * 3f));
        }

        /// <summary>整组一起死亡的，可以只有挨打的那一颗演死前的那一段。</summary>
        [Test]
        public void Only_the_one_that_was_hit_acts([Values] bool only)
        {
            AnimationClip calm = new AnimationClip(), act = new AnimationClip();
            try
            {
                Dress("curtain", view =>
                {
                    foreach (var look in view.GetComponent<LookView>().All.Distinct())
                    {
                        var body = new GameObject("Body").AddComponent<FxClipPlayer>();
                        body.transform.SetParent(look.transform, false);
                        Wire(look, "player", body);
                        Wire(look, "rest", calm);
                    }
                    var data = Wire(Configure<DeathView>(view, ("before", 0.5f)), "clip", act);
                    data.FindProperty("hitOnly").boolValue = only;
                    data.ApplyModifiedPropertiesWithoutUndo();
                });
                Say('c', "curtain", With("组号", 1));
                var sandbox = Set(Laid(new[] { "RYR" }, new[] { "ccc" }));
                var three = Enumerable.Range(0, 3).Select(cell => ViewOf(falling.Board.At(Layer.Cover, cell))).ToList();
                var acting = new List<PieceView>();
                void Look(PieceView piece, PieceAct what, float seconds) { if (what == PieceAct.WindUp && piece.Look.GetComponentInChildren<FxClipPlayer>().Clip == act) acting.Add(piece); }
                player.Acted += Look;
                Hit(sandbox, 1);
                CollectionAssert.AreEquivalent(only ? three.Skip(1).Take(1) : three, acting);
                Assert.AreEqual(1, three.Select(view => ActsOf(view, PieceAct.Die).Single().Time).Distinct().Count(), "还是一起死亡");
            }
            finally
            {
                Object.DestroyImmediate(calm);
                Object.DestroyImmediate(act);
            }
        }

        /// <summary>两头往中间走，碰上了一起没：要等后到的那一头走到。</summary>
        [Test]
        public void Two_heads_go_together_when_both_have_arrived()
        {
            Dress("book", view => Configure<MoveView>(view, ("seconds", 0.9f)));
            Say('b', "book", With("组号", 1));
            Say('w', "wheat", With("组号", 1));
            var sandbox = Set(Laid(new[] { "bwb" }));
            PieceView first = ViewOf(Main(falling, 0)), second = ViewOf(Main(falling, 2));
            Hit(sandbox, 0);
            float arrived = ActsOf(first, PieceAct.Move).Single().Time + 0.9f;
            foreach (var view in new[] { first, second }) Assert.That(ActsOf(view, PieceAct.Die).Single().Time, Is.EqualTo(arrived).Within(Frame * 2f));
        }

        /// <summary>走到了再转身的：路上还朝着原来那边，到了才朝向下一节。</summary>
        [Test]
        public void A_head_can_turn_after_it_arrives()
        {
            Dress("book", view =>
            {
                var data = Wire(Configure<MoveView>(view, ("seconds", 0.4f)), "turnFx", Effect("turned"));
                data.FindProperty("turnsLate").boolValue = true;
                data.ApplyModifiedPropertiesWithoutUndo();
            });
            Say('b', "book", With("组号", 1));
            Say('w', "wheat", With("组号", 1));
            var sandbox = Set(Laid(new[] { "bw", "#w", "#b" }));
            var head = ViewOf(Main(falling, 0));
            Assert.AreEqual(Directions.Right, head.Look.Facing);
            Meet();
            Assert.IsTrue(sandbox.Hit(0, DamageKinds.Splash));
            player.Play(sandbox.State.Events);
            float turned = -1f, arrived = -1f;
            for (float time = Frame; player.Busy; time += Frame)
            {
                player.Advance(Frame);
                if (turned < 0f && head.Look.Facing == Directions.Down) turned = time;
                if (arrived < 0f && head.transform.localPosition == new Vector3(1f, 0f)) arrived = time;
            }
            Assert.Greater(arrived, 0.4f - Frame);
            Assert.AreEqual(arrived, turned);
            Assert.IsTrue(Effects().Any(one => one.Name == "turned" && one.At == new Vector3(1f, 0f)));
        }

        /// <summary>几颗连成一条的，飞出去的也照样连着。</summary>
        [Test]
        public void What_flies_out_of_a_line_is_joined_too()
        {
            Set(Laid(new[] { "x", "#" }));
            var fly = Effect("fly");
            var links = new GameObject[4];
            for (int i = 0; i < 4; i++) (links[i] = new GameObject("join " + i)).transform.SetParent(fly.transform, false);
            var joins = new SerializedObject(fly.AddComponent<JoinedPicture>()).FindProperty("links");
            joins.arraySize = 4;
            for (int i = 0; i < 4; i++) joins.GetArrayElementAtIndex(i).objectReferenceValue = links[i];
            joins.serializedObject.ApplyModifiedPropertiesWithoutUndo();
            var view = Object.Instantiate(views[KindOf("bomb")], root);
            Wire(Configure<ExplosionView>(view), "fx", fly);
            view.Prepare();
            view.Show(pieces[KindOf("bomb")], default, 1);
            view.PlayJoined(new Joined(new Links(Directions.Left | Directions.Right, 0)));
            var explosion = view.GetComponent<ExplosionView>();
            explosion.PlayAgain(player.Fx);
            Assert.AreEqual("23", string.Join("", explosion.Played.GetComponentsInChildren<Transform>().Where(one => one.name.StartsWith("join ")).Select(one => one.name.Substring(5))));
        }

        // ---- 放出来 ----

        /// <summary>落在别的棋子上的，那一颗当场收走，什么也不放，不会挡住新来的。</summary>
        [Test]
        public void What_is_landed_on_goes_without_a_trace()
        {
            var pop = Effect("pop");
            Dress("fruit", view => Wire(Configure<DeathView>(view), "fx", pop));
            Say('n', "nest");
            var sandbox = Set(Laid(new[] { "nRY" }));
            var fruit = new[] { 1, 2 }.Select(cell => ViewOf(Main(falling, cell))).ToList();
            Hit(sandbox, 0);
            Assert.AreEqual(1, fruit.Count(view => ActsOf(view, PieceAct.Die).Any()));
            CollectionAssert.DoesNotContain(Effects().Select(one => one.Name), "pop");
        }

        /// <summary>配了「铺开多久」的，铺草的特效从正中铺出来：先在一半远的地方，草长出来时正好到格子上。</summary>
        [Test]
        public void Grass_effects_spread_from_the_middle()
        {
            Dress("flowerbed", view => Configure<EmitView>(view, ("spreadSeconds", 0.2f)));
            Say('f', "flowerbed");
            var sandbox = Set(Laid(new[] { "???", "?f?", "???" }));
            Assert.IsTrue(sandbox.Hit(4, DamageKinds.Splash));
            Assert.IsTrue(sandbox.Hit(4, DamageKinds.Splash));
            var laid = sandbox.State.Events.Where(e => e.Kind == EventKind.Watered).Select(e => e.To).ToList();
            CollectionAssert.AreEquivalent(Enumerable.Range(0, 9), laid);
            var middle = new Vector3(1f, -1f);
            float[] Away() => Effects().Where(one => one.Name == Grass.Laid.name).Select(one => (one.At - middle).magnitude).ToArray();
            float first = 0f, seen = -1f;
            player.Play(sandbox.State.Events);
            for (float time = Frame; player.Busy; time += Frame)
            {
                player.Advance(Frame);
                if (first == 0f) first = Away().DefaultIfEmpty(0f).Max();
                if (seen < 0f && Grass.IsGrown(0)) seen = Away().Max();
            }
            Assert.That(first, Is.EqualTo(Mathf.Sqrt(2f) / 2f).Within(0.01f));
            Assert.That(seen, Is.EqualTo(Mathf.Sqrt(2f)).Within(0.01f));
        }

        /// <summary>放的那一颗先等一会儿；飞出来的一路拖着尾巴，落下来放落地的。</summary>
        [Test]
        public void A_released_piece_trails_and_lands([Values] bool spreads)
        {
            GameObject spark = Effect("spark"), trail = Effect("trail"), bang = Effect("bang");
            Dress("painter", view => Wire(Configure<EmitView>(view, ("wait", 0.2f), ("spreadSeconds", spreads ? 0.5f : 0f)), "fx", spark));
            foreach (var id in new[] { "snow", "ice" }) Dress(id, view =>
            {
                var release = Configure<ReleaseView>(view);
                Wire(release, "trail", trail);
                Wire(release, "landing", bang);
            });
            Say('p', "painter");
            var sandbox = Set(Laid(new[] { "?#?", "#p#", "?#?" }));
            var shown = new Dictionary<string, (float First, List<Vector3> At)>();
            void Look()
            {
                foreach (var (name, at) in Effects())
                {
                    if (!shown.ContainsKey(name)) shown.Add(name, (now, new List<Vector3>()));
                    shown[name].At.Add(at);
                }
            }
            Meet();
            Assert.IsTrue(sandbox.Hit(4, DamageKinds.Splash));
            var made = sandbox.State.Events.Where(e => e.Kind == EventKind.Released).ToList();
            Assert.IsNotEmpty(made);
            now = 0f;
            all.Clear();
            player.Play(sandbox.State.Events);
            for (; player.Busy && now < 9f; now += Frame) { player.Advance(Frame); Look(); }
            Assert.AreEqual(new Vector3(1f, -1f), shown["spark"].At[0]);
            Assert.That(shown["spark"].First, Is.EqualTo(0.2f).Within(Frame * 2f));
            Assert.AreEqual(!spreads, shown.ContainsKey("trail"));
            Assert.AreEqual(!spreads, shown.ContainsKey("bang"));
            var release = all.First(one => one.Act == PieceAct.Release);
            Assert.That(release.Seconds, Is.EqualTo(spreads ? 0.5f : Timing.Release).Within(0.001f));
            if (spreads) return;
            Assert.Greater(shown["trail"].At.Distinct().Count(), 5, "跟着飞");
            CollectionAssert.IsSubsetOf(shown["bang"].At.Select(at => falling.Board.Cell((int)at.x, (int)-at.y)), made.Select(e => e.To));
        }

        // ---- 搬动 ----

        /// <summary>自己配了走一次多久的，别的等它走完；动身和到了各放各的。</summary>
        [Test]
        public void A_piece_moves_at_its_own_pace()
        {
            GameObject dust = Effect("dust"), stop = Effect("stop");
            Dress("harvester", view =>
            {
                var move = Configure<MoveView>(view, ("wait", 0f), ("seconds", 0.9f));
                var data = Wire(move, "arriveFx", stop);
                data.FindProperty("trail").FindPropertyRelative("right").objectReferenceValue = dust;
                data.ApplyModifiedPropertiesWithoutUndo();
            });
            Say('h', "harvester", With("组号", 1));
            Say('w', "wheat", With("组号", 1));
            var sandbox = Set(Laid(new[] { "hww" }));
            var head = ViewOf(Main(falling, 0));
            Hit(sandbox, 0);
            var move = ActsOf(head, PieceAct.Move).Single();
            Assert.AreEqual(0.9f, move.Seconds, 0.001f);
            Assert.GreaterOrEqual(now, move.Time + 0.9f - Frame);
            CollectionAssert.IsSubsetOf(new[] { ("stop", new Vector3(1f, 0f)) }, Effects());
        }

        /// <summary>先在原地演一会儿再走的，和它换位置的那一颗同走同到。</summary>
        [Test]
        public void Whoever_trades_places_waits_too()
        {
            Dress("frog", view =>
            {
                var data = new SerializedObject(Configure<MoveView>(view, ("wait", 0.5f), ("seconds", 0.4f), ("height", 0f)));
                data.FindProperty("steady").boolValue = true;
                data.ApplyModifiedPropertiesWithoutUndo();
            });
            Say('f', "frog");
            var sandbox = Set(Laid(new[] { "R..", "f..", "#.x" }));
            PieceView frog = ViewOf(Main(falling, 3)), red = ViewOf(Main(falling, 0));
            Meet();
            Assert.IsTrue(sandbox.Destroy(8).Legal);
            var way = new List<(float Time, float Frog, float Red)>();
            now = 0f;
            all.Clear();
            player.Play(sandbox.State.Events);
            for (; player.Busy && now < 9f; now += Frame)
            {
                player.Advance(Frame);
                way.Add((now + Frame, 1f + frog.transform.localPosition.y, -red.transform.localPosition.y));
            }
            float start = ActsOf(frog, PieceAct.Move).Single().Time;
            foreach (var view in new[] { frog, red }) Assert.That(ActsOf(view, PieceAct.Move).Single().Seconds, Is.EqualTo(0.9f).Within(0.001f));
            Assert.IsTrue(way.Where(one => one.Time < start + 0.5f).All(one => one.Frog == 0f && one.Red == 0f));
            var early = way.First(one => one.Time >= start + 0.6f);
            Assert.That(early.Frog, Is.EqualTo((early.Time - start - 0.5f) / 0.4f).Within(Frame / 0.4f));
            Assert.Less(early.Red, early.Frog);
            Assert.That(way.First(one => one.Frog == 1f && one.Red == 1f).Time, Is.EqualTo(start + 0.9f).Within(Frame * 2f));
        }

        // ---- 和旁边的连着 ----

        /// <summary>同一组挨着的连成一片：四边开着的是连着的，内角开着的是斜着缺一格。没了一格，旁边的马上重新连。</summary>
        [Test]
        public void Neighbours_of_the_same_group_join_up()
        {
            Dress("collector", view => { foreach (var look in view.GetComponent<LookView>().All.Distinct()) AddJoins(look); });
            Say('a', "collector", With("组号", 1));
            Say('b', "collector", With("组号", 2));
            Set(Laid(new[] { "aab", "a.b", "..b" }));
            string At(int cell) => JoinsOf(ViewOf(Main(falling, cell)));
            Assert.AreEqual("l1l3c1", At(0), "右边、下面连着，右下那一格没有");
            Assert.AreEqual("l2", At(1), "右边那一颗不是同一组");
            Assert.AreEqual("l0", At(3));
            Assert.AreEqual("l0l1", At(5));
        }

        /// <summary>只有斜着的那一格是同类，两边都没有连着。</summary>
        [Test]
        public void Corners_that_only_touch_are_marked()
        {
            Dress("collector", view => { foreach (var look in view.GetComponent<LookView>().All.Distinct()) AddJoins(look); });
            Say('a', "collector", With("组号", 1));
            Set(Laid(new[] { "a.a", ".a.", "aa." }));
            string At(int cell) => JoinsOf(ViewOf(Main(falling, cell)));
            Assert.AreEqual("d1", At(0));
            Assert.AreEqual("l1d0d3", At(4), "右上、左上只有斜着的；左下有一边连着，不算");
        }

        /// <summary>同一种的没了一颗，周围 8 格的跟着抖；有棋子掉进来，那一格的抖。</summary>
        [Test]
        public void Tiles_quiver_with_their_neighbours_and_with_what_falls_past()
        {
            var clip = new AnimationClip { legacy = true };
            clip.SetCurve("Gem", typeof(Transform), "localScale.y", AnimationCurve.Linear(0f, 1f, 0.2f, 1.2f));
            Dress("leaves", view =>
            {
                var data = new SerializedObject(Configure<QuiverView>(view));
                foreach (var field in new[] { "beside", "passed" }) data.FindProperty(field).FindPropertyRelative("clip").objectReferenceValue = clip;
                data.ApplyModifiedPropertiesWithoutUndo();
            });
            var tiles = new List<PieceView>();
            string Quivering() => string.Concat(tiles.Select(tile => tile.GetComponent<Animation>().isPlaying ? "抖" : "停"));
            var sandbox = Set(Laid(new[] { "####", "####", "####" }, new[] { "l..l", ".l..", "...." }));
            tiles = new[] { 0, 3 }.Select(cell => ViewOf(falling.Board.At(Layer.Cover, cell))).ToList();
            Step(sandbox, 5);
            Assert.AreEqual("抖停", Quivering());

            sandbox = Set(Laid(new[] { "R###", "x###", "####" }, new[] { "ll..", "....", "...." }));
            tiles = new[] { 0, 1 }.Select(cell => ViewOf(falling.Board.At(Layer.Cover, cell))).ToList();
            Step(sandbox, 4);
            Assert.AreEqual("抖停", Quivering());
        }

        /// <summary>整节滑过去的不压扁，滑一整格；前一节是头或者是弯头，还是压扁。</summary>
        [Test]
        public void A_tail_can_slide_over_the_link_ahead([Values] bool bent)
        {
            Dress("cutter", view =>
            {
                var data = new SerializedObject(Configure<ChainView>(view, ("seconds", 0.8f)));
                data.FindProperty("slides").boolValue = true;
                data.ApplyModifiedPropertiesWithoutUndo();
            });
            Say('c', "cutter", With("组号", 1), With("开局朝向", Directions.Right));
            Say('d', "cutter", With("组号", 1), With("开局朝向", Directions.Down));
            var sandbox = Set(Laid(bent ? new[] { "cd", "#d" } : new[] { "ccc" }));
            foreach (var (cell, far, flat) in new[] { (bent ? 3 : 2, bent ? 0.5f : 1f, bent), (1, 0.5f, true) })
            {
                var tail = ViewOf(Main(falling, cell));
                Vector3 from = tail.transform.localPosition, size = tail.transform.localScale;
                float moved = 0f, least = 1f;
                Meet();
                Assert.IsTrue(sandbox.Hit(0, DamageKinds.Splash));
                player.Play(sandbox.State.Events);
                while (player.Busy)
                {
                    player.Advance(Frame);
                    if (!tail.gameObject.activeSelf) continue;
                    moved = Mathf.Max(moved, (tail.transform.localPosition - from).magnitude);
                    least = Mathf.Min(least, tail.transform.localScale.x / size.x, tail.transform.localScale.y / size.y);
                }
                Assert.That(moved, Is.EqualTo(far).Within(0.03f));
                Assert.AreEqual(flat, least < 0.5f);
            }
        }

        /// <summary>被消除的先飞到它叫动的那一只身上，再等一下，那一只才动身。</summary>
        [Test]
        public void What_calls_the_bird_flies_to_it_first()
        {
            GameObject hit = Effect("hit"), trail = Effect("trail");
            Dress("fruit", view =>
            {
                var call = Configure<CallView>(view, ("speed", 9f), ("height", 2f), ("wait", 0.5f));
                Wire(call, "hit", hit);
                Wire(call, "trail", trail);
            });
            Say('b', "bird");
            var sandbox = Set(Laid(new[] { "#Y##", "#b#R", "####" }));
            var bird = ViewOf(Main(falling, 5));
            Meet();
            Assert.IsTrue(sandbox.Hit(7, DamageKinds.Match));
            var trailed = new List<Vector3>();
            (float Time, Vector3 At) landed = default;
            now = 0f;
            all.Clear();
            player.Play(sandbox.State.Events);
            for (; player.Busy && now < 9f; now += Frame)
            {
                player.Advance(Frame);
                trailed.AddRange(Effects().Where(one => one.Name == "trail").Select(one => one.At));
                if (landed.Time == 0f && Effects().Any(one => one.Name == "hit")) landed = (now, Effects().Single(one => one.Name == "hit").At);
            }
            float flight = 2f * Mathf.Sqrt(1f + 4f) / 9f;
            Assert.That(landed.Time, Is.EqualTo(flight).Within(Frame * 2f));
            Assert.AreEqual(new Vector3(1f, -1f), landed.At);
            Assert.That(ActsOf(bird, PieceAct.Move).Single().Time, Is.EqualTo(flight + 0.5f).Within(Frame * 2f));
            Assert.Greater(trailed.Max(at => at.y), 0.9f);
        }

        /// <summary>不用等的那几次，动身的动画跳过等的那一段。</summary>
        [Test]
        public void The_wind_up_of_a_move_can_be_skipped()
        {
            AnimationClip rest = new AnimationClip(), fly = new AnimationClip();
            var body = new GameObject("Look").AddComponent<PieceLook>();
            var clip = new GameObject("Body").AddComponent<FxClipPlayer>();
            try
            {
                clip.transform.SetParent(body.transform, false);
                Wire(body, "player", clip);
                Wire(body, "rest", rest);
                var view = Object.Instantiate(views[KindOf("bomb")], root);
                foreach (string side in new[] { "up", "down", "left", "right" }) Wire(Configure<MoveView>(view, ("wait", 1f), ("height", 0f)), "clips." + side, fly);
                var looks = new SerializedObject(view.GetComponent<LookView>());
                looks.FindProperty("common").objectReferenceValue = body;
                looks.FindProperty("rows").arraySize = 0;
                looks.ApplyModifiedPropertiesWithoutUndo();
                view.Prepare();
                view.Show(pieces[KindOf("bomb")], default);
                var shown = view.GetComponentInChildren<FxClipPlayer>();
                foreach (float skipped in new[] { 0f, 1f })
                {
                    view.PlayMove(Vector3.up, player.Fx, skipped);
                    Assert.AreSame(fly, shown.Clip);
                    Assert.AreEqual(skipped, shown.Time);
                }
            }
            finally
            {
                Object.DestroyImmediate(body.gameObject);
                Object.DestroyImmediate(rest);
                Object.DestroyImmediate(fly);
            }
        }

        /// <summary>一次消掉几个，同时飞到它待着的那一格；它只在头一次等，后面接着飞。</summary>
        [Test]
        public void Several_can_call_it_at_once()
        {
            Dress("fruit", view => Wire(Configure<CallView>(view, ("speed", 9f), ("height", 2f), ("wait", 0.5f)), "hit", Effect("hit")));
            Dress("bird", view => Configure<MoveView>(view, ("wait", 1f), ("seconds", 0.35f), ("height", 0f)));
            Say('b', "bird");
            runner = new BoardRunner();
            falling = runner.NewGame(Laid(new[] { "Y####", "G##R#", "B#RGR", "b####" }), 2);
            player.Show(falling);
            var bird = ViewOf(Main(falling, 15));
            var step = runner.Step(falling, PlayerInput.Swap(8, 13));
            Assert.IsTrue(step.Legal);
            var hits = new List<(float Time, Vector3 At)>();
            now = 0f;
            all.Clear();
            player.Play(step.Events);
            int before = 0;
            for (; player.Busy && now < 20f; now += Frame)
            {
                player.Advance(Frame);
                var shown = Effects().Where(one => one.Name == "hit").ToList();
                for (; before < shown.Count; before++) hits.Add((now, shown[before].At));
            }
            var moves = ActsOf(bird, PieceAct.Move).ToList();
            CollectionAssert.AreEqual(new[] { new Vector3(0f, -3f) }, hits.Select(one => one.At).Distinct());
            Assert.AreEqual(3, hits.Count);
            Assert.AreEqual(3, moves.Count);
            Assert.That(moves[0].Time, Is.EqualTo(hits[0].Time + 0.5f).Within(Frame * 3f));
            Assert.That(moves[1].Time - moves[0].Time, Is.EqualTo(1.35f).Within(Frame * 2f));
            Assert.That(moves[2].Time - moves[1].Time, Is.EqualTo(0.35f).Within(Frame * 2f));
            CollectionAssert.AreEqual(new[] { 1.35f, 0.35f, 0.35f }, moves.Select(one => Mathf.Round(one.Seconds * 100f) / 100f));
        }

        /// <summary>组合出来的前摇，看用掉的火箭是横是竖，和两颗是左右换还是上下换。</summary>
        [Test]
        public void The_wind_up_depends_on_how_the_two_were_swapped([Values] bool upright, [Values(Axes.Horizontal, Axes.Vertical)] Axes used)
        {
            Dress("rocket-bomb", view =>
            {
                var blast = Configure<ExplosionView>(view);
                Wire(blast, "windUp", Effect("common"));
                foreach (var way in new[] { "Sideways", "Upright" }) foreach (var axis in new[] { "horizontal", "vertical" }) Wire(blast, "windUp" + way + "." + axis, Effect(way + axis));
            });
            Say('r', "rocket", With("开局方向", used));
            runner = new BoardRunner();
            falling = runner.NewGame(Laid(upright ? new[] { "r#", "*#", "##" } : new[] { "r*", "##", "##" }), 2);
            player.Show(falling);
            var step = runner.Step(falling, PlayerInput.Swap(0, upright ? 2 : 1));
            Assert.IsTrue(step.Legal);
            var seen = new HashSet<string>();
            player.Play(step.Events);
            while (player.Busy)
            {
                player.Advance(Frame);
                foreach (var one in Effects()) if (one.Name == "common" || one.Name.StartsWith("Sideways") || one.Name.StartsWith("Upright")) seen.Add(one.Name);
            }
            CollectionAssert.AreEqual(new[] { (upright ? "Upright" : "Sideways") + (used == Axes.Horizontal ? "horizontal" : "vertical") }, seen);
        }

        /// <summary>传送按朝向连，挨着但不是一条的不连；开头那格没有来的，最后一格没有去的。</summary>
        [Test]
        public void A_belt_joins_the_way_it_carries()
        {
            Dress("belt", _ => { });   // 不在棋子层的，造的时候就加上了四边和内角
            foreach (var (mark, facing) in new[] { ('r', Directions.Right), ('d', Directions.Down), ('l', Directions.Left) }) Say(mark, "belt", With("开局朝向", facing));
            Set(Laid(new[] { "...", "..." }, ground: new[] { "rrd", ".ll" }));
            string At(int cell) => JoinsOf(ViewOf(falling.Board.At(Layer.Ground, cell)));
            Assert.AreEqual("l3", At(0));
            Assert.AreEqual("l2l3", At(1), "下面那一格不接它");
            Assert.AreEqual("l1l2c2", At(2));
            Assert.AreEqual("l0l2c3", At(5));
            Assert.AreEqual("l3", At(4));
        }

        /// <summary>只和外观一样的连：雪化成冰的那一格，旁边的雪马上断开。整片只放一次的特效，按整片几格选，放在正中。</summary>
        [Test]
        public void Snow_only_joins_snow_and_a_whole_patch_dies_with_one_effect()
        {
            GameObject two = Effect("two"), three = Effect("three"), top = Effect("top");
            Dress("target", view =>
            {
                foreach (var look in view.GetComponent<LookView>().All.Distinct())
                {
                    var data = new SerializedObject(AddJoins(look));
                    data.FindProperty("alike").boolValue = true;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                var rows = new SerializedObject(Configure<DeathView>(view));
                var list = rows.FindProperty("more");
                list.arraySize = 3;
                foreach (var (i, whole, open, fx) in new[] { (0, 2, Directions.None, two), (1, 3, Directions.None, three), (2, 0, Directions.Left, top) })
                {
                    list.GetArrayElementAtIndex(i).FindPropertyRelative("whole").intValue = whole;
                    list.GetArrayElementAtIndex(i).FindPropertyRelative("open").intValue = (int)open;
                    list.GetArrayElementAtIndex(i).FindPropertyRelative("fx").objectReferenceValue = fx;
                }
                rows.ApplyModifiedPropertiesWithoutUndo();
            });
            Say('t', "target", With("组号", 1));
            var sandbox = Set(Laid(new[] { "ttt" }));
            string At(int cell) => JoinsOf(ViewOf(Main(falling, cell)));
            Assert.AreEqual("l2l3", At(1));
            Hit(sandbox, 0);
            Assert.AreEqual("l3", At(1));
            Assert.AreEqual("", At(0));
            for (int cell = 0; cell < 3; cell++) while (!Main(falling, cell).IsNone && falling.World.Get<Health>(Main(falling, cell)).Current > 0) Hit(sandbox, cell);
            CollectionAssert.AreEquivalent(new[] { ("three", new Vector3(1f, 0f)), ("top", Vector3.zero) }, Effects());
        }

        /// <summary>卷帘挨一下，整片往上冲过头再弹回，最下面一排卷完才没。</summary>
        [Test]
        public void A_blind_rolls_up_one_row()
        {
            Dress("roller-blind", view =>
            {
                var roll = Configure<RollView>(view, ("seconds", 0.5f), ("height", 1.2f));
                Wire(roll, "mask", view.GetComponentInChildren<SpriteRenderer>(true).sprite);
                Wire(roll, "rail", Effect("rail"));
                Wire(roll, "jewel", Effect("jewel"));
            });
            Say('r', "roller-blind", With("组号", 1));
            var sandbox = Set(Laid(new[] { "RY", "YR" }, new[] { "rr", "rr" }));
            var blind = Enumerable.Range(0, 4).Select(cell => ViewOf(falling.Board.At(Layer.Cover, cell))).ToList();
            // 遮罩从自己这一格一直盖到这一片的最上面；横杆在最上面一排，正中的整片只有一个。
            (float, float) MaskOf(PieceView view) => (view.GetComponentInChildren<SpriteMask>().transform.localPosition.y, view.GetComponentInChildren<SpriteMask>().transform.localScale.y);
            IEnumerable<Vector3> Shown(string name) => blind.SelectMany(view => view.GetComponentsInChildren<Transform>()).Where(one => one.name.StartsWith(name)).Select(one => root.InverseTransformPoint(one.position));
            CollectionAssert.AreEqual(new[] { (0f, 1f), (0f, 1f), (0.5f, 2f), (0.5f, 2f) }, blind.Select(MaskOf));
            CollectionAssert.AreEqual(new[] { Vector3.zero, Vector3.right }, Shown("rail"));
            CollectionAssert.AreEqual(new[] { new Vector3(0.5f, 0f) }, Shown("jewel"));
            float highest = 0f, joined = 0f;
            string whole = JoinsOf(blind[0]);
            Meet();
            Assert.IsTrue(sandbox.Hit(0, DamageKinds.Splash));
            now = 0f;
            all.Clear();
            player.Play(sandbox.State.Events);
            for (; player.Busy && now < 9f; now += Frame)
            {
                player.Advance(Frame);
                Assert.AreEqual(1, blind.Select(view => view.Gem.localPosition).Distinct().Count(), "整片一起动");
                highest = Mathf.Max(highest, blind[0].Gem.localPosition.y);
                if (JoinsOf(blind[0]) == whole) joined = now + Frame;
            }
            Assert.That(now, Is.EqualTo(0.5f).Within(Frame * 3f));
            Assert.That(joined, Is.EqualTo(0.5f).Within(Frame * 3f), "卷完才重新拼");
            Assert.AreNotEqual(whole, JoinsOf(blind[0]));
            Assert.That(highest, Is.EqualTo(1.2f).Within(0.05f));
            CollectionAssert.AreEqual(new[] { true, true, false, false }, blind.Select(view => view.gameObject.activeSelf));
            Assert.IsTrue(blind.All(view => view.Gem.localPosition == Vector3.zero));
        }

        /// <summary>下宽上窄的，两肩没有横杆；正中的那个在最上面一排的正中。</summary>
        [Test]
        public void Only_the_top_row_of_a_blind_has_a_rail()
        {
            Dress("roller-blind", view =>
            {
                var roll = Configure<RollView>(view, ("seconds", 0.5f));
                Wire(roll, "rail", Effect("rail"));
                Wire(roll, "jewel", Effect("jewel"));
            });
            Say('r', "roller-blind", With("组号", 1));
            Set(Laid(new[] { "RYRY", "YRYR" }, new[] { "..rr", "rrrr" }));
            IEnumerable<Vector3> Shown(string name) => root.GetComponentsInChildren<Transform>().Where(one => one.name.StartsWith(name)).Select(one => root.InverseTransformPoint(one.position)).OrderBy(at => at.x);
            CollectionAssert.AreEqual(new[] { new Vector3(2f, 0f), new Vector3(3f, 0f) }, Shown("rail"));
            CollectionAssert.AreEqual(new[] { new Vector3(2.5f, 0f) }, Shown("jewel"));
        }

        /// <summary>从尾巴往回收：头、中间、尾各有样子，挨一下最末一节缩回前一节，前一节变成尾。</summary>
        [Test]
        public void A_chain_knows_its_head_and_tail_while_it_shrinks()
        {
            Dress("cutter", view => Configure<ChainView>(view, ("seconds", 0.8f)));
            Say('c', "cutter", With("组号", 1), With("开局朝向", Directions.Right));
            var rows = views[KindOf("cutter")].GetComponent<LookView>();
            var data = new SerializedObject(rows);
            var list = data.FindProperty("rows");
            for (int i = list.arraySize - 1; i >= 0; i--) if (list.GetArrayElementAtIndex(i).FindPropertyRelative("part").intValue == 0) list.DeleteArrayElementAtIndex(i);
            data.ApplyModifiedPropertiesWithoutUndo();
            Wear("cutter", views[KindOf("cutter")]);
            var sandbox = Set(Laid(new[] { "ccc" }));
            string Shown() => string.Concat(Enumerable.Range(0, 3).Select(cell => Main(falling, cell)).Where(one => !one.IsNone).Select(one => ViewOf(one).Look.Shown.name.Last()));
            Assert.AreEqual("123", Shown());
            var tail = ViewOf(Main(falling, 2));
            Hit(sandbox, 0);
            Assert.AreEqual("13", Shown());
            Assert.AreEqual(0.8f, ActsOf(tail, PieceAct.Die).Single().Seconds, 0.001f);
            Assert.GreaterOrEqual(now, 0.8f - Frame);
            Assert.IsFalse(tail.gameObject.activeSelf);
            Hit(sandbox, 1);
            Assert.AreEqual("1", Shown());
        }

        // ---- 自己变了 ----

        /// <summary>回血、换色这些各放各的，跟着自己；上场时不放。</summary>
        [Test]
        public void Changing_by_itself_has_effects_of_its_own()
        {
            var view = Object.Instantiate(views[KindOf("box")], root);
            var data = new SerializedObject(view.gameObject.AddComponent<ChangeView>());
            var rows = data.FindProperty("rows");
            var kinds = (ChangeKind[])System.Enum.GetValues(typeof(ChangeKind));
            rows.arraySize = kinds.Length;
            for (int i = 0; i < kinds.Length; i++)
            {
                rows.GetArrayElementAtIndex(i).FindPropertyRelative("when").intValue = (int)kinds[i];
                rows.GetArrayElementAtIndex(i).FindPropertyRelative("fx").objectReferenceValue = Effect(kinds[i].ToString());
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            view.Prepare();
            view.Show(pieces[KindOf("box")], default, 1);
            view.PlayFilled(true);
            Assert.IsEmpty(Effects());
            view.PlayHealed(2, player.Fx);
            view.PlayRecolored(Colors.Red, player.Fx);
            foreach (var kind in kinds.Skip(2)) view.PlayFilled(kind == ChangeKind.Hid, kind, player.Fx);
            CollectionAssert.AreEqual(kinds.Select(kind => kind.ToString()), Effects().Select(one => one.Name));
        }

        /// <summary>里面的往哪边跑，就放哪边的。</summary>
        [Test]
        public void Running_away_is_shown_by_its_direction()
        {
            Dress("shrub", view =>
            {
                var data = new SerializedObject(Configure<ChangeView>(view));
                var rows = data.FindProperty("rows");
                rows.arraySize = 4;
                foreach (var (i, way) in new[] { (0, Directions.Up), (1, Directions.Down), (2, Directions.Left), (3, Directions.Right) })
                {
                    rows.GetArrayElementAtIndex(i).FindPropertyRelative("when").intValue = (int)ChangeKind.RanOut;
                    rows.GetArrayElementAtIndex(i).FindPropertyRelative("way").intValue = (int)way;
                    rows.GetArrayElementAtIndex(i).FindPropertyRelative("fx").objectReferenceValue = Effect(way.ToString());
                }
                data.ApplyModifiedPropertiesWithoutUndo();
            });
            Say('s', "shrub", With("开局血量", 1), With("里面有东西", YesNo.Yes));
            Say('e', "shrub", With("开局血量", 1));
            var sandbox = Set(Laid(new[] { "seee#", "####x" }));
            var seen = new List<string>();
            var faces = new List<bool>();
            var steps = new List<Vector3>();
            void Look(PieceView piece, PieceAct act, float seconds)
            {
                if (act == PieceAct.Run) seen.Add(Effects().Last().Name);
                if (act == PieceAct.Hide) faces.Add(piece.Look.State.Full);
                if (act == PieceAct.Run || act == PieceAct.Hide) steps.Add(piece.transform.localPosition);
            }
            player.Acted += Look;
            Step(sandbox, 9);
            Assert.IsNotEmpty(seen);
            CollectionAssert.AreEqual(seen.Select((_, i) => steps[i * 2 + 1].x > steps[i * 2].x ? "Right" : "Left"), seen);
            CollectionAssert.AreEqual(seen.Select((_, i) => i == seen.Count - 1), faces, "只在最后停下的那一丛露脸");
        }

        /// <summary>换了颜色，旧的样子留在新的上面演完退场；再上场就只剩一个。</summary>
        [Test]
        public void An_old_color_can_leave_slowly()
        {
            AnimationClip rest = new AnimationClip(), leave = new AnimationClip();
            try
            {
                var view = Dressed(pieces[KindOf("chameleon")]);
                foreach (var look in view.GetComponent<LookView>().All.Distinct())
                {
                    var body = new GameObject("Body").AddComponent<FxClipPlayer>();
                    body.transform.SetParent(look.transform, false);
                    Wire(look, "player", body);
                    Wire(look, "rest", rest);
                    Wire(look, "leave", leave);
                }
                view = Object.Instantiate(view, root);
                view.Prepare();
                view.Show(pieces[KindOf("chameleon")], Colors.Red, 3);
                List<PieceLook> Shown() => view.GetComponentsInChildren<PieceLook>().ToList();
                var old = Shown().Single();
                view.PlayRecolored(Colors.Blue, player.Fx);
                Assert.AreEqual(2, Shown().Count);
                Assert.AreSame(leave, old.GetComponentInChildren<FxClipPlayer>().Clip);
                Assert.Less(old.transform.localPosition.z, 0f, "盖在新的上面");
                view.Show(pieces[KindOf("chameleon")], Colors.Red, 3);
                Assert.AreSame(old, Shown().Single());
                Assert.AreEqual(Vector3.zero, old.transform.localPosition);
            }
            finally
            {
                Object.DestroyImmediate(rest);
                Object.DestroyImmediate(leave);
            }
        }
    }
}
