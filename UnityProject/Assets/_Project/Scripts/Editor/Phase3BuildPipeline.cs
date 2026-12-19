using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScrapBreaker
{
    public static class Phase3BuildPipeline
    {
        const string Phase3ScenePath = "Assets/_Project/Scenes/Phase3_World.unity";

        [MenuItem("Scrap Breaker/Build Windows Game (.exe)")]
        public static void BuildWindowsStandalone()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Scrap Breaker", "请先停止 Play 模式再打包独立游戏。", "确定");
                return;
            }

            // Always rebuild the latest 1,537-part PBR Phase 3 world first so the .exe includes the newest layout & visuals.
            Phase3SceneBuilder.BuildPhase3World();
            if (!File.Exists(Phase3ScenePath))
                throw new FileNotFoundException("Missing Phase 3 scene: " + Phase3ScenePath);

            // Place Phase3_World.unity at index 0 so the .exe boots straight into the 260m world.
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Phase3ScenePath, true) };

            PlayerSettings.companyName = "ScrapBreakerStudio";
            PlayerSettings.productName = "Scrap Breaker";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string repoRoot = Directory.GetParent(projectRoot).FullName;
            string outDir = Path.Combine(repoRoot, "Build", "ScrapBreaker");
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

            Debug.Log($"Scrap Breaker Windows 正式版打包成功！输出路径：{exePath} ({report.summary.totalSize / (1024f * 1024f):F1} MB)");
            EditorUtility.RevealInFinder(exePath);
            EditorUtility.DisplayDialog("打包完成", "已生成独立游戏：\n" + exePath + "\n\n双击 ScrapBreaker.exe 即可全屏正式游玩！", "太棒了");
        }
    }
}
