using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Match3.Client;
using Match3.Content;
using Match3.Ecs;
using Match3.Game;
using UnityEditor;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>检查出来的一条。</summary>
    sealed class Issue
    {
        /// <summary>不解决就不能保存。</summary>
        public bool Stops;
        public string Text;
        /// <summary>说的是哪几格，没有就是空的。</summary>
        public IReadOnlyList<Vector2Int> Cells = Array.Empty<Vector2Int>();
    }

    /// <summary>
    /// 内容文件夹：棋子和棋盘规则只读，关卡能读能写。直接读写硬盘上的文件，和游戏、后端用的是同一份。关卡的文件名就是编号。
    /// </summary>
    sealed class LevelFiles
    {
        /// <summary>工程里放内容文件的地方。</summary>
        public const string UsualRoot = GameAssets.Root + "Content";
        const string Levels = "levels/";

        readonly string root;
        readonly Dictionary<string, string> common = new Dictionary<string, string>();   // 每一关都要用的：规则、全部棋子和道具

        /// <summary>棋子或规则有问题就抛 <see cref="ContentException"/>，里面列全了。</summary>
        public LevelFiles(string root = UsualRoot)
        {
            this.root = root;
            common.Add(ContentPack.Rules, File.ReadAllText(root + "/" + ContentPack.Rules + ".json"));
            foreach (var path in Directory.GetFiles(root + "/pieces", "*.json")) common.Add("pieces/" + Path.GetFileNameWithoutExtension(path), File.ReadAllText(path));
            if (Directory.Exists(root + "/boosters")) foreach (var path in Directory.GetFiles(root + "/boosters", "*.json")) common.Add("boosters/" + Path.GetFileNameWithoutExtension(path), File.ReadAllText(path));
            var pack = new ContentPack(common);
            Pieces = pack.PieceDefs;
            Rules = pack.BoardRules;
        }

        public IReadOnlyList<PieceDef> Pieces { get; }
        public int IndexOf(PieceDef piece) => Pieces.TakeWhile(one => one != piece).Count();
        public BoardRules Rules { get; }

        public string PathOf(string id) => root + "/" + Levels + id + ".json";

        public List<string> Ids()
            => !Directory.Exists(root + "/" + Levels) ? new List<string>()
                : Directory.GetFiles(root + "/" + Levels, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(id => id, Comparer<string>.Create(EditorUtility.NaturalCompare)).ToList();

        /// <summary>这个文件是工程里的哪一关；在别处的就是 null。</summary>
        public string IdAt(string path)
        {
            string id = Path.GetFileNameWithoutExtension(path);
            return string.Equals(Path.GetFullPath(path), Path.GetFullPath(PathOf(id)), StringComparison.OrdinalIgnoreCase) ? id : null;
        }

        /// <summary>合不合编号的写法，不管有没有人用。</summary>
        public static bool IsId(string id) => Regex.IsMatch(id, "^[A-Za-z0-9][A-Za-z0-9_-]*$");

        /// <summary>这个编号为什么不能给新的关卡；能用就是 null。</summary>
        public string ProblemWithId(string id)
            => !IsId(id) ? "编号只能用英文字母、数字、下划线和减号"
                : File.Exists(PathOf(id)) ? "已经有编号是 " + id + " 的关卡" : null;

        /// <summary>硬盘上现在的内容，没有这个文件就是 null。</summary>
        public string TextOf(string id) => File.Exists(PathOf(id)) ? File.ReadAllText(PathOf(id)).Replace("\r\n", "\n") : null;

        /// <summary>关卡的名字，文件坏了就是空的。</summary>
        public string NameOf(string id) => LevelFile.Read(TextOf(id), id, Pieces, new List<string>())?.Name ?? "";

        public void Write(string id, string text)
        {
            Directory.CreateDirectory(root + "/" + Levels);
            File.WriteAllText(PathOf(id), text);
            if (root == UsualRoot) AssetDatabase.ImportAsset(PathOf(id));   // 马上有 .meta，游戏里也马上读得到新的
        }

        /// <summary>和游戏里读到的完全一样的配置，版本也一样，所以试玩存下来的录像后端认得。</summary>
        public GameConfig ConfigOf(string id, string text) => new ContentPack(common.Append(new KeyValuePair<string, string>(Levels + id, text))).Level(id);

        // ---- 目标 ----

        /// <summary>
        /// 这条目标为什么不行，行就是 null。由读关卡的来说：写成只有一格的一关，看它说这条「目标」哪里不对。盘面上够不够、出口标了没有，不在这里管。
        /// </summary>
        public string WhyNot(Goal goal, LevelDraft draft)
        {
            const string About = "关卡 的「目标」第 1 个：";
            var now = draft.ToDef();
            var level = new LevelDef { Width = 1, Height = 1, Moves = 1, Colors = now.Colors, Exists = new[] { true }, Spawns = now.Spawns, Tables = now.Tables, Goals = new[] { goal } };
            var problems = new List<string>();
            LevelFile.Read(LevelFile.Write(level, Pieces), "关卡", Pieces, problems);
            return problems.Where(problem => problem.StartsWith(About, StringComparison.Ordinal)).Select(problem => problem.Substring(About.Length)).FirstOrDefault();
        }

        /// <summary>这种棋子能怎么计。</summary>
        public List<(CountKind Kind, string Name)> CountKindsOf(int piece, LevelDraft draft)
            => Labels.Of(typeof(CountKind), (int)CountKind.Watered).Select(label => (Kind: (CountKind)label.Value, label.Name))
                .Where(kind => WhyNot(new Goal(piece, kind.Kind, 1), draft) == null).ToList();

        /// <summary>改过的一条里，不合适的都换掉：没有的颜色去掉，计不了的换成第一种能计的，不能写「全部」就写 <paramref name="count"/>。</summary>
        public Goal Fit(Goal goal, LevelDraft draft, int count)
        {
            if (goal.OfCells) return Goal.AllWatered;
            Pieces[goal.Piece].Components.TryGet(out PieceColor color);
            var colors = goal.Colors & color.Options;
            var kinds = CountKindsOf(goal.Piece, draft);
            var kind = kinds.Any(one => one.Kind == goal.Kind) ? goal.Kind : kinds[0].Kind;
            var all = new Goal(goal.Piece, kind, Goal.All, colors);
            return goal.IsAll && WhyNot(all, draft) == null ? all : new Goal(goal.Piece, kind, goal.IsAll ? count : goal.Count, colors);
        }

        // ---- 检查 ----

        /// <summary>写成文件再读一遍，和游戏里读到的一样；读得了就真的开一局，看停不停得下来。</summary>
        /// <param name="text">写进文件的内容。</param>
        public List<Issue> Check(LevelDraft draft, string text)
        {
            var problems = new List<string>();
            var read = LevelFile.Read(text, "关卡", Pieces, problems);
            // 还没有写要求的组，读关卡时只说得出是「组」里的第几个，换成看得出是哪几颗的。
            var unwritten = draft.Groups.Where(group => group.Collects.Count == 0).Select(group => new Issue { Stops = true, Text = group.Group + " 组还没有写要收集什么，在「全局配置」最下面写", Cells = draft.CellsIn(group.Group) }).ToList();
            if (unwritten.Count > 0) problems.RemoveAll(problem => problem.EndsWith("「收集」至少要写一条", StringComparison.Ordinal));
            if (problems.Count + unwritten.Count > 0) return problems.Select(problem => new Issue { Stops = true, Text = problem, Cells = CellsIn(problem) }).Concat(unwritten).ToList();

            var found = new List<Issue>();
            var config = new GameConfig(Pieces, Rules, read);
            try
            {
                // 两边都先照同样的先后放指定的棋子，所以同一颗的编号一样。
                Board laid = Sandbox.Lay(config).Board, played = new BoardRunner().NewGame(config, 1).Board;
                var moved = draft.Pieces.Where(one => On(laid, one) != On(played, one)).Select(one => one.At).ToList();
                if (moved.Count > 0) found.Add(new Issue { Text = "有 " + moved.Count + " 个指定的棋子一开局就不在原位了：可能已经连成线，或者下面是空格，会先掉下去。", Cells = moved });
            }
            catch (InvalidOperationException e)
            {
                found.Add(new Issue { Stops = true, Text = e.Message });
            }
            if (draft.Spawns.Count == 0) found.Add(new Issue { Text = "没有「补充」：消掉的地方会一直空着。" });
            else if (draft.Entrances?.Count == 0) found.Add(new Issue { Text = "一个补充口都没有了：消掉的地方会一直空着。" });
            return found;

            static Entity On(Board board, Placed one) => board.At(one.Piece.Layer, board.Cell(one.At.x, one.At.y));
        }

        /// <summary>读关卡时报的问题里写着「第几行第几格」。</summary>
        static Vector2Int[] CellsIn(string problem)
            => Regex.Matches(problem, @"第 (\d+) 行第 (\d+) 格").Cast<Match>().Select(match => new Vector2Int(int.Parse(match.Groups[2].Value) - 1, int.Parse(match.Groups[1].Value) - 1)).ToArray();
    }
}
