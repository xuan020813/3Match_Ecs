namespace Match3.Ecs
{
    /// <summary>
    /// 校验码。只由依次放进来的数决定，在任何运行环境下都一样，所以不用 GetHashCode。它用来发现不一致，不防伪造。
    /// </summary>
    public struct Checksum
    {
        ulong state;

        public void Add(ulong value)
        {
            unchecked
            {
                state = (state ^ value) * 0x9E3779B97F4A7C15UL + 0xD1B54A32D192ED03UL;
                state ^= state >> 32;
            }
        }

        public void Add(int value) => Add(unchecked((ulong)(uint)value));

        public void Add(string text)
        {
            Add(text.Length);
            foreach (char c in text) Add(c);
        }

        public ulong Value => state;

        /// <summary>给人看和存文件用的写法：16 位十六进制。</summary>
        public static string Format(ulong value) => value.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
    }
}
