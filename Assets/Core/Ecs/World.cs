using System;
using System.Collections.Generic;

namespace Match3.Ecs
{
    /// <summary>
    /// 存放实体和它们的组件。只管存取，不含任何逻辑。遍历一律按实体编号从小到大。
    /// </summary>
    public sealed class World
    {
        const int Dead = -1;

        readonly ComponentSet set;
        readonly Pool[] pools;        // 按登记的先后
        readonly Pool[] poolByType;   // 按 TypeId，查得快
        ulong[] masks;                // 位置 → 有哪些组件
        int[] slots = new int[256];   // 编号 → 位置
        readonly Stack<int> freeSlots = new Stack<int>();
        readonly List<int> alive = new List<int>();   // 活着的编号，从小到大
        int usedSlots;
        int lastId;

        public World(ComponentSet set, int capacity = 128)
        {
            this.set = set;
            masks = new ulong[Math.Max(1, capacity)];
            pools = new Pool[set.Types.Count];
            int highest = -1;
            for (int i = 0; i < pools.Length; i++)
            {
                pools[i] = set.Types[i].NewPool(masks.Length);
                highest = Math.Max(highest, set.Types[i].TypeId);
            }
            poolByType = new Pool[highest + 1];
            for (int i = 0; i < pools.Length; i++) poolByType[set.Types[i].TypeId] = pools[i];
        }

        public int Count => alive.Count;
        /// <summary>按编号从小到大的第 <paramref name="index"/> 个实体。</summary>
        public Entity At(int index) => new Entity(alive[index]);

        public Entity Create()
        {
            int id = ++lastId;
            if (id >= slots.Length) Array.Resize(ref slots, slots.Length * 2);
            int slot = freeSlots.Count > 0 ? freeSlots.Pop() : usedSlots++;
            if (slot >= masks.Length)
            {
                Array.Resize(ref masks, masks.Length * 2);
                foreach (var pool in pools) pool.Resize(masks.Length);
            }
            masks[slot] = 0;
            slots[id] = slot;
            alive.Add(id);
            return new Entity(id);
        }

        public Entity Create(Blueprint blueprint)
        {
            var entity = Create();
            blueprint.Write(this, entity);
            return entity;
        }

        public void Destroy(Entity entity)
        {
            int slot = SlotOf(entity);
            masks[slot] = 0;
            slots[entity.Id] = Dead;
            freeSlots.Push(slot);
            alive.RemoveAt(alive.BinarySearch(entity.Id));
        }

        public bool IsAlive(Entity entity) => entity.Id > 0 && entity.Id <= lastId && slots[entity.Id] != Dead;

        public bool Has<T>(Entity entity) where T : unmanaged => (masks[SlotOf(entity)] & PoolOf<T>().Bit) != 0;

        /// <summary>
        /// 直接拿到组件，可以改。拿着它的时候不要新建实体：地方不够时数据会搬走，手里的就失效了。
        /// </summary>
        public ref T Get<T>(Entity entity) where T : unmanaged
        {
            var pool = PoolOf<T>();
            int slot = SlotOf(entity);
            if ((masks[slot] & pool.Bit) == 0) throw new InvalidOperationException(entity + " 没有组件 " + pool.Type.Name + "。");
            return ref pool.Data[slot];
        }

        public bool TryGet<T>(Entity entity, out T value) where T : unmanaged
        {
            var pool = PoolOf<T>();
            int slot = SlotOf(entity);
            bool has = (masks[slot] & pool.Bit) != 0;
            value = has ? pool.Data[slot] : default;
            return has;
        }

        /// <summary>加上组件；已经有了就换掉。</summary>
        public void Set<T>(Entity entity, in T value) where T : unmanaged
        {
            var pool = PoolOf<T>();
            int slot = SlotOf(entity);
            masks[slot] |= pool.Bit;
            pool.Data[slot] = value;
        }

        public void Remove<T>(Entity entity) where T : unmanaged => masks[SlotOf(entity)] &= ~PoolOf<T>().Bit;

        /// <summary>把所有实体和组件算进校验码。</summary>
        public void AddTo(ref Checksum checksum)
        {
            checksum.Add(lastId);
            checksum.Add(alive.Count);
            for (int i = 0; i < alive.Count; i++)
            {
                int slot = slots[alive[i]];
                ulong mask = masks[slot];
                checksum.Add(alive[i]);
                checksum.Add(mask);
                for (int p = 0; p < pools.Length; p++)
                    if ((mask & pools[p].Bit) != 0) pools[p].AddTo(ref checksum, slot);
            }
        }

        int SlotOf(Entity entity)
        {
            if (!IsAlive(entity)) throw new InvalidOperationException("实体 " + entity + " 不存在或已经离场。");
            return slots[entity.Id];
        }

        Pool<T> PoolOf<T>() where T : unmanaged
        {
            int id = TypeId<T>.Value;
            if (id < poolByType.Length && poolByType[id] is Pool<T> pool) return pool;
            throw new InvalidOperationException("组件没有登记：" + typeof(T).Name);
        }
    }
}
