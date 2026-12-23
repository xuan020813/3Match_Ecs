using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>
    /// 一整套内容：棋盘规则 <c>rules</c>、棋子 <c>pieces/*</c>、关卡 <c>levels/*</c>。读的时候全部检查一遍，有问题就一次列全。
    /// </summary>
    public sealed class ContentPack
    {
        /// <summary>棋盘规则的文件名。</summary>
        public const string Rules = "rules";
        const string Pieces = "pieces/", Levels = "levels/";

        readonly Dictionary<string, GameConfig> configs = new Dictionary<string, GameConfig>();

        /// <param name="files">文件名（不带扩展名）和内容，先后无所谓。</param>
        public ContentPack(IEnumerable<KeyValuePair<string, string>> files)
        {
            // 按名字排好，棋子的编号就和文件系统给出的先后无关。
            var sorted = files.Select(f => (Name: f.Key, Text: Clean(f.Value))).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
            var errors = new List<string>();

            var shapes = ReadShapes(sorted, errors);
            var pieces = new List<PieceDef>();
            foreach (var (name, text) in sorted.Where(f => f.Name.StartsWith(Pieces, StringComparison.Ordinal)))
            {
                var reader = Reader.Open(text, name, errors);
                if (reader != null) pieces.Add(PieceReader.Read(reader, name.Substring(Pieces.Length)));
            }
            if (errors.Count > 0) throw new ContentException(errors);   // 棋子没读全，关卡的问题就不准

            foreach (var (name, text) in sorted.Where(f => f.Name.StartsWith(Levels, StringComparison.Ordinal)))
            {
                var reader = Reader.Open(text, name, errors);
                if (reader == null) continue;
                string id = name.Substring(Levels.Length);
                configs[id] = new GameConfig(pieces, shapes, LevelReader.Read(reader, id, pieces), VersionOf(sorted, name));
            }
            if (errors.Count > 0) throw new ContentException(errors);
            PieceDefs = pieces;
            Shapes = shapes;
        }

        public IReadOnlyList<PieceDef> PieceDefs { get; }
        public IReadOnlyList<MatchShape> Shapes { get; }
        public IEnumerable<string> LevelIds => configs.Keys;
        public bool TryGetLevel(string id, out GameConfig config) => configs.TryGetValue(id, out config);
        public GameConfig Level(string id) => configs.TryGetValue(id, out var config) ? config : throw new KeyNotFoundException("没有关卡 " + id);

        static List<MatchShape> ReadShapes(List<(string Name, string Text)> files, List<string> errors)
        {
            var shapes = new List<MatchShape>();
            int at = files.FindIndex(f => f.Name == Rules);
            if (at < 0) { errors.Add("缺少文件 " + Rules); return shapes; }
            var reader = Reader.Open(files[at].Text, Rules, errors);
            if (reader == null) return shapes;
            foreach (var shape in reader.Children("连线形状"))
            {
                string name = shape.Text("名字");
                var rows = shape.Lines("形状");
                bool rotate = shape.Flag("旋转", true), mirror = shape.Flag("镜像", false);
                shape.Done();
                if (rows == null) continue;
                if (rows.Sum(row => row.Count(c => c == '#')) < 2) shape.Error("「形状」至少要有两个 #");
                else shapes.Add(new MatchShape(name, rows, rotate, mirror));
            }
            reader.Done();
            return shapes;
        }

        /// <summary>这一关用到的内容的版本：规则、全部棋子和这一关自己。别的关卡改了不影响它。</summary>
        static string VersionOf(List<(string Name, string Text)> files, string level)
        {
            var checksum = new Checksum();
            foreach (var (name, text) in files)
            {
                if (name != Rules && name != level && !name.StartsWith(Pieces, StringComparison.Ordinal)) continue;
                checksum.Add(name);
                checksum.Add(text);
            }
            return Checksum.Format(checksum.Value);
        }

        /// <summary>去掉文件头标记，统一换行，免得同一份内容在不同机器上算出不同的版本。</summary>
        static string Clean(string text) => text.TrimStart('\uFEFF').Replace("\r\n", "\n");
    }
}
