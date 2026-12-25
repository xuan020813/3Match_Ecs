using System.Collections.Generic;
using System.Linq;

namespace Match3.LevelEditor
{
    /// <summary>给格子做的标记，不占层。一格可以有好几种，画的时候照这个先后往下排。</summary>
    enum CellMark { Exit, Birth, Water, Entrance }

    static class CellMarks
    {
        public static readonly IReadOnlyList<CellMark> All = new[] { CellMark.Exit, CellMark.Birth, CellMark.Water, CellMark.Entrance };
        /// <summary>整格换底色、写上字的。补充口只在上边画一条，差不多每一列都有，换底色就太花了。</summary>
        public static readonly IReadOnlyList<CellMark> Tinted = All.Where(mark => mark != CellMark.Entrance).ToArray();

        public static string NameOf(CellMark mark) => mark == CellMark.Exit ? "出口" : mark == CellMark.Birth ? "出生格" : mark == CellMark.Water ? "有水" : "补充口";
        /// <summary>写在格子上的字，放得下两个。</summary>
        public static string TagOf(CellMark mark) => NameOf(mark).Substring(0, 2);
    }
}
