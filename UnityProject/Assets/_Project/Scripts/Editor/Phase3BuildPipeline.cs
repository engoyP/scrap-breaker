using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScrapBreaker
{
    public static class Phase3BuildPipeline
    {
        const string Phase3ScenePath = Phase3SceneBuilder.ScenePath;
        const string IconAssetPath = "Assets/_Project/Art/Textures/AppIcon_ScrapBreaker.png";
        const string AppVersion = "1.1.0";

        [MenuItem("Scrap Breaker/Build Windows Game (.exe)")]
        public static void BuildWindowsStandalone()
        {
            BuildInternal(createZip: false);
        }

        [MenuItem("Scrap Breaker/Package Shareable App (.zip)")]
        public static void PackageShareableZip()
        {
            BuildInternal(createZip: true);
        }

        static void BuildInternal(bool createZip)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("Scrap Breaker", "请先停止 Play 模式再打包独立应用。", "确定");
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("Scrap Breaker", "Unity 正在编译最新脚本，请等右下角转圈结束后再点击打包。", "确定");
                return;
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string repoRoot = Directory.GetParent(projectRoot).FullName;
            string editorDll = Path.Combine(projectRoot, "Library", "ScriptAssemblies", "Assembly-CSharp-Editor.dll");
            string runtimeDll = Path.Combine(projectRoot, "Library", "ScriptAssemblies", "Assembly-CSharp.dll");
            if (!Application.isBatchMode && File.Exists(editorDll))
            {
                bool Stale(string dll, string relativePath)
                {
                    var source = Path.Combine(projectRoot, "Assets", "_Project", "Scripts", relativePath);
                    return !File.Exists(dll) || !File.Exists(source) ||
                        File.GetLastWriteTimeUtc(source) > File.GetLastWriteTimeUtc(dll).AddSeconds(2);
                }
                if (Stale(editorDll, "Editor/Phase3SceneBuilder.cs") || Stale(editorDll, "Editor/Phase3Validation.cs") ||
                    Stale(runtimeDll, "Phase3/Core/Phase3WorldCatalog.cs") || Stale(runtimeDll, "Phase3/Runtime/Phase3RuntimeBootstrap.cs"))
                {
                    AssetDatabase.Refresh();
                    EditorUtility.DisplayDialog("检测到最新代码", "已触发 Unity 编译最新脚本，请等右下角转圈消失后再点击一次打包，以确保打包的是最新版本！", "好的");
                    return;
                }
            }

            // Rebuild latest Phase 3 world so the shipped app always matches the latest layout & shaders.
            if (!Phase3SceneBuilder.TryBuildPhase3World()) return;
            string sceneFullPath = Path.Combine(projectRoot, Phase3ScenePath);
            if (!File.Exists(sceneFullPath))
                throw new FileNotFoundException("Missing Phase 3 scene: " + sceneFullPath);

            // Reject stale scenes or broken prefab slots before replacing an existing player build.
            Phase3Validation.Validate();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Phase3ScenePath, true) };

            PlayerSettings.companyName = "ScrapBreakerStudio";
            PlayerSettings.productName = "Scrap Breaker";
            PlayerSettings.bundleVersion = AppVersion;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.runInBackground = true;
            ApplyAppIcon();

            string outDir = Path.Combine(repoRoot, "Build", "ScrapBreaker");
            if (Directory.Exists(outDir))
            {
                try
                {
                    Directory.Delete(outDir, true);
                }
                catch (IOException)
                {
                    if (Application.isBatchMode) throw;
                    EditorUtility.DisplayDialog("打包受阻", "请先关闭正在运行的 ScrapBreaker.exe（或占用 Build/ScrapBreaker 文件夹的程序），然后再重新打包。", "确定");
                    return;
                }
                catch (UnauthorizedAccessException)
                {
                    if (Application.isBatchMode) throw;
                    EditorUtility.DisplayDialog("打包受阻", "请先关闭正在运行的 ScrapBreaker.exe（或占用 Build/ScrapBreaker 文件夹的程序），然后再重新打包。", "确定");
                    return;
                }
            }
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, "ScrapBreaker.exe");

            var options = new BuildPlayerOptions
            {
                scenes = new[] { Phase3ScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException("Windows 打包失败: " + report.summary.result +
                    " (errors=" + report.summary.totalErrors + ")");
            }

            StripDoNotShipFolders(outDir);
            WritePlayGuide(outDir);

            if (!createZip)
            {
                Debug.Log($"Scrap Breaker Windows 正式版打包成功：{exePath} ({report.summary.totalSize / (1024f * 1024f):F1} MB)");
                if (!Application.isBatchMode)
                {
                    EditorUtility.RevealInFinder(exePath);
                    EditorUtility.DisplayDialog("打包完成", "已生成独立游戏：\n" + exePath + "\n\n双击 ScrapBreaker.exe 即可全屏正式游玩！", "太棒了");
                }
                return;
            }

            string releaseDir = Path.Combine(repoRoot, "Release");
            Directory.CreateDirectory(releaseDir);
            string zipPath = Path.Combine(releaseDir, "ScrapBreaker-Win64-v" + AppVersion + ".zip");
            if (File.Exists(zipPath)) File.Delete(zipPath);
            ZipFile.CreateFromDirectory(outDir, zipPath, System.IO.Compression.CompressionLevel.Optimal, includeBaseDirectory: true);

            long zipBytes = new FileInfo(zipPath).Length;
            Debug.Log($"Scrap Breaker 分享压缩包已生成：{zipPath} ({zipBytes / (1024f * 1024f):F1} MB)");
            if (!Application.isBatchMode)
            {
                EditorUtility.RevealInFinder(zipPath);
                EditorUtility.DisplayDialog(
                    "分享包制作完成",
                    $"已生成可直接发给朋友的压缩包：\n{zipPath}\n体积：{zipBytes / (1024f * 1024f):F1} MB\n\n朋友解压后双击 ScrapBreaker.exe 即可开始游玩！",
                    "太棒了");
            }
        }

        static void ApplyAppIcon()
        {
            if (AssetImporter.GetAtPath(IconAssetPath) == null)
                AssetDatabase.ImportAsset(IconAssetPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(IconAssetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.isReadable = true;
                importer.mipmapEnabled = false;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconAssetPath);
            if (icon != null)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
                int[] sizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Application);
                if (sizes != null && sizes.Length > 0)
                {
                    var icons = new Texture2D[sizes.Length];
                    for (int i = 0; i < icons.Length; i++) icons[i] = icon;
                    PlayerSettings.SetIcons(NamedBuildTarget.Standalone, icons, IconKind.Application);
                }
            }
        }

        static void StripDoNotShipFolders(string buildDir)
        {
            foreach (var dir in Directory.GetDirectories(buildDir))
            {
                string name = Path.GetFileName(dir);
                if (name.IndexOf("DoNotShip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("DontShip", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Directory.Delete(dir, true);
                }
            }
        }

        static void WritePlayGuide(string buildDir)
        {
            string guide =
                "=============================================\r\n" +
                "  SCRAP BREAKER / 废墟拆解者  v" + AppVersion + "\r\n" +
                "=============================================\r\n\r\n" +
                "【如何开始】\r\n" +
                "1. 请先将整个压缩包完整解压到任意文件夹（不要在压缩包内直接双击）。\r\n" +
                "2. 双击 ScrapBreaker.exe 启动游戏。\r\n" +
                "3. 若 Windows 弹出 SmartScreen 提示，点「更多信息 -> 仍要运行」即可。\r\n\r\n" +
                "【核心玩法】\r\n" +
                "- 走出回收站，左键拆解废墟零件，靠近自动磁吸装包。\r\n" +
                "- 背包满后走回绿色回收站自动换钱，按 F 打开回收终端升级工具、背包、无人机与载具。\r\n" +
                "- 依次推进 T1~T5 废墟区域，买齐 Lv.8 量子射线后前往中心 T6 泰坦广场击破 4 组护盾并解构终极核心！\r\n\r\n" +
                "【常用按键】\r\n" +
                "- WASD / Shift / Space : 移动 / 冲刺 / 跳跃\r\n" +
                "- 鼠标左键 / 右键      : 主拆解 / 副技能（蓄力、激光、轨道轰击等）\r\n" +
                "- 1~8 或滚轮           : 切换工具\r\n" +
                "- Q / G                : 切换 / 部署道具（C4、液氮、强酸、黑洞）\r\n" +
                "- V                    : 45m X 光扫描稀土\r\n" +
                "- F                    : 打开回收站商店终端\r\n" +
                "- E / Shift+E / C / R  : 载具上下车 / 背包装车 / 机甲压缩 / 召回归位\r\n" +
                "- F5                   : 手动保存进度\r\n" +
                "- F3                   : 开关右上角帧率 / 性能监视浮标\r\n" +
                "- Esc                  : 暂停菜单（主音量、震动顿帧、高/均衡/流畅画质、返回主菜单、保存并退出）\r\n" +
                "- Alt + Enter          : 切换全屏 / 窗口模式\r\n\r\n" +
                "【存档路径】\r\n" +
                "%USERPROFILE%\\AppData\\LocalLow\\ScrapBreakerStudio\\Scrap Breaker\\phase3_world.json\r\n";
            File.WriteAllText(Path.Combine(buildDir, "开始前必读.txt"), guide, System.Text.Encoding.UTF8);
        }
    }
}
