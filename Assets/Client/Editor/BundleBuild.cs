using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace Match3.Client.Editor
{
    /// <summary>把 Assets/HotUpdate 打成资源包。收集哪些、怎么分包，在 AssetBundleCollectorSetting 里配。</summary>
    public static class BundleBuild
    {
        /// <summary>要传到资源服务器的文件都在这里，目录结构和服务器上的一样。旧版本的文件不清，正在用旧版本的人还要下载。</summary>
        public static string Upload => AssetBundleBuilderHelper.GetDefaultBuildOutputRoot() + "/Upload";

        [MenuItem("Match3/打资源包（出安装包前）")]
        static void ForInstaller() => Run(intoInstaller: true);

        [MenuItem("Match3/打资源包（只更新服务器）")]
        static void ForServer() => Run(intoInstaller: false);

        /// <param name="intoInstaller">同时换掉随安装包的那一份（StreamingAssets）。</param>
        /// <returns>资源版本号。</returns>
        public static string Run(bool intoInstaller)
        {
            AssetDatabase.SaveAssets();
            var target = EditorUserBuildSettings.activeBuildTarget;
            string version = DateTime.Now.ToString("yyyyMMddHHmmss");
            var result = new ScriptableBuildPipeline().Run(new ScriptableBuildParameters
            {
                BuildOutputRoot = AssetBundleBuilderHelper.GetDefaultBuildOutputRoot(),
                BuildinFileRoot = AssetBundleBuilderHelper.GetStreamingAssetsRoot(),
                BuildPipeline = nameof(EBuildPipeline.ScriptableBuildPipeline),
                BuildBundleType = (int)EBuildBundleType.AssetBundle,
                BuildTarget = target,
                PackageName = GameAssets.PackageName,
                PackageVersion = version,
                VerifyBuildingResult = true,
                FileNameStyle = EFileNameStyle.HashName,
                BuildinFileCopyOption = intoInstaller ? EBuildinFileCopyOption.ClearAndCopyAll : EBuildinFileCopyOption.None,
                BuildinFileCopyParams = "",
                CompressOption = ECompressOption.LZ4,
                StripUnityVersion = true,
                BuiltinShadersBundleName = DefaultPackRule.CreateShadersPackRuleResult()
                    .GetBundleName(GameAssets.PackageName, AssetBundleCollectorSettingData.Setting.UniqueBundleName),
                // 脚本单独一个包。不分出来的话，有的棋子资产会找不到自己是哪个脚本，从资源包里载入不了。
                MonoScriptsBundleName = DefaultPackRule.CreateMonosPackRuleResult()
                    .GetBundleName(GameAssets.PackageName, AssetBundleCollectorSettingData.Setting.UniqueBundleName),
            }, enableLog: true);
            if (!result.Success) throw new InvalidOperationException("打资源包失败：" + result.ErrorInfo);

            string upload = Upload + "/" + target + "/" + GameAssets.PackageName;
            Directory.CreateDirectory(upload);
            foreach (string pattern in new[] { "*.bundle", "*.bytes", "*.hash", "*.version" })
                foreach (string file in Directory.GetFiles(result.OutputPackageDirectory, pattern))
                    File.Copy(file, upload + "/" + Path.GetFileName(file), overwrite: true);
            if (intoInstaller) AssetDatabase.Refresh();
            Debug.Log("资源包打好了，版本 " + version + "。要传到服务器的文件在 " + Upload);
            return version;
        }
    }
}
