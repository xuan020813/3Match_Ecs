using System;
using System.Runtime.InteropServices;

namespace Match3.Ecs
{
    /// <summary>一种组件的全部数据，按位置紧挨着放。</summary>
    abstract class Pool
    {
        protected Pool(ComponentType type) { Type = type; Bit = type.Bit; }
        public readonly ComponentType Type;
        public readonly ulong Bit;
        public abstract void Resize(int capacity);
        public abstract void AddTo(ref Checksum checksum, int slot);
    }

    sealed class Pool<T> : Pool where T : unmanaged
    {
        public T[] Data;
        readonly bool hasData;

        public Pool(ComponentType type, int capacity) : base(type)
        {
            Data = new T[capacity];
            hasData = typeof(T).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                                          | System.Reflection.BindingFlags.NonPublic).Length > 0;
        }

        public override void Resize(int capacity) => Array.Resize(ref Data, capacity);

        public override void AddTo(ref Checksum checksum, int slot)
        {
            if (!hasData) return;
            var ints = MemoryMarshal.Cast<T, int>(new ReadOnlySpan<T>(Data, slot, 1));
            for (int i = 0; i < ints.Length; i++) checksum.Add(ints[i]);
        }
    }
}
