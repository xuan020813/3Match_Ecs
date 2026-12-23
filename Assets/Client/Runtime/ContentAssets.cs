using System.Collections.Generic;
using Match3.Content;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>从 Resources/Content 读内容。后端读的是同一批文件。</summary>
    public static class ContentAssets
    {
        const string Root = "Content/";

        public static ContentPack Load()
        {
            var files = new Dictionary<string, string>();
            Add(files, "rules", Resources.Load<TextAsset>(Root + "rules"));
            foreach (var folder in new[] { "pieces", "levels" })
                foreach (var asset in Resources.LoadAll<TextAsset>(Root + folder))
                    Add(files, folder + "/" + asset.name, asset);
            return new ContentPack(files);
        }

        static void Add(Dictionary<string, string> files, string name, TextAsset asset)
        {
            if (asset != null) files.Add(name, asset.text);
        }
    }
}
