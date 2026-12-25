using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Game;
using static Match3.Game.CountKind;

namespace Match3.Content
{
    /// <summary>关卡目标，和给一组写的收集要求。</summary>
    static class LegacyGoals
    {
        // Legacy 的目标编号，全部的见旧工程的 ObjectiveEnum.cs
        const int HiddenItem = 3, Turtle = 4, Leaves = 5, FirstFruit = 7, LastFruit = 12, Coin = 13, Grass = 20, ConnectionPoint = 39, SnowField = 40, Nail = 56, RollingLog = 57, HamsterBox = 58;

        static readonly Dictionary<int, (string Piece, CountKind Kind)> Known = new Dictionary<int, (string Piece, CountKind Kind)>
        {
            [1] = ("crate", Cleared), [2] = ("colored-crate", Cleared), [Turtle] = ("turtle", Exited), [Leaves] = ("leaves", Cleared), [6] = ("duck-egg", Found),
            [14] = ("vase", Cleared), [15] = ("mushroom-box", HealthLost), [16] = ("breakable-stone", Cleared), [17] = ("bird", Exited), [18] = ("beehive", Struck), [19] = ("acorn", Cleared),
            [21] = ("chess", HealthLost), [22] = ("gem-cutter", Cleared), [23] = ("weapon-rack", Cleared), [24] = ("haystack", Cleared), [25] = ("statue", Cleared), [26] = ("acorn-box", Cleared),
            [27] = ("target", Cleared), [28] = ("armor-suit", Cleared), [29] = ("cactus", Cleared), [30] = ("armored-crab", Cleared), [31] = ("owl-mailbox", Struck), [32] = ("lantern", Cleared),
            [33] = ("red-tile", Cleared), [34] = ("perfume-box", HealthLost), [35] = ("cauldron-claw", Cleared), [36] = ("flower-pot", Cleared), [37] = ("gummy", Cleared), [38] = ("marble", Cleared),
            [ConnectionPoint] = ("monster-book-connection-point", Eaten), [SnowField] = ("snow-field", Cleared), [44] = ("flowerbed", Cleared), [45] = ("ice-sculpture", Cleared), [46] = ("mint-cart", Cleared),
            [47] = ("turtle-nest", Cleared), [48] = ("sea-mine", Cleared), [49] = ("wheat", Eaten), [50] = ("rabbit-hole", Found), [51] = ("chestnut", Cleared), [52] = ("trophy", Cleared), [53] = ("shrub", Found),
            [54] = ("bonsai", Cleared), [55] = ("bat-niche", Struck), [Nail] = ("nail", Cleared), [RollingLog] = ("rolling-log", Cleared), [HamsterBox] = ("hamster-box", Cleared),
            [59] = ("color-changing-gem", HealthLost), [60] = ("hopping-frog", Exited), [61] = ("explosive-barrel-set", Cleared), [62] = ("liquid-explosive-box", HealthLost), [63] = ("candle-box", HealthLost),
        };

        /// <summary>数不出一共有几个的，用文件里写的个数：从出生格补进来的、边打边掉出来的、只计挨了几下的。别的都写「全部」。</summary>
        static readonly HashSet<int> Numbered = new HashSet<int> { Turtle, 17, 18, 31, 35, 37, 50, 55, 60 };

        /// <summary>有这种棋子，Legacy 就会自动加上这个目标，个数它自己数，文件里写了几个都不算。</summary>
        static readonly Dictionary<int, int> Added = new Dictionary<int, int>
        {
            [LegacyCode.Grass] = Grass, [LegacyCode.Flowerbed] = Grass, [LegacyCode.IceSculpture] = SnowField, [LegacyCode.TurtleNest] = Turtle, [LegacyCode.Bonsai] = Leaves,
            [LegacyCode.Nail] = RollingLog, [LegacyCode.HamsterBox] = HamsterBox, [LegacyCode.MonsterBook] = ConnectionPoint,
        };

        public static void Fill(LevelDef level, LegacyFile file, LegacyPieces made, LegacyLost lost)
        {
            // 补充表里的也算，没有补充口用到的表也算。
            var added = file.Pieces.Concat(file.Tables.SelectMany(table => table.Items).Select(item => item.Piece).Where(piece => piece != null))
                .Where(old => Added.ContainsKey(old.Code)).Select(old => Added[old.Code]).Distinct().ToList();
            if (file.Pieces.All(old => old.Code != LegacyCode.RollingLog)) added.Remove(RollingLog);

            var goals = new List<Goal>();
            foreach (var (type, amount) in file.Goals.Where(goal => goal.Amount > 0 || added.Contains(goal.Type)).Concat(added.Select(type => (type, 0))))   // 要 0 个的，Legacy 一开始就算完成
                if (GoalFrom(type, amount, added.Contains(type), level, made, lost) is Goal goal && !goals.Any(other => other.Piece == goal.Piece && other.Kind == goal.Kind && other.Colors == goal.Colors)) goals.Add(goal);
            level.Goals = goals;
            if (goals.Count == 0 && file.Goals.Count > 0) lost.Add("目标", "原来的目标一条都没有带过来，现在这一关没有目标");
            level.Groups = GroupsOf(level, file, made, lost);
        }

        static Goal? GoalFrom(int type, int amount, bool added, LevelDef level, LegacyPieces made, LegacyLost lost)
        {
            if (type == Grass) return Goal.AllWatered;
            if (type >= FirstFruit && type <= LastFruit) return made.Find(LegacyPieces.Fruit) is int fruit && fruit >= 0 ? new Goal(fruit, Cleared, amount, ColorOf(type)) : (Goal?)null;
            if (type == HiddenItem) { lost.Add("隐藏物", "旧工程自己也删掉了隐藏物，目标里的也去掉了"); return null; }
            if (type == Coin) { lost.AddCoin("目标里原来要收集 " + amount + " 个金币，去掉了"); return null; }
            if (!Known.TryGetValue(type, out var known)) { lost.Add("不认得的目标", "原来的编号是 " + type + "，去掉了"); return null; }
            int piece = made.Find(known.Piece);
            if (piece < 0) return null;
            bool drops = level.Tables.SelectMany(table => table.Items).Any(item => item.Piece == piece);   // 一直会掉下来的，也数不出一共有几个
            return new Goal(piece, known.Kind, drops || (Numbered.Contains(type) && !added) ? Math.Max(1, amount) : Goal.All);
        }

        static Colors ColorOf(int type) => LegacyColor.Of(type - FirstFruit + 1);

        /// <summary>先后就是优先级，照文件的来。</summary>
        static List<GroupGoal> GroupsOf(LevelDef level, LegacyFile file, LegacyPieces made, LegacyLost lost)
        {
            var groups = new List<GroupGoal>();
            var here = new HashSet<int>(level.Placements.SelectMany(p => p.Openings).Where(opening => opening.Field.Name == "组号").Select(opening => (int)opening.Value));
            foreach (var want in file.GroupGoals.Where(want => want.Amount > 0).GroupBy(want => made.GroupOf(want.Code, want.Group)))
            {
                if (!here.Contains(want.Key)) { lost.Add("收集要求", "有一组写了要收集什么，棋盘上却没有这一组的棋子，去掉了"); continue; }
                var collects = new List<Collect>();
                foreach (var one in want.GroupBy(one => one.Type))
                {
                    bool fruit = one.Key >= FirstFruit && one.Key <= LastFruit;
                    int piece = fruit ? made.Find(LegacyPieces.Fruit) : one.Key == Nail ? made.Find("nail") : -1;
                    if (piece >= 0) collects.Add(new Collect(piece, one.Sum(line => line.Amount), fruit ? ColorOf(one.Key) : Colors.None));
                    else lost.Add("收集要求", "有一组要收集的东西不认得，编号是 " + one.Key + "，去掉了");
                }
                if (collects.Count > 0) groups.Add(new GroupGoal(want.Key, collects));
            }
            return groups;
        }
    }
}
