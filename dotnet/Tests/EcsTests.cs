using System;
using System.IO;
using System.Linq;
using Match3.Ecs;
using Xunit;

namespace Match3.Tests
{
    public class EcsTests
    {
        [Component("甲")] struct A { [Field("数")] public int Number; public int Hidden; }
        [Component("乙"), Requires(typeof(A))] struct B { }
        [Component("小数")] struct WithFloat { public float X; public WithFloat(float x) { X = x; } }
        [Component("开关")] struct WithBool { public bool X; public WithBool(bool x) { X = x; } }

        static ComponentSet Set() => new ComponentSet().Add<A>().Add<B>();

        [Fact]
        public void Components_can_be_added_read_changed_and_removed()
        {
            var world = new World(Set(), 1);
            var e = world.Create();
            Assert.False(world.Has<A>(e));
            world.Set(e, new A { Number = 3 });
            world.Get<A>(e).Number++;
            Assert.True(world.TryGet(e, out A a));
            Assert.Equal(4, a.Number);
            world.Remove<A>(e);
            Assert.False(world.Has<A>(e));
            Assert.Throws<InvalidOperationException>(() => world.Get<A>(e));
        }

        [Fact]
        public void Entity_numbers_are_never_reused_and_stay_in_order()
        {
            var world = new World(Set(), 2);
            var first = world.Create();
            world.Set(first, new A { Number = 1 });
            var second = world.Create();
            world.Destroy(first);
            var third = world.Create();   // 用的是 first 腾出来的位置
            Assert.False(world.IsAlive(first));
            Assert.False(world.Has<A>(third));
            Assert.Throws<InvalidOperationException>(() => world.Has<A>(first));
            Assert.Equal(new[] { second.Id, third.Id }, Enumerable.Range(0, world.Count).Select(i => world.At(i).Id));
        }

        [Fact]
        public void Data_survives_growth()
        {
            var world = new World(Set(), 1);
            var all = Enumerable.Range(0, 1000).Select(i => { var e = world.Create(); world.Set(e, new A { Number = i }); return e; }).ToArray();
            for (int i = 0; i < all.Length; i++) Assert.Equal(i, world.Get<A>(all[i]).Number);
        }

        [Fact]
        public void Blueprint_stamps_its_components_and_reports_what_is_missing()
        {
            var set = Set();
            var world = new World(set);
            var e = world.Create(new Blueprint(set.Value(new A { Number = 7 }), set.Value<B>()));
            Assert.Equal(7, world.Get<A>(e).Number);
            Assert.True(world.Has<B>(e));

            var missing = new Blueprint(set.Value<B>()).MissingRequirements().Single();
            Assert.Equal(("乙", "甲"), (missing.Component.Name, missing.Missing.Name));
            Assert.Throws<ArgumentException>(() => new Blueprint(set.Value<B>(), set.Value<B>()));
        }

        [Fact]
        public void Only_marked_fields_are_parameters()
        {
            var field = Assert.Single(Set().Find("甲").Fields);
            Assert.Equal("数", field.Name);
        }

        [Fact]
        public void Components_must_hold_only_ints()
        {
            Assert.Throws<ArgumentException>(() => new ComponentSet().Add<WithFloat>());
            Assert.Throws<ArgumentException>(() => new ComponentSet().Add<WithBool>());
        }

        [Fact]
        public void A_component_is_registered_after_what_it_requires()
            => Assert.Throws<ArgumentException>(() => new ComponentSet().Add<B>());

        [Fact]
        public void Checksum_notices_every_change()
        {
            var world = new World(Set());
            ulong Sum() { var c = new Checksum(); world.AddTo(ref c); return c.Value; }
            ulong empty = Sum();
            var e = world.Create();
            ulong created = Sum();
            world.Set(e, new A());
            ulong added = Sum();
            world.Get<A>(e).Hidden = 1;
            ulong changed = Sum();
            world.Set(e, new B());
            Assert.Equal(5, new[] { empty, created, added, changed, Sum() }.Distinct().Count());
            world.Remove<B>(e);
            Assert.Equal(changed, Sum());
        }

#pragma warning disable CS0649   // 这几个只由反射来填
        [Component("甲")]
        struct Limited { [Field("上限")] public int Most; [Opening("开局", nameof(Most), "满的")] public int Now; }
        [Component("乙")]
        struct Unlimited { public int Most; [Opening("开局乙", nameof(Most), "满的")] public int Now; }
        [Component("丙")]
        struct SameName { [Field("上限")] public int Most; [Opening("开局", nameof(Most), "满的")] public int Now; }
#pragma warning restore CS0649

        /// <summary>单独设过的只改那一份，原来的清单不变；超出限制的不设。</summary>
        [Fact]
        public void One_of_a_kind_can_start_differently()
        {
            var set = new ComponentSet().Add<Limited>();
            var opening = set.FindOpening("开局");
            var usual = new Blueprint(set.Value(new Limited { Most = 3 }));
            int Now(int value) => usual.With(new[] { new Opening(opening, value) }).TryGet(out Limited made) ? made.Now : -1;
            Assert.Equal(new[] { 0, 1, 3, 0 }, new[] { Now(0), Now(1), Now(3), Now(4) });
            Assert.True(usual.TryGet(out Limited untouched));
            Assert.Equal((3, 0), (untouched.Most, untouched.Now));
            Assert.Throws<System.ArgumentException>(() => new ComponentSet().Add<Unlimited>());
            Assert.Throws<System.ArgumentException>(() => new ComponentSet().Add<Limited>().Add<SameName>());
        }

        /// <summary>固定的数：换了运行环境或改了算法，这里会先发现。</summary>
        [Fact]
        public void Random_numbers_and_checksums_are_the_same_everywhere()
        {
            var rng = new Rng(0);
            Assert.Equal(new uint[] { 0xE220A839, 0x6E789E6A, 0x06C45D18 }, new[] { rng.Next(), rng.Next(), rng.Next() });
            var checksum = new Checksum();
            checksum.Add(-1);
            checksum.Add("棋子");
            Assert.Equal(0xCA804A4507C9624FUL, checksum.Value);   // 用 Python 另外算出来的
        }

        [Fact]
        public void Random_range_covers_every_value_evenly()
        {
            var rng = new Rng(1);
            var counts = new int[6];
            for (int i = 0; i < 60000; i++) counts[rng.Range(6)]++;
            Assert.All(counts, c => Assert.InRange(c, 9600, 10400));
        }

        [Fact]
        public void Queue_is_first_in_first_out_and_keeps_numbers_valid_while_adding()
        {
            var queue = new EventQueue<int>();
            queue.Enqueue(1, new[] { 10, 11 });
            Assert.True(queue.TryDequeue(out int item, out var numbers));
            for (int i = 0; i < 1000; i++) queue.Enqueue(100 + i, new[] { i, i, i });
            Assert.Equal(1, item);
            Assert.Equal(new[] { 10, 11 }, numbers.ToArray());
            for (int i = 0; i < 1000; i++)
            {
                Assert.True(queue.TryDequeue(out item, out numbers));
                Assert.Equal(100 + i, item);
                Assert.Equal(new[] { i, i, i }, numbers.ToArray());
            }
            Assert.False(queue.TryDequeue(out _, out _));
        }

        /// <summary>最底层不认识棋子，也不认识游戏业务；玩法层不认识具体是哪种棋子。</summary>
        [Theory]
        [InlineData("Assets/Core/Ecs", "棋", "颜色", "水果", "炸弹", "关卡", "Board", "Piece", "Color", "Match3.Game")]
        [InlineData("Assets/Core/Game", "水果", "炸弹", "Fruit", "Bomb", "fruit", "bomb")]
        public void Lower_layers_do_not_know_about_higher_ones(string folder, params string[] words)
        {
            foreach (var file in Directory.GetFiles(Repo.Path(folder), "*.cs", SearchOption.AllDirectories))
                foreach (var word in words)
                    Assert.False(File.ReadAllText(file).Contains(word), Path.GetFileName(file) + " 里出现了「" + word + "」");
        }
    }
}
