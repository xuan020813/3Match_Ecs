using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Ecs;
using Match3.Game;

namespace Match3.Content
{
    /// <summary>
    /// 一整套内容：棋盘规则 <c>rules</c>、棋子 <c>pieces/*</c>、道具 <c>boosters/*</c>、关卡 <c>levels/*</c>。读的时候全部检查一遍，有问题就一次列全。
    /// </summary>
    public sealed class ContentPack
    {
        /// <summary>棋盘规则的文件名。</summary>
        public const string Rules = "rules";
        const string Pieces = "pieces/", Boosters = "boosters/", Levels = "levels/";

        readonly Dictionary<string, GameConfig> configs = new Dictionary<string, GameConfig>();

        /// <param name="files">文件名（不带扩展名）和内容，先后无所谓。</param>
        public ContentPack(IEnumerable<KeyValuePair<string, string>> files)
        {
            // 按名字排好，棋子的编号就和文件系统给出的先后无关。
            var sorted = files.Select(f => (Name: f.Key, Text: Clean(f.Value))).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
            var errors = new List<string>();

            var pieces = new List<PieceDef>();
            var pieceFiles = sorted.Where(f => f.Name.StartsWith(Pieces, StringComparison.Ordinal)).ToList();
            var ids = pieceFiles.Select(f => f.Name.Substring(Pieces.Length)).ToList();
            if (ids.Count > PieceSet.Most) throw new ContentException(new[] { Pieces + "：棋子有 " + ids.Count + " 种，最多 " + PieceSet.Most + " 种" });
            for (int i = 0; i < ids.Count; i++)
            {
                var reader = Reader.Open(pieceFiles[i].Text, pieceFiles[i].Name, errors);
                if (reader != null) pieces.Add(PieceReader.Read(reader, ids[i], ids));
            }
            if (pieces.Count == ids.Count)
                foreach (var piece in pieces) PieceReader.CheckReferences(piece, pieces, message => errors.Add(Pieces + piece.Id + "：" + message));
            if (errors.Count > 0) throw new ContentException(errors);   // 棋子没读全，规则和关卡的问题就不准
            var rules = ReadRules(sorted, pieces, errors);
            var boosters = new List<BoosterDef>();
            foreach (var (name, text) in sorted.Where(f => f.Name.StartsWith(Boosters, StringComparison.Ordinal)))
            {
                var reader = Reader.Open(text, name, errors);
                if (reader != null) boosters.Add(BoosterFile.Read(reader, name.Substring(Boosters.Length), pieces));
            }

            foreach (var (name, text) in sorted.Where(f => f.Name.StartsWith(Levels, StringComparison.Ordinal)))
            {
                var reader = Reader.Open(text, name, errors);
                if (reader == null) continue;
                string id = name.Substring(Levels.Length);
                configs[id] = new GameConfig(pieces, rules, LevelReader.Read(reader, id, pieces), VersionOf(sorted, name), boosters);
            }
            if (errors.Count > 0) throw new ContentException(errors);
            PieceDefs = pieces;
            BoardRules = rules;
            BoosterDefs = boosters;
        }

        public IReadOnlyList<PieceDef> PieceDefs { get; }
        public BoardRules BoardRules { get; }
        /// <summary>每一关都能用，照编号排。</summary>
        public IReadOnlyList<BoosterDef> BoosterDefs { get; }
        public IEnumerable<string> LevelIds => configs.Keys;
        public bool TryGetLevel(string id, out GameConfig config) => configs.TryGetValue(id, out config);
        public GameConfig Level(string id) => configs.TryGetValue(id, out var config) ? config : throw new KeyNotFoundException("没有关卡 " + id);

        static BoardRules ReadRules(List<(string Name, string Text)> files, IReadOnlyList<PieceDef> pieces, List<string> errors)
        {
            int at = files.FindIndex(f => f.Name == Rules);
            if (at < 0) errors.Add("缺少文件 " + Rules);
            var reader = at < 0 ? null : Reader.Open(files[at].Text, Rules, errors);
            return reader == null ? null : RulesReader.Read(reader, pieces);
        }

        /// <summary>这一关用到的内容的版本：规则、全部棋子和道具，和这一关自己。别的关卡改了不影响它。</summary>
        static string VersionOf(List<(string Name, string Text)> files, string level)
        {
            var checksum = new Checksum();
            foreach (var (name, text) in files)
            {
                if (name != Rules && name != level && !name.StartsWith(Pieces, StringComparison.Ordinal) && !name.StartsWith(Boosters, StringComparison.Ordinal)) continue;
                checksum.Add(name);
                checksum.Add(text);
            }
            return Checksum.Format(checksum.Value);
        }

        /// <summary>去掉文件头标记，统一换行，免得同一份内容在不同机器上算出不同的版本。</summary>
        static string Clean(string text) => text.TrimStart('\uFEFF').Replace("\r\n", "\n");
    }
}
