using System.Collections.Generic;

namespace Match3.LevelEditor
{
    /// <summary>给格子做的标记，不占层。一格可以有好几种，画的时候照这个先后往下排。</summary>
    enum CellMark { Exit, Birth, Water }

    static class CellMarks
    {
        public static readonly IReadOnlyList<CellMark> All = new[] { CellMark.Exit, CellMark.Birth, CellMark.Water };

        public static string NameOf(CellMark mark) => mark == CellMark.Exit ? "出口" : mark == CellMark.Birth ? "出生格" : "有水";
        /// <summary>写在格子上的字，放得下两个。</summary>
        public static string TagOf(CellMark mark) => NameOf(mark).Substring(0, 2);
    }
}
