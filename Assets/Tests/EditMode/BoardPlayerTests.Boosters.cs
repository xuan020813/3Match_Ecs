using System.Linq;
using Match3.Authoring;
using Match3.Client;
using Match3.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    /// <summary>用道具：先敲下去，敲到了棋盘上才有动静。</summary>
    public partial class BoardPlayerTests
    {
        const float HitAt = 0.4f;

        /// <summary>给编号是 <paramref name="id"/> 的道具配一份画面，然后用一次，播完。</summary>
        void Use(PlayerInput input, params string[] main)
        {
            var look = ScriptableObject.CreateInstance<BoosterAsset>();
            look.name = input.Booster;
            var data = new SerializedObject(look);
            data.FindProperty("hitAt").floatValue = HitAt;
            data.ApplyModifiedPropertiesWithoutUndo();
            player.Boosters = new[] { look };
            Observe(player);
            falling = runner.NewGame(Laid(main), 1);
            player.Show(falling);
            Meet();
            var result = runner.Step(falling, input);
            Assert.AreEqual(Reject.None, result.Reject);
            Watch(result.Events, Frame);
            CheckPlan(Frame, input.ToString());
            CollectionAssert.AreEquivalent(OnBoard(falling).Select(one => (one, falling.World.Get<Unit>(one).Cell)), frames.Last().At.Select(one => (one.Key, (int)(one.Value.y * main[0].Length + one.Value.x))));
        }

        [Test]
        public void Nothing_happens_before_the_booster_lands([Values("hammer", "star-hammer", "rainbow", "free-swap")] string id)
        {
            Use(PlayerInput.Use(id, 5, id == "free-swap" ? 6 : -1), "YGYB", "GRPY", "BGRB");
            Assert.AreEqual(content.BoosterOf(id), planned.Used);
            var first = planned.Acts[0];
            Assert.AreEqual((PieceAct.Use, true, 5, HitAt), (first.Act.Value, first.Who.Entity.IsNone, first.Who.Cell, first.Seconds));
            Assert.AreEqual(HitAt, all[0].Time, Frame + 0.001f);
            Assert.IsTrue(planned.Acts.Skip(1).All(act => act.At >= first.At + HitAt - 0.001f));
        }

        /// <summary>星锤从点的那一格往外扫；还没有扫到的格子，上面的不能先掉进来。</summary>
        [Test]
        public void The_star_hammer_sweeps_outwards()
        {
            Use(PlayerInput.Use("star-hammer", 10), "YGYBG", "BYGYB", "RGBRY");
            Assert.AreEqual(7, held.Count);
            foreach (var (time, _, at) in held) Assert.AreEqual(HitAt + Timing.Spread * (at - new Vector2(0f, 2f)).magnitude, time, Frame + 0.001f);
        }

        /// <summary>没有配画面的，和关卡编辑器里资产没有载入的，马上生效。</summary>
        [Test]
        public void A_booster_without_a_look_lands_at_once()
        {
            falling = runner.NewGame(Laid(new[] { "YGY", "GRB" }), 1);
            player.Show(falling);
            Meet();
            Watch(runner.Step(falling, PlayerInput.Use("hammer", 4)).Events, Frame);
            Assert.AreEqual(0f, all[0].Time);
        }

        /// <summary>道具洗牌和自动洗牌是同一种画面，不用等敲下去。</summary>
        [Test]
        public void The_shuffle_booster_slides_everything_too()
        {
            float? slid = null;
            player.Shuffling += seconds => slid = seconds;
            falling = runner.NewGame(Laid(new[] { "RGBRG", "YGBRY", "GRYBB" }), 1);
            player.Show(falling);
            Meet();
            var result = runner.Step(falling, PlayerInput.Use("shuffle"));
            Assert.AreEqual(Reject.None, result.Reject);
            Watch(result.Events, Frame);
            Assert.AreEqual(Timing.Shuffle, slid);
            Assert.AreEqual(result.Events.Count(e => e.Kind == EventKind.Moved), all.Count(one => one.Act == PieceAct.Shuffle));
        }
    }
}
