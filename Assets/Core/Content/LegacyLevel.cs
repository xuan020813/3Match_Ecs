using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using Newtonsoft.Json.Linq;

namespace Match3.Content
{
    /// <summary>转换时没有带过来的一处。</summary>
    public readonly struct LostPart
    {
        public LostPart(string title, string detail) { Title = title; Detail = detail; }
        /// <summary>少了什么，例如「传送门」。</summary>
        public readonly string Title;
        /// <summary>原来是怎样，现在成了怎样，在哪几格。</summary>
        public readonly string Detail;
    }

    /// <summary>
    /// 把 Legacy（旧工程 3match_client）的关卡文件换成我们的。先用 <see cref="LegacyFile"/> 照原样读出来，
    /// 再分成棋盘、补充、目标三份各自换；一颗棋子怎么换都在 <see cref="LegacyPieces"/>。
    /// </summary>
    public static class LegacyLevel
    {
        /// <summary>看着是不是 Legacy 的关卡文件。只看样子，读不读得出来另说。</summary>
        public static bool Is(string text) => LegacyFile.Parse(text, out _) != null;

        /// <summary>换成我们的一关。换过来的可能还不能玩，要写成文件再读一遍才知道，见 <see cref="LevelFile.Read"/>。</summary>
        /// <param name="name">关卡的名字，文件里没有，一般是文件名。</param>
        /// <param name="lost">没有带过来的都写在这里。</param>
        /// <returns>连棋盘都读不出来就是 null，原因也写在 <paramref name="lost"/> 里。</returns>
        public static LevelDef Read(string text, string name, IReadOnlyList<PieceDef> pieces, List<LostPart> lost)
        {
            var losses = new LegacyLost();
            var level = Read(LegacyFile.Parse(text, out string problem), problem, name, pieces, losses);
            lost.AddRange(losses.ToParts());
            return level;
        }

        static LevelDef Read(JObject json, string problem, string name, IReadOnlyList<PieceDef> pieces, LegacyLost lost)
        {
            if (json == null) { lost.Add("读不了", problem); return null; }
            var file = new LegacyFile(json, lost);
            if (file.Exists.Length == 0) { lost.Add("读不了", "棋盘上一格都没有"); return null; }

            var made = new LegacyPieces(file, pieces, lost);
            var level = new LevelDef { Name = name, Width = file.Width, Height = file.Height, Exists = file.Exists, Moves = file.Moves };
            foreach (var (color, share) in file.Gems)
            {
                level.Colors |= color;
                level.ColorShares[color] += share;
            }
            if (file.Gems.Select(one => level.ColorShares[one.Color]).Distinct().Count() < 2) level.ColorShares = default;
            int fruit = made.Find(LegacyPieces.Fruit);
            if (fruit >= 0) level.Spawns = new[] { new SpawnWeight(fruit, 1) };
            new LegacyBoard(file, made, lost).Fill(level);
            LegacyRefill.Fill(level, file, made, lost);
            LegacyGoals.Fill(level, file, made, lost);   // 要看补充表里会掉下来什么，所以在最后
            return level;
        }
    }
}
