using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Match3.Content;
using Match3.Game;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>打开着的一关：草稿、撤销，和硬盘上的文件有没有差别。</summary>
    sealed class LevelSession
    {
        /// <summary>最多能撤销多少步。</summary>
        public const int MostSteps = 300;

        readonly LevelFiles files;
        readonly List<(string Name, LevelDraft Before)> undo = new List<(string, LevelDraft)>();
        readonly List<(string Name, LevelDraft After)> redo = new List<(string, LevelDraft)>();
        string onDisk;   // 上次读到或写下的文件，没有文件就是 null
        string saved;    // 那时候的草稿写出来是什么

        LevelSession(LevelFiles files, string id, LevelDraft draft)
        {
            this.files = files;
            Id = id;
            Draft = draft;
            Text = saved = LevelFile.Write(draft.ToDef(), files.Pieces);
        }

        /// <summary>还没有起编号的就是空的。</summary>
        public string Id { get; private set; }
        /// <summary>还没有起编号时，「另存为」里先填上的，没有就是空的。工程里可能已经有这个编号，所以它不算数，存的时候再看。</summary>
        public string Suggested { get; private set; } = "";
        public LevelDraft Draft { get; private set; }
        /// <summary>现在的草稿写成文件是什么样。</summary>
        public string Text { get; private set; }
        public bool HasFile => onDisk != null;
        /// <summary>有改动没有存。</summary>
        public bool Dirty => Text != saved;
        /// <summary>下一步会撤销什么，没有就是 null。</summary>
        public string UndoName => undo.Count == 0 ? null : undo[undo.Count - 1].Name;
        public string RedoName => redo.Count == 0 ? null : redo[redo.Count - 1].Name;

        /// <summary>新的一关，还没有文件。</summary>
        public static LevelSession New(LevelFiles files, string id, LevelDraft draft) => new LevelSession(files, id, draft);

        /// <summary>打开一关。文件里有读不出来的地方，就只留读得出来的，原因都写进 <paramref name="problems"/>；整个读不了就返回 null。</summary>
        public static LevelSession Open(LevelFiles files, string id, List<string> problems)
        {
            string text = files.TextOf(id);
            if (text == null) { problems.Add("没有这个文件：" + files.PathOf(id)); return null; }
            var draft = Read(files, text, id, problems);
            if (draft == null) return null;
            var session = new LevelSession(files, id, draft) { onDisk = text };
            if (problems.Count > 0) session.saved = "";   // 和文件已经不一样了
            return session;
        }

        /// <summary>从工程外面拿来的一关，还没有文件，也没有编号。读不出来的写进 <paramref name="problems"/>；整个读不了就返回 null。</summary>
        /// <param name="name">原来的文件名，能当编号就先替「另存为」填上。</param>
        public static LevelSession Import(LevelFiles files, string text, string name, List<string> problems)
        {
            var draft = Read(files, text, name, problems);
            return draft == null ? null : new LevelSession(files, "", draft) { Suggested = LevelFiles.IsId(name) ? name : "", saved = "" };   // 一处没改也算没存，不然退出时不留草稿
        }

        static LevelDraft Read(LevelFiles files, string text, string id, List<string> problems)
        {
            var level = LevelFile.Read(text, id, files.Pieces, problems);
            if (level == null) return null;
            var draft = new LevelDraft(files.Pieces);
            draft.Load(level);
            if (draft.Width > LevelDraft.MostWidth || draft.Height > LevelDraft.MostHeight)
            {
                problems.Add("棋盘比 " + LevelDraft.MostWidth + " × " + LevelDraft.MostHeight + " 大，编辑器放不下");
                return null;
            }
            return draft;
        }

        // ---- 改 ----

        /// <summary>改一次，就是撤销里的一步。改完和原来一样就不算，返回 false。</summary>
        public bool Edit(string name, Action<LevelDraft> change)
        {
            var before = Draft.Clone();
            change(Draft);
            Draft.Tidy();
            string text = LevelFile.Write(Draft.ToDef(), files.Pieces);
            if (text == Text) return false;
            Text = text;
            undo.Add((name, before));
            if (undo.Count > MostSteps) undo.RemoveAt(0);
            redo.Clear();
            return true;
        }

        public bool Undo() => Step(undo, redo);
        public bool Redo() => Step(redo, undo);

        bool Step(List<(string Name, LevelDraft Draft)> from, List<(string Name, LevelDraft Draft)> to)
        {
            if (from.Count == 0) return false;
            var (name, draft) = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            to.Add((name, Draft));
            Draft = draft;
            Text = LevelFile.Write(Draft.ToDef(), files.Pieces);
            return true;
        }

        // ---- 存 ----

        /// <summary>打开以后，文件又被别处改过，现在存会盖掉那些改动。</summary>
        public bool ChangedOutside => files.TextOf(Id) is string now && now != onDisk && now != Text;

        public void Save()
        {
            files.Write(Id, Text);
            onDisk = saved = Text;
        }

        /// <summary>换个编号和名字存成新的一关，原来的文件不动。改名字是撤销里的一步。</summary>
        public void SaveAs(string id, string name)
        {
            Id = id;
            Edit("另存为", draft => draft.Name = name);
            Save();
        }

        // ---- 退出时没存的草稿 ----

        [Serializable]
        sealed class Kept
        {
            public string id, suggested, onDisk, text;
            public bool hasFile;
        }

        /// <summary>有改动没有存就写下来，下次接着改；都存了就把上次写的删掉。</summary>
        public void Keep(string path)
        {
            if (!Dirty) { Forget(path); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(new Kept { id = Id, suggested = Suggested, onDisk = onDisk ?? "", text = Text, hasFile = HasFile }));
        }

        public static void Forget(string path) { if (File.Exists(path)) File.Delete(path); }

        /// <summary>上次没存的草稿，没有就是 null。这期间棋子变了，有的可能读不出来，原因写进 <paramref name="problems"/>。</summary>
        public static LevelSession Restore(LevelFiles files, string path, List<string> problems)
        {
            if (!File.Exists(path)) return null;
            Kept kept = null;
            try { kept = JsonUtility.FromJson<Kept>(File.ReadAllText(path)); }
            catch (ArgumentException) { }
            if (string.IsNullOrEmpty(kept?.text)) { problems.Add("上次没保存的草稿文件坏了，读不出来"); return null; }
            var draft = Read(files, kept.text, "草稿", problems);
            if (draft == null) return null;
            var session = new LevelSession(files, kept.id ?? "", draft) { Suggested = kept.suggested ?? "" };
            if (kept.hasFile) session.onDisk = kept.onDisk;
            // 和文件比，而不是和草稿自己比，不然一恢复就成了「没有改动」。
            string was = files.TextOf(session.Id);
            var disk = was == null ? null : Read(files, was, session.Id, new List<string>());
            session.saved = disk == null ? "" : LevelFile.Write(disk.ToDef(), files.Pieces);
            return session;
        }
    }
}
