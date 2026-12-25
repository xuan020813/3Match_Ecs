using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using YooAsset;
using Object = UnityEngine.Object;

namespace Match3.Client
{
    public enum AssetSource
    {
        [InspectorName("编辑器里直接读，不打包")] Editor,
        [InspectorName("随安装包的资源包")] Packaged,
        [InspectorName("从服务器更新")] Server,
    }

    /// <summary>
    /// 资源的唯一入口。能热更的资源都在 <see cref="Root"/> 下，打成 YooAsset 资源包，不放 Resources。
    /// 位置写相对 <see cref="Root"/> 的路径，带扩展名，例如 <c>Pieces/fruit.asset</c>。
    /// <para>加载过的一直留着，<see cref="Dispose"/> 时一起放掉。同一时间只能开着一份：再开会先把上一份剩下的清干净，一关一关玩下去才不会越占越多。</para>
    /// </summary>
    public sealed class GameAssets : IDisposable
    {
        public const string PackageName = "main";
        public const string Root = "Assets/HotUpdate/";

        readonly ResourcePackage package;
        readonly Dictionary<string, AssetHandle> handles = new Dictionary<string, AssetHandle>();

        GameAssets(ResourcePackage package) { this.package = package; }

        public string Version => package.GetPackageVersion();

        /// <summary>打开资源包。从服务器更新时，先把新版本缺的文件下载完。</summary>
        /// <param name="server">服务器地址，下面按「平台/包名/文件」存放。</param>
        /// <param name="downloading">已下载和总共的字节数。</param>
        public static async Task<GameAssets> OpenAsync(AssetSource source, string server = null, Action<long, long> downloading = null)
        {
#if !UNITY_EDITOR
            if (source == AssetSource.Editor) source = AssetSource.Packaged;
#endif
            if (!YooAssets.Initialized) YooAssets.Initialize();
            var package = YooAssets.TryGetPackage(PackageName) ?? YooAssets.CreatePackage(PackageName);
            if (package.InitializeStatus != EOperationStatus.Succeed) await Finish(package.InitializeAsync(Parameters(source, server)), "打开资源包");
            if (package.PackageValid) await Finish(package.UnloadAllAssetsAsync(), "清掉上一次的资源");
            var version = package.RequestPackageVersionAsync();
            await Finish(version, "查询资源版本");
            await Finish(package.UpdatePackageManifestAsync(version.PackageVersion), "读取资源清单");
            if (source == AssetSource.Server)
            {
                var download = package.CreateResourceDownloader(downloadingMaxNumber: 10, failedTryAgain: 3);
                if (download.TotalDownloadCount > 0)
                {
                    download.DownloadUpdateCallback = now => downloading?.Invoke(now.CurrentDownloadBytes, now.TotalDownloadBytes);
                    download.BeginDownload();
                    await Finish(download, "下载资源");
                }
            }
            return new GameAssets(package);
        }

        public async Task<T> LoadAsync<T>(string path) where T : Object
        {
            if (!handles.TryGetValue(path, out var handle)) handles[path] = handle = package.LoadAssetAsync<T>(Root + path);
            await handle.Task;
            if (handle.Status == EOperationStatus.Succeed && handle.AssetObject is T asset) return asset;
            throw new InvalidOperationException("加载不到 " + path + "：" + handle.LastError);
        }

        /// <summary>标了 <paramref name="tag"/> 的全部资源的位置。标签在 AssetBundleCollectorSetting 里打。</summary>
        public IEnumerable<string> Tagged(string tag) => package.GetAssetInfos(tag).Select(info => info.AssetPath.Substring(Root.Length));

        public void Dispose()
        {
            foreach (var handle in handles.Values) handle.Release();
            handles.Clear();
            package.UnloadUnusedAssetsAsync();   // 放掉只是不再用，图还在内存里。互相引用的包这样卸不掉，要等下次打开时一起清
        }

        static async Task Finish(AsyncOperationBase operation, string what)
        {
            await operation.Task;
            if (operation.Status != EOperationStatus.Succeed) throw new InvalidOperationException(what + "失败：" + operation.Error);
        }

        static InitializeParameters Parameters(AssetSource source, string server)
        {
            switch (source)
            {
#if UNITY_EDITOR
                case AssetSource.Editor:
                    var built = EditorSimulateModeHelper.SimulateBuild(PackageName);
                    return new EditorSimulateModeParameters { EditorFileSystemParameters = FileSystemParameters.CreateDefaultEditorFileSystemParameters(built.PackageRootDirectory) };
#endif
                case AssetSource.Packaged:
                    return new OfflinePlayModeParameters { BuildinFileSystemParameters = FileSystemParameters.CreateDefaultBuildinFileSystemParameters() };
                case AssetSource.Server:
                    if (string.IsNullOrWhiteSpace(server)) throw new InvalidOperationException("没有填资源服务器地址。");
                    return new HostPlayModeParameters
                    {
                        BuildinFileSystemParameters = FileSystemParameters.CreateDefaultBuildinFileSystemParameters(),
                        CacheFileSystemParameters = FileSystemParameters.CreateDefaultCacheFileSystemParameters(new Remote(server.Trim().TrimEnd('/') + "/" + Platform + "/" + PackageName)),
                    };
                default: throw new NotSupportedException(source.ToString());
            }
        }

        /// <summary>和打包时的平台名（BuildTarget）相同。</summary>
        const string Platform =
#if UNITY_ANDROID
            "Android";
#elif UNITY_IOS
            "iOS";
#else
            "StandaloneWindows64";
#endif

        sealed class Remote : IRemoteServices
        {
            readonly string root;
            public Remote(string root) { this.root = root; }
            public string GetRemoteMainURL(string fileName) => root + "/" + fileName;
            public string GetRemoteFallbackURL(string fileName) => root + "/" + fileName;
        }
    }
}
