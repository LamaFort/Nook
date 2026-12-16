// SPEC: M7. Собирает PC VR с комнатой как стартовой сценой.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine.Rendering;

namespace Nook.Editor
{
    public static class NookWindowsBuild
    {
        [MenuItem("Nook/Build/Windows PC VR")]
        public static void Build()
        {
            const BuildTarget target = BuildTarget.StandaloneWindows64;
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                throw new InvalidOperationException("Нужен модуль Windows Build Support (Mono) для Unity 6000.3.17f1.");

            var previous = PlayerSettings.GetGraphicsAPIs(target);
            bool automatic = PlayerSettings.GetUseDefaultGraphicsAPIs(target);
            try
            {
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.Direct3D11 });
                const string path = "Builds/Nook-PCVR/Nook.exe";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var report = BuildPipeline.BuildPlayer(new[] { NookRoomBuilder.ScenePath }, path, target,
                    BuildOptions.StrictMode);
                if (report.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException($"Сборка Nook завершилась с результатом {report.summary.result}.");
            }
            finally
            {
                PlayerSettings.SetGraphicsAPIs(target, previous);
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, automatic);
            }
        }
    }
}
