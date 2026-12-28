using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Match3.Authoring.Editor
{
    /// <summary>每个道具改过几次、有什么问题。查问题要把内容写出来再读一遍，画一次窗口又要问很多次，所以记着，改过了才重查。</summary>
    static class BoosterEdits
    {
        static readonly Dictionary<BoosterAsset, (int Version, IReadOnlyList<string> Problems)> known = new Dictionary<BoosterAsset, (int, IReadOnlyList<string>)>();

        static BoosterEdits() => EditorApplication.projectChanged += known.Clear;

        /// <summary>它自己和用到的棋子一共改过几次。自己的占高位，换了用哪个棋子时，两边一增一减才不会正好抵消。</summary>
        public static int VersionOf(BoosterAsset booster)
            => EditorUtility.GetDirtyCount(booster) * 1000 + booster.References.Where(one => one.Piece != null).Sum(one => EditorUtility.GetDirtyCount(one.Piece));

        /// <summary>和 <see cref="BoosterExport.Problems(BoosterAsset)"/> 一样，没有问题就是空的。</summary>
        public static IReadOnlyList<string> ProblemsOf(BoosterAsset booster)
        {
            int now = VersionOf(booster);
            if (!known.TryGetValue(booster, out var last) || last.Version != now) known[booster] = last = (now, BoosterExport.Problems(booster));
            return last.Problems;
        }

        public static bool IsUnsaved(BoosterAsset booster) => EditorUtility.IsDirty(booster);
    }
}
