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
        enum Way { None = 0, [Label("左")] Left = 1, [Label("右")] Right = 2 }
        [Component("丁")]
        struct Free { [Opening("编", "没有")] public int Number; [Opening("开", "否")] public YesNo On; [Opening("边", "没有")] public Way Way; [Opening("对", nameof(Most), "没有")] public Pair Pair; [Field("上限")] public int Most; }
        struct Pair : IOpeningValue
        {
            public int First, Second;
            public Type LimitType => typeof(int);
            public bool Fits(object limit) => First + Second <= (int)limit;
        }
        [Component("戊")]
        struct WrongLimit { [Field("上限")] public Way Most; [Opening("对", nameof(Most), "没有")] public Pair Pair; }
        [Component("己")]
        struct NoValue { [Opening("开局", "没有")] public Hollow Now; }
        struct Hollow { public int Number; }

        [Component("旧")] struct Before { [Field("数")] public int Number; public int Hidden; }
        [Component("新")] struct After { [Field("数")] public int Number; [Field("甲", Optional = true)] public YesNo First; [Field("乙", Optional = true)] public YesNo Second; public int Hidden; }
        struct Two { public int First, Second; }
        struct Three { public int First, Second; [AddedLater] public int Third; }
        [Component("旧结构")] struct WithTwo { [Field("数")] public Two Numbers; public int Hidden; }
        [Component("新结构")] struct WithThree { [Field("数")] public Three Numbers; public int Hidden; }
#pragma warning restore CS0649

        /// <summary>没有上限的整数、是或否、枚举、自己的结构，都能单独设；限制要和它对得上。</summary>
        [Fact]
        public void Many_kinds_of_values_can_be_set_one_by_one()
        {
            var set = new ComponentSet().Add<Free>();
            Opening Set(string name, object value) => new Opening(set.FindOpening(name), value);
            var usual = new Blueprint(set.Value(new Free { Most = 3 }));
            var all = new[] { Set("编", 1000), Set("开", YesNo.Yes), Set("边", 2), Set("对", new Pair { First = 1, Second = 2 }) };
            Assert.All(all, one => Assert.True(usual.Allows(one)));
            Assert.All(new[] { Set("编", 0), Set("边", 0), Set("边", 3), Set("对", new Pair { First = 4 }) }, one => Assert.False(usual.Allows(one)));
            Assert.True(usual.With(all).TryGet(out Free made));
            Assert.Equal((1000, YesNo.Yes, Way.Right, 1, 2), (made.Number, made.On, made.Way, made.Pair.First, made.Pair.Second));
            Assert.Equal((Way.Right, 2), (all[2].Value, (int)all[2].Value));   // 枚举给的是数字，拿到的是枚举

            Assert.Throws<ArgumentException>(() => new ComponentSet().Add<WrongLimit>());
            Assert.Throws<ArgumentException>(() => new ComponentSet().Add<NoValue>());
        }

        /// <summary>给已有的组件加可省略的参数，没有用到它的，校验码和以前一样；用到了就不同，用的是哪一个也分得出。</summary>
        [Fact]
        public void An_optional_field_that_is_not_used_does_not_change_the_checksum()
        {
            ulong before = Sum(new Before { Number = 3, Hidden = 4 });
            Assert.Equal(before, Sum(new After { Number = 3, Hidden = 4 }));
            Assert.Equal(3, new[] { before, Sum(new After { Number = 3, Hidden = 4, First = YesNo.Yes }), Sum(new After { Number = 3, Hidden = 4, Second = YesNo.Yes }) }.Distinct().Count());
            Assert.NotEqual(before, Sum(new After { Number = 0, Hidden = 4 }));   // 别的参数是 0 照样算

            var type = new ComponentSet().Add<After>().Types.Single();
            Assert.Equal(new[] { "甲" }, type.Fields.Where(field => field.IsOmitted(new After { Second = YesNo.Yes })).Select(field => field.Name));
        }

        static ulong Sum<T>(T value) where T : unmanaged
        {
            var set = new ComponentSet().Add<T>();
            var world = new World(set);
            world.Create(new Blueprint(set.Value(value)));
            var checksum = new Checksum();
            world.AddTo(ref checksum);
            return checksum.Value;
        }

        /// <summary>给参数用的结构加字段也一样；结构里原来的字段是 0 照样算。</summary>
        [Fact]
        public void A_later_part_of_a_value_that_is_not_used_does_not_change_the_checksum()
        {
            ulong Now(int first, int second, int third) => Sum(new WithThree { Numbers = new Three { First = first, Second = second, Third = third }, Hidden = 4 });
            Assert.Equal(Sum(new WithTwo { Numbers = new Two { First = 1 }, Hidden = 4 }), Now(1, 0, 0));
            Assert.Equal(4, new[] { Now(1, 0, 0), Now(0, 1, 0), Now(1, 1, 0), Now(1, 0, 1) }.Distinct().Count());
        }

        /// <summary>单独设过的只改那一份，原来的清单不变；能不能这样设，要先问。</summary>
        [Fact]
        public void One_of_a_kind_can_start_differently()
        {
            var set = new ComponentSet().Add<Limited>();
            var opening = set.FindOpening("开局");
            var usual = new Blueprint(set.Value(new Limited { Most = 3 }));
            Assert.Equal(new[] { false, true, true, false }, new[] { 0, 1, 3, 4 }.Select(value => usual.Allows(new Opening(opening, value))));
            Assert.True(usual.With(new[] { new Opening(opening, 2) }).TryGet(out Limited made));
            Assert.Equal((3, 2), (made.Most, made.Now));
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
