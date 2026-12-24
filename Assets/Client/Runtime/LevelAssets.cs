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
    /// <summary>玩一关要用的东西：读好的内容，每种棋子和棋盘底面的预制体。</summary>
    public sealed class LevelAssets
    {
        const string ContentTag = "content", ContentFolder = "Content/", PieceTag = "piece";
        /// <summary>没有预制体的棋子用它，也就是什么都没有配的底板，只有边框和名字。</summary>
        public const string Fallback = "Art/Pieces/Common/Fallback/Fallback.prefab";
        /// <summary>草地、出口、出生格的图。</summary>
        public const string GroundPlace = "Art/Pieces/Common/Ground/Ground.prefab";

        LevelAssets(GameConfig config, IReadOnlyList<PieceView> views, BoardGround ground) { Config = config; Views = views; Ground = ground; }

        public GameConfig Config { get; }
        /// <summary>和 <see cref="GameConfig.Pieces"/> 一一对应。</summary>
        public IReadOnlyList<PieceView> Views { get; }
        public BoardGround Ground { get; }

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
            return new LevelAssets(config, await LoadViewsAsync(assets, config.Pieces), await LoadGroundAsync(assets));
        }

        public static async Task<BoardGround> LoadGroundAsync(GameAssets assets) => (await assets.LoadAsync<GameObject>(GroundPlace)).GetComponent<BoardGround>();

        /// <summary>每种棋子的预制体，和 <paramref name="pieces"/> 一一对应。</summary>
        public static async Task<IReadOnlyList<PieceView>> LoadViewsAsync(GameAssets assets, IReadOnlyList<PieceDef> pieces)
        {
            var places = new Dictionary<string, string>();   // 棋子资产按目录放，只有文件名是编号
            foreach (var path in assets.Tagged(PieceTag)) places[Path.GetFileNameWithoutExtension(path)] = path;
            return await Task.WhenAll(pieces.Select(piece => LoadView(assets, piece.Id, places)));
        }

        static async Task<PieceView> LoadView(GameAssets assets, string id, IReadOnlyDictionary<string, string> places)
        {
            if (!places.TryGetValue(id, out string place)) throw new InvalidOperationException("找不到棋子 " + id + " 的资产。");
            var piece = await assets.LoadAsync<PieceAsset>(place);
            var prefab = piece.Prefab != null ? piece.Prefab : await assets.LoadAsync<GameObject>(Fallback);
            if (prefab.TryGetComponent(out PieceView view)) return view;
            throw new InvalidOperationException("棋子 " + id + " 的预制体 " + prefab.name + " 上没有 PieceView。");
        }
    }
}
