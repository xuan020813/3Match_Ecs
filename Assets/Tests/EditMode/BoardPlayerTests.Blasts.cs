using System.Collections.Generic;
using System.Linq;
using Match3.Client;
using Match3.Ecs;
using Match3.Game;
using NUnit.Framework;
using UnityEngine;

namespace Match3.Tests.EditMode
{
    /// <summary>光束停在哪里，一格一格地打，整排一起收，直接消除。</summary>
    public partial class BoardPlayerTests
    {
        /// <summary>打掉这一格，看每条光束的每一样东西什么时候停的，写成「哪一条/哪一样」。一直在飞的不在里面。</summary>
        Dictionary<string, float> Beams(Sandbox sandbox, int cell)
        {
            var stops = new Dictionary<string, float>();
            Meet();
            Assert.IsTrue(sandbox.Destroy(cell).Legal);
            player.Play(sandbox.State.Events);
            for (now = 0f; player.Busy && now < 20f; now += Frame, player.Advance(Frame))
                foreach (var beam in player.Fx.Active.SelectMany(fx => fx.Instance.GetComponentsInChildren<BlastView>()))
                    foreach (Transform one in beam.transform)
                        if (!one.gameObject.activeSelf || one.name != "Head" && one.GetComponentsInChildren<ParticleSystem>().All(system => !system.emission.enabled))
                            stops.TryAdd((beam.name + "/" + one.name).Replace("(Clone)", ""), now);
            return stops;
        }

        /// <summary>撞上橡子的那一头停在它那一格，另一头照常。特效下次再用时，两头都重新飞。</summary>
        [Test]
        public void A_beam_stops_at_what_can_stop_it()
        {
            Say('r', "rocket", With("开局方向", Axes.Horizontal));
            Say('a', "acorn");
            var stops = Beams(Set(Laid(new[] { "aYrGBaGB", "########" })), 2);
            CollectionAssert.AreEquivalent(new[] { "FX_Rocket01_Fly/Head", "FX_Rocket01_Fly/Trail1", "FX_Rocket01_Fly/Trail2" }, stops.Keys);
            float spread = new BoardTiming().Spread;
            Assert.AreEqual(2 * spread, stops["FX_Rocket01_Fly/Head"], Frame * 1.5f);
            Assert.AreEqual(2 * spread, stops["FX_Rocket01_Fly/Trail1"], Frame * 1.5f);
            Assert.AreEqual(3 * spread, stops["FX_Rocket01_Fly/Trail2"], Frame * 1.5f);

            CollectionAssert.AreEquivalent(new[] { "FX_Rocket01_Fly/Trail2" }, Beams(Set(Laid(new[] { "GYrGBaGB", "########" })), 2).Keys);
            CollectionAssert.IsEmpty(Beams(Set(Laid(new[] { "GYrGBGGB", "########" })), 2));
        }

        /// <summary>三横三竖的，只停撞上的那一条。</summary>
        [Test]
        public void Only_the_beam_that_runs_into_it_stops()
        {
            Say('+', "rocket-bomb");
            Say('a', "acorn");
            CollectionAssert.AreEquivalent(new[] { "Rocket01_3/Trail2" }, Beams(Set(Laid(new[]
            {
                "RGYRGYR",
                "YRGYRaG",
                "GYR+YRG",
                "RGYRGYR",
                "YRGYRGY",
            })), 17).Keys);
        }

        /// <summary>飞过去才打出来的光束，也一样停。</summary>
        [Test]
        public void A_beam_that_lands_first_stops_too()
        {
            Say('+', "drone-rocket", With("开局方向", Axes.Vertical));
            Say('i', "ice");
            Say('a', "acorn");
            var stops = Beams(Set(Laid(new[] { "+GR", "GYa", "YRG", "RGY", "GYR" }, new[] { "...", "...", "...", "..i", "..." })), 0);
            CollectionAssert.AreEquivalent(new[] { "FX_Rocket02_Fly/Head", "FX_Rocket02_Fly/Trail1" }, stops.Keys);
        }

        /// <summary>「向前一排」只往前面射，橡子挡不住它。</summary>
        [Test]
        public void A_blast_ahead_only_beams_forward()
        {
            views[KindOf("anchor-launcher")] = views[KindOf("rocket-rocket")];
            player = new BoardPlayer(root, Cell, Ground, Color.white, Color.white, new BoardTiming(), views, preparedFx: 0);
            Say('>', "anchor-launcher", With("开局朝向", Directions.Right));
            Say('a', "acorn");
            var stops = Beams(Set(Laid(new[] { "GY>GaRY", "#######" })), 2);
            CollectionAssert.AreEquivalent(new[] { "Rocket01/Head", "Rocket01/Trail1", "Rocket02/Head", "Rocket02/Trail1", "Rocket02/Trail2" }, stops.Keys);
            Assert.AreEqual(0f, stops.Values.Max());
        }

        /// <summary>「打到空」从近到远一下接一下：同一格的隔开一点，前面没打完不打后面。</summary>
        [Test]
        public void Hitting_until_empty_goes_one_hit_after_another()
        {
            Say('>', "anchor-launcher", With("开局朝向", Directions.Right));
            Say('c', "chest", Holding("box"));
            var sandbox = Set(Laid(new[] { ">RxcY", "#####" }));
            PieceView fruit = ViewOf(Main(falling, 1)), box = ViewOf(Main(falling, 2)), chest = ViewOf(Main(falling, 3)), last = ViewOf(Main(falling, 4));
            Step(sandbox, 0);
            float spread = new BoardTiming().Spread;
            float First(PieceView piece, PieceAct act) => ActsOf(piece, act).First().Time;
            var hits = ActsOf(box, PieceAct.Hurt).Select(one => one.Time).Append(First(box, PieceAct.Die)).ToList();
            Assert.AreEqual(3, hits.Count);
            for (int i = 1; i < hits.Count; i++) Assert.AreEqual(spread, hits[i] - hits[i - 1], Frame * 1.5f);
            Assert.LessOrEqual(First(fruit, PieceAct.Die), hits[0]);
            Assert.GreaterOrEqual(First(chest, PieceAct.Die), hits.Last());
            var inside = all.Last(one => one.Act == PieceAct.Die && one.Piece != last);   // 箱子里露出来的，最后才打掉
            Assert.Greater(inside.Time, First(chest, PieceAct.Die));
            Assert.GreaterOrEqual(First(last, PieceAct.Die), inside.Time);
        }

        /// <summary>打到哪一颗，都是最下面一排和它挨打的同时一起收掉。</summary>
        [Test]
        public void A_sheet_loses_its_lowest_row_at_once()
        {
            Say('b', "roller-blind", With("组号", 1));
            var sandbox = Set(Laid(new[] { "*RGY", "GYRG", "YGYR" }, new[] { "..bb", ".bbb", ".bbb" }));
            var sheet = new[] { 2, 3, 5, 6, 7, 9, 10, 11 }.Select(cell => ViewOf(falling.Board.At(Layer.Cover, cell))).ToList();
            Step(sandbox, 0);
            float struck = all.Single(one => one.Act == PieceAct.Hurt).Time;
            CollectionAssert.AreEquivalent(sheet.Skip(5).Select(one => (one, struck)), all.Where(one => one.Act == PieceAct.Die && sheet.Contains(one.Piece)).Select(one => (one.Piece, one.Time)));
        }

        /// <summary>直接消除的，落地的那一刻不见，下面压着的没有事。</summary>
        [Test]
        public void A_key_opens_the_chain_when_it_lands()
        {
            Say('k', "magic-key");
            Say('c', "magic-chain");
            var sandbox = Set(Laid(new[] { "k.R", "x.x" }, new[] { "..c", "..." }));
            PieceView key = ViewOf(Main(falling, 0)), chain = ViewOf(falling.Board.At(Layer.Cover, 2)), fruit = ViewOf(Main(falling, 2));
            Step(sandbox, 0);
            Assert.AreEqual(ActsOf(key, PieceAct.Hit).Single().Time, ActsOf(chain, PieceAct.Die).Single().Time);
            CollectionAssert.IsEmpty(all.Where(one => one.Piece == fruit));
        }
    }
}
