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
        const string ContentTag = "content", ContentFolder = "Content/", PieceTag = "piece", BoosterTag = "booster";
        /// <summary>没有预制体的、没有载入的棋子用它，也就是什么都没有配的底板，只有边框和名字。</summary>
        public const string Fallback = "Art/Pieces/Common/Fallback/Fallback.prefab";
        /// <summary>草地、出口、出生格的图。</summary>
        public const string GroundPlace = "Art/Pieces/Common/Ground/Ground.prefab";

        LevelAssets(GameConfig config, IReadOnlyList<PieceView> views, BoardGround ground) { Config = config; Views = views; Ground = ground; }

        public GameConfig Config { get; }
        /// <summary>和 <see cref="GameConfig.Pieces"/> 一一对应。这一关不会出现的没有载入，放的是底板。</summary>
        public IReadOnlyList<PieceView> Views { get; }
        public BoardGround Ground { get; }

        /// <param name="streak">这一局送哪些连胜奖励，写棋子的编号，见 <see cref="GameConfig.WithGifts"/>。要在载入时就给：图是照这一局会有哪些棋子载入的。</param>
        /// <param name="preBoosts">带进来哪些备战道具，同上。</param>
        public static async Task<LevelAssets> LoadAsync(GameAssets assets, string level, IEnumerable<string> streak = null, IEnumerable<string> preBoosts = null)
        {
            // 规则和全部棋子都要读，关卡只读要玩的这一关。后端读的是同一批文件。一起读：一个一个等的话，一帧只读得到一个。
            var paths = assets.Tagged(ContentTag).ToDictionary(path => Path.ChangeExtension(path.Substring(ContentFolder.Length), null));
            var names = paths.Keys.Where(name => !name.StartsWith("levels/", StringComparison.Ordinal) || name == "levels/" + level).ToList();
            var texts = await Task.WhenAll(names.Select(name => assets.LoadAsync<TextAsset>(paths[name])));
            var config = new ContentPack(names.Zip(texts, (name, file) => new KeyValuePair<string, string>(name, file.text))).Level(level).WithGifts(streak, preBoosts);
            var views = LoadViewsAsync(assets, config.Pieces, PiecesInPlay.Of(config, anyKey: true));
            var ground = LoadGroundAsync(assets);
            return new LevelAssets(config, await views, await ground);
        }

        public static async Task<BoardGround> LoadGroundAsync(GameAssets assets) => (await assets.LoadAsync<GameObject>(GroundPlace)).GetComponent<BoardGround>();

        /// <summary>全部道具，照道具栏里的先后。</summary>
        public static async Task<IReadOnlyList<BoosterAsset>> LoadBoostersAsync(GameAssets assets)
            => BoosterAsset.Sorted(await Task.WhenAll(assets.Tagged(BoosterTag).Select(path => assets.LoadAsync<BoosterAsset>(path)))).ToList();

        /// <summary>每种棋子的预制体，和 <paramref name="pieces"/> 一一对应。</summary>
        /// <param name="used">只载入这几种，别的放底板：图很占内存。不给就是全部。</param>
        public static async Task<IReadOnlyList<PieceView>> LoadViewsAsync(GameAssets assets, IReadOnlyList<PieceDef> pieces, ICollection<int> used = null)
        {
            var places = new Dictionary<string, string>();   // 棋子资产按目录放，只有文件名是编号
            foreach (var path in assets.Tagged(PieceTag)) places[Path.GetFileNameWithoutExtension(path)] = path;
            return await Task.WhenAll(pieces.Select((piece, i) => used == null || used.Contains(i) ? LoadView(assets, piece.Id, places) : LoadFallback(assets)));
        }

        static async Task<PieceView> LoadView(GameAssets assets, string id, IReadOnlyDictionary<string, string> places)
        {
            if (!places.TryGetValue(id, out string place)) throw new InvalidOperationException("找不到棋子 " + id + " 的资产。");
            var piece = await assets.LoadAsync<PieceAsset>(place);
            if (piece.Prefab == null) return await LoadFallback(assets);
            if (piece.Prefab.TryGetComponent(out PieceView view)) return view;
            throw new InvalidOperationException("棋子 " + id + " 的预制体 " + piece.Prefab.name + " 上没有 PieceView。");
        }

        static async Task<PieceView> LoadFallback(GameAssets assets)
        {
            var prefab = await assets.LoadAsync<GameObject>(Fallback);
            if (prefab.TryGetComponent(out PieceView view)) return view;
            throw new InvalidOperationException("底板 " + Fallback + " 上没有 PieceView。");
        }
    }
}
