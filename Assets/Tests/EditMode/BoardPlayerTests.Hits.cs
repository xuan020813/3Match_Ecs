using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Match3.Tests.EditMode
{
    /// <summary>挨打没死时，和还差什么、还差几个，画面上看得见。</summary>
    public partial class BoardPlayerTests
    {
        static T Asset<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>("Assets/HotUpdate/Art/Pieces/" + path);

        /// <summary>换一种画面，棋盘重新做一个。</summary>
        void Wear(string id, PieceView view)
        {
            views[KindOf(id)] = view;
            player = new BoardPlayer(root, Cell, Ground, Color.white, Color.white, new BoardTiming(), views, preparedFx: 0);
            player.Acted += (piece, act, seconds) => all.Add((piece, act, now, seconds));
        }

        static ColorCounts Counts(params (Colors Color, int Count)[] some)
        {
            var counts = new ColorCounts();
            foreach (var (color, count) in some) counts[color] = count;
            return counts;
        }

        /// <summary>每一格现在画的是哪张图，空了的写空。</summary>
        static string SlotsOf(PieceView view) => string.Join(" ", view.Look.GetComponentsInChildren<ColorSlot>().Select(slot =>
            slot.GetComponent<FxClipPlayer>().Clip.name.Contains("Full") ? slot.GetComponent<SpriteRenderer>().sprite.name.Split('_')[1] : "空"));

        // ---- 颜色次数 ----

        /// <summary>蘑菇箱里画着剩下的颜色，同色的挨着；挨一下，用掉的那种颜色空一格。</summary>
        [Test]
        public void A_box_shows_the_colors_it_still_needs()
        {
            Say('m', "mushroom-box", With("颜色次数", Counts((Colors.Blue, 1), (Colors.Red, 2), (Colors.Pink, 1))));
            var sandbox = Set(Laid(new[] { "m.", ".." }));
            var box = ViewOf(Main(falling, 0));
            Assert.AreEqual("Red Red Blue Pink", SlotsOf(box));
            var shown = SlotsOf(box).Split(' ');
            for (int hits = 1; hits < 4; hits++)
            {
                Hit(sandbox, 0, DamageKinds.Explosion);
                var spent = falling.Events.Single(e => e.Kind == EventKind.ColorSpent).Traits.Color;
                shown[System.Array.IndexOf(shown, spent.ToString())] = "空";
                Assert.AreEqual(string.Join(" ", shown), SlotsOf(box), "第 " + hits + " 下");
            }
        }

        /// <summary>八瓶液体，每少一瓶就换一个外观，换了以后空着的还是空着。下一个用同一份画面的，是满的。</summary>
        [Test]
        public void Spent_colors_stay_spent_when_the_look_changes()
        {
            Say('b', "liquid-explosive-box", With("颜色次数", Counts((Colors.Green, 8))));
            var level = Laid(new[] { "b.", ".." });
            var sandbox = Set(level);
            var box = ViewOf(Main(falling, 0));
            int Empty() => box.Look.GetComponentsInChildren<ColorSlot>().Count(slot => slot.GetComponent<FxClipPlayer>().Clip.name.EndsWith("_Run"));
            var looks = new HashSet<PieceLook> { box.Look.Shown };
            for (int hits = 1; hits <= 5; hits++)
            {
                Hit(sandbox, 0, DamageKinds.Explosion);
                looks.Add(box.Look.Shown);
                Assert.AreEqual(hits, Empty(), box.Look.Shown.name);
            }
            Assert.AreEqual(6, looks.Count);
            Set(level);
            Assert.AreEqual(0, Empty());
        }

        /// <summary>颜色次数还没定的，画预制体上放好的那几种。</summary>
        [Test]
        public void An_undecided_box_shows_the_sample_colors()
        {
            var box = Object.Instantiate(views[KindOf("mushroom-box")], root);
            box.Prepare();
            box.Show(pieces[KindOf("mushroom-box")], default, 4);
            string sample = SlotsOf(box);
            box.PlayColorsLeft(Counts((Colors.Pink, 4)));
            Assert.AreEqual("Pink Pink Pink Pink", SlotsOf(box));
            box.PlayColorsLeft(null);
            Assert.AreEqual(sample, SlotsOf(box));
            Assert.AreEqual(4, sample.Split(' ').Distinct().Count());
        }

        // ---- 还差几个 ----

        void Collecting(params Collect[] collects)
        {
            Wear("collector", Asset<GameObject>("curtain/curtain.prefab").GetComponent<PieceView>());
            Say('c', "collector", With("组号", 1));
            tweak = level => level.Groups = new[] { new GroupGoal(1, collects) };
        }

        /// <summary>现在看得见的牌子：在哪里，还差几个。</summary>
        List<(Vector3 At, int Left)> Tags() => root.GetComponentsInChildren<GoalTag>().Select(tag => (root.InverseTransformPoint(tag.transform.position), tag.Left)).ToList();

        /// <summary>牌子挂在一片的正中，画在这一片的上面。不挨着的各挂一块，收集到了一起减。</summary>
        [Test]
        public void Each_patch_of_a_group_shows_how_many_are_missing()
        {
            Collecting(new Collect(KindOf("fruit"), 3, Colors.Red));
            var sandbox = Set(Laid(new[] { "cc.c", "cc.c", "cc.c", "RRYY" }));
            CollectionAssert.AreEqual(new[] { (new Vector3(0.5f, -1f), 3), (new Vector3(3f, -1f), 3) }, Tags());
            var group = root.GetComponentInChildren<GoalTag>().GetComponent<SortingGroup>();
            Assert.IsTrue(group.sortAtRoot && group.sortingLayerName == "Chain" && group.sortingOrder > 0, "不会被旁边的布盖住");

            Hit(sandbox, 14, DamageKinds.Match);
            CollectionAssert.AreEqual(new[] { 3, 3 }, Tags().Select(tag => tag.Left), "黄的不算");
            Hit(sandbox, 12, DamageKinds.Match);
            CollectionAssert.AreEqual(new[] { 2, 2 }, Tags().Select(tag => tag.Left));
        }

        /// <summary>有朝向的，牌子可以挂在它的后面，收集到的特效跟着朝向转。</summary>
        [Test]
        public void A_tag_can_hang_behind_what_faces_somewhere()
        {
            Collecting(new Collect(KindOf("fruit"), 3, Colors.Red));
            var view = Object.Instantiate(views[KindOf("collector")], root);
            var data = Wire(Configure<GoalView>(view, ("behind", 0.6f)), "collectFx", Effect("got"));
            data.FindProperty("drawn").intValue = (int)Directions.Right;
            data.ApplyModifiedPropertiesWithoutUndo();
            view.Prepare();
            view.Show(pieces[KindOf("collector")], Directions.Up);
            view.PlayGoal(new[] { new Collect(KindOf("fruit"), 3, Colors.Red) }, new[] { 3 }, new GoalPlace(Vector3.zero, 2));
            Assert.AreEqual(new Vector3(0f, -0.6f), Tags().Single().At);
            view.PlayCollected(0, 2, player.Fx);
            var got = player.Fx.Active.Single(one => one.Instance.name.StartsWith("got")).Instance.transform;
            Assert.AreEqual((new Vector3(0f, -0.6f), 90f), (got.localPosition, Mathf.Round(got.localEulerAngles.z)));
        }

        /// <summary>几条要求几块牌子并排，够了的那一块先收掉。全部够了，牌子先拉下来，再整组一起死亡。</summary>
        [Test]
        public void A_group_dies_together_after_the_last_tag_is_pulled()
        {
            Collecting(new Collect(KindOf("fruit"), 1, Colors.Red), new Collect(KindOf("fruit"), 1, Colors.None));
            var sandbox = Set(Laid(new[] { "cc", "cc", "RY" }));
            var curtain = Enumerable.Range(0, 4).Select(cell => ViewOf(Main(falling, cell))).ToList();
            var tags = Tags();
            Assert.AreEqual((2, 0.5f, -0.5f), (tags.Count, tags.Average(tag => tag.At.x), tags[0].At.y));
            Assert.Greater(tags[1].At.x, tags[0].At.x);

            Hit(sandbox, 5, DamageKinds.Match);
            Assert.AreEqual(1, Tags().Count);
            Hit(sandbox, 4, DamageKinds.Match);
            var fruit = all.First(one => one.Act == PieceAct.Die && !curtain.Contains(one.Piece)).Time;
            var died = curtain.Select(view => ActsOf(view, PieceAct.Die).Single().Time).Distinct().Single();
            float pull = curtain[0].SecondsBeforeDying(player.Fx, pieces[KindOf("collector")]);
            Assert.Greater(pull, 0f);
            Assert.That(died, Is.EqualTo(fruit + pull).Within(Frame * 2f));
        }

        // ---- 受击特效 ----

        /// <summary>挨一下，按打完还剩几点血放；写 0 的每一下都放，写 −1 的打空了还留着才放。</summary>
        [Test]
        public void Each_level_of_health_has_its_own_hit_effect()
        {
            var piece = Object.Instantiate(views[KindOf("box")], root);
            if (!piece.TryGetComponent(out HurtView hurt)) hurt = piece.gameObject.AddComponent<HurtView>();
            var fx = new[] { "red", "yellow", "green" }.Select(name => { var one = new GameObject(name); one.transform.SetParent(root, false); one.SetActive(false); return one; }).ToArray();
            var data = new SerializedObject(hurt);
            var rows = data.FindProperty("rows");
            rows.arraySize = 3;
            foreach (var (i, left, up) in new[] { (0, 0, 0f), (1, 2, 0.5f), (2, -1, 0f) })
            {
                rows.GetArrayElementAtIndex(i).FindPropertyRelative("left").intValue = left;
                rows.GetArrayElementAtIndex(i).FindPropertyRelative("fx").objectReferenceValue = fx[i];
                rows.GetArrayElementAtIndex(i).FindPropertyRelative("offset").vector2Value = new Vector2(0f, up);
            }
            data.ApplyModifiedProperties();
            piece.Prepare();
            piece.transform.localPosition = new Vector3(2f, -1f);
            piece.Show(pieces[KindOf("box")], default, 3);
            string[] Playing(int left)
            {
                player.Fx.Stop();
                piece.PlayHurt(left, player.Fx);
                return player.Fx.Active.Select(one => one.Instance.name.Replace("(Clone)", "") + one.Instance.transform.localPosition.ToString("0.0")).ToArray();
            }
            CollectionAssert.AreEqual(new[] { "red(2.0, -1.0, 0.0)", "yellow(2.0, -0.5, 0.0)" }, Playing(2));
            CollectionAssert.AreEqual(new[] { "red(2.0, -1.0, 0.0)" }, Playing(1));
            CollectionAssert.AreEqual(new[] { "red(2.0, -1.0, 0.0)", "green(2.0, -1.0, 0.0)" }, Playing(0));
        }

        /// <summary>挨打的片段播完，接着回到平常。</summary>
        [Test]
        public void A_hit_clip_goes_back_to_rest_when_it_is_over()
        {
            var player = new GameObject("Body").AddComponent<FxClipPlayer>();
            try
            {
                AnimationClip hurt = Asset<AnimationClip>("mushroom-box/Animation/MushroomSpent.anim"), rest = Asset<AnimationClip>("mushroom-box/Animation/MushroomFull.anim");
                player.Play(hurt, then: rest);
                player.Time = hurt.length * 0.9f;
                player.Continue();
                Assert.AreSame(hurt, player.Clip);
                player.Time = hurt.length + 0.01f;
                player.Continue();
                Assert.AreSame(rest, player.Clip);
                Assert.That(player.Time, Is.EqualTo(0.01f).Within(0.001f));
                player.Time = 9f;
                player.Continue();
                Assert.AreSame(rest, player.Clip);
            }
            finally { Object.DestroyImmediate(player.gameObject); }
        }
    }
}
