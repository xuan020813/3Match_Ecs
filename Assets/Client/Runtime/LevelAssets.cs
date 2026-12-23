using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Match3.Authoring;
using Match3.Content;
using Match3.Game;
using UnityEngine;

namespace Match3.Client
{
    /// <summary>玩一关要用的东西：读好的内容，和每种棋子的预制体。</summary>
    public sealed class LevelAssets
    {
        const string ContentTag = "content", ContentFolder = "Content/";
        /// <summary>没有选预制体的棋子用它，只有边框和名字。</summary>
        public const string Fallback = "Art/Pieces/Common/Fallback/Fallback.prefab";

        LevelAssets(GameConfig config, IReadOnlyList<PieceView> views) { Config = config; Views = views; }

        public GameConfig Config { get; }
        /// <summary>和 <see cref="GameConfig.Pieces"/> 一一对应。</summary>
        public IReadOnlyList<PieceView> Views { get; }

        public static async Task<LevelAssets> LoadAsync(GameAssets assets, string level)
        {
            // 规则和全部棋子都要读，关卡只读要玩的这一关。后端读的是同一批文件。
            var files = new Dictionary<string, string>();
            foreach (var path in assets.Tagged(ContentTag))
            {
                string name = Path.ChangeExtension(path.Substring(ContentFolder.Length), null);
                if (name.StartsWith("levels/", StringComparison.Ordinal) && name != "levels/" + level) continue;
                files.Add(name, (await assets.LoadAsync<TextAsset>(path)).text);
            }
            var config = new ContentPack(files).Level(level);
            return new LevelAssets(config, await Task.WhenAll(config.Pieces.Select(piece => LoadView(assets, piece.Id))));
        }

        static async Task<PieceView> LoadView(GameAssets assets, string id)
        {
            var piece = await assets.LoadAsync<PieceAsset>("Pieces/" + id + ".asset");
            var prefab = piece.Prefab != null ? piece.Prefab : await assets.LoadAsync<GameObject>(Fallback);
            if (prefab.TryGetComponent(out PieceView view)) return view;
            throw new InvalidOperationException("棋子 " + id + " 的预制体 " + prefab.name + " 上没有 PieceView。");
        }
    }
}
