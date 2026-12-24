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
        readonly Dictionary<string, string> common = new Dictionary<string, string>();   // 每一关都要用的：规则和全部棋子

        /// <summary>棋子或规则有问题就抛 <see cref="ContentException"/>，里面列全了。</summary>
        public LevelFiles(string root = UsualRoot)
        {
            this.root = root;
            common.Add(ContentPack.Rules, File.ReadAllText(root + "/" + ContentPack.Rules + ".json"));
            foreach (var path in Directory.GetFiles(root + "/pieces", "*.json")) common.Add("pieces/" + Path.GetFileNameWithoutExtension(path), File.ReadAllText(path));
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

        /// <summary>这个编号为什么不能给新的关卡；能用就是 null。</summary>
        public string ProblemWithId(string id)
            => !Regex.IsMatch(id, "^[A-Za-z0-9][A-Za-z0-9_-]*$") ? "编号只能用英文字母、数字、下划线和减号"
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

        /// <summary>写成文件再读一遍，和游戏里读到的一样；读得了就真的开一局，看停不停得下来。</summary>
        /// <param name="text">写进文件的内容。</param>
        public List<Issue> Check(LevelDraft draft, string text)
        {
            var problems = new List<string>();
            var read = LevelFile.Read(text, "关卡", Pieces, problems);
            if (problems.Count > 0) return problems.Select(problem => new Issue { Stops = true, Text = problem, Cells = CellsIn(problem) }).ToList();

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
            return found;

            static Entity On(Board board, Placed one) => board.At(one.Piece.Layer, board.Cell(one.At.x, one.At.y));
        }

        /// <summary>读关卡时报的问题里写着「第几行第几格」。</summary>
        static Vector2Int[] CellsIn(string problem)
            => Regex.Matches(problem, @"第 (\d+) 行第 (\d+) 格").Cast<Match>().Select(match => new Vector2Int(int.Parse(match.Groups[2].Value) - 1, int.Parse(match.Groups[1].Value) - 1)).ToArray();
    }
}
