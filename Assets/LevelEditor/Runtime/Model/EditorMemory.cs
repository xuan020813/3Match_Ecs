using System;
using System.IO;
using UnityEngine;

namespace Match3.LevelEditor
{
    /// <summary>编辑器自己要记住的：上次打开哪一关、「选择文件…」上次开在哪个文件夹、「常用」里有哪些、没存的草稿。放在 Library 里，只在这台电脑上。</summary>
    [Serializable]
    sealed class EditorMemory
    {
        /// <summary>测试的时候换个地方，免得动到正在做的关卡。</summary>
        internal static string Folder = "Library/Match3LevelEditor";

        public string Last = "";
        public string PickedFrom = "";
        public Favorites Favorites = new Favorites();

        public static string DraftPath => Folder + "/draft.json";
        static string FilePath => Folder + "/memory.json";

        public static EditorMemory Load()
        {
            try { return File.Exists(FilePath) ? JsonUtility.FromJson<EditorMemory>(File.ReadAllText(FilePath)) ?? new EditorMemory() : new EditorMemory(); }
            catch (ArgumentException) { return new EditorMemory(); }   // 文件坏了，从头记
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonUtility.ToJson(this));
        }
    }
}
