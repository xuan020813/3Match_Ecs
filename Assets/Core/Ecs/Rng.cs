using System;

namespace Match3.Ecs
{
    /// <summary>
    /// 随机数（SplitMix64）。全部状态就是一个数，跟着局面一起存、一起算校验码；同样的种子在任何环境下抽出同样的结果。
    /// </summary>
    public struct Rng
    {
        ulong state;

        public Rng(ulong seed) { state = seed; }

        public ulong State => state;

        public uint Next()
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong z = state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return (uint)((z ^ (z >> 31)) >> 32);
            }
        }

        /// <summary>0 到 <paramref name="count"/> − 1 里等可能地取一个。</summary>
        public int Range(int count)
        {
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
            uint n = (uint)count;
            uint skip = unchecked(0u - n) % n;   // 丢掉会造成偏差的那一小段
            while (true)
            {
                ulong product = (ulong)Next() * n;
                if (unchecked((uint)product) >= skip) return (int)(product >> 32);
            }
        }

        /// <summary>从 <paramref name="bits"/> 里是 1 的那几位里，等可能地取一位；一位也没有就是 0。可以多选的枚举用它来抽一种。</summary>
        public int PickBit(int bits)
        {
            int count = 0;
            for (int rest = bits; rest != 0; rest &= rest - 1) count++;
            if (count == 0) return 0;
            for (int skip = Range(count); skip > 0; skip--) bits &= bits - 1;
            return bits & -bits;
        }
    }
}
