using System.Collections.Generic;
using System.Linq;
using Match3.Client;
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

        /// <summary>先演完那一段才算死亡，格子才空出来。特效可以一开始演就放。</summary>
        [Test]
        public void A_piece_can_act_before_it_dies([Values] bool early)
        {
            GameObject boom = Effect("boom"), left = Effect("left"), up = Effect("up");
            Dress("cutter", view =>
            {
                Configure<ChainView>(view, ("seconds", 0f));
                var data = Wire(Configure<DeathView>(view, ("before", 0.5f)), "fx", boom);
                data.FindProperty("early").boolValue = early;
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
            Assert.GreaterOrEqual(dropped, died);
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

        // ---- 放出来 ----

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
                var move = Configure<MoveView>(view, ("seconds", 0.9f));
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
            Dress("roller-blind", view => Configure<RollView>(view, ("seconds", 0.5f), ("height", 1.2f)));
            Say('r', "roller-blind", With("组号", 1));
            var sandbox = Set(Laid(new[] { "RY", "YR" }, new[] { "rr", "rr" }));
            var blind = Enumerable.Range(0, 4).Select(cell => ViewOf(falling.Board.At(Layer.Cover, cell))).ToList();
            float highest = 0f;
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
            }
            Assert.That(now, Is.EqualTo(0.5f).Within(Frame * 3f));
            Assert.That(highest, Is.EqualTo(1.2f).Within(0.05f));
            CollectionAssert.AreEqual(new[] { true, true, false, false }, blind.Select(view => view.gameObject.activeSelf));
            Assert.IsTrue(blind.All(view => view.Gem.localPosition == Vector3.zero));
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
    }
}
