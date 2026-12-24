using System;
using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>每种颜色各几次，0 就是没有这种。用一个「哪几种」颜色的参数限制能写哪些。</summary>
    [Serializable]
    public struct ColorCounts : IOpeningValue
    {
        public int Red, Yellow, Green, Blue, Purple, Pink;

        /// <param name="color">只能是一种。</param>
        public int this[Colors color]
        {
            readonly get
            {
                switch (color)
                {
                    case Colors.Red: return Red;
                    case Colors.Yellow: return Yellow;
                    case Colors.Green: return Green;
                    case Colors.Blue: return Blue;
                    case Colors.Purple: return Purple;
                    case Colors.Pink: return Pink;
                    default: throw new ArgumentOutOfRangeException(nameof(color));
                }
            }
            set
            {
                switch (color)
                {
                    case Colors.Red: Red = value; break;
                    case Colors.Yellow: Yellow = value; break;
                    case Colors.Green: Green = value; break;
                    case Colors.Blue: Blue = value; break;
                    case Colors.Purple: Purple = value; break;
                    case Colors.Pink: Pink = value; break;
                    default: throw new ArgumentOutOfRangeException(nameof(color));
                }
            }
        }

        /// <summary>还有次数的是哪几种。</summary>
        public readonly Colors Left
        {
            get
            {
                var left = Colors.None;
                for (var color = Colors.Red; color <= Colors.Pink; color = (Colors)((int)color << 1)) if (this[color] > 0) left |= color;
                return left;
            }
        }

        /// <summary>一共几次。</summary>
        public readonly long Total => (long)Red + Yellow + Green + Blue + Purple + Pink;

        readonly Type IOpeningValue.LimitType => typeof(Colors);
        readonly bool IOpeningValue.Fits(object limit) => Left != Colors.None && (limit == null || (Left & ~(Colors)limit) == 0);
    }
}
