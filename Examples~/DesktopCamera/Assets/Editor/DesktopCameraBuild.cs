//
//  DesktopCameraBuild.cs
//  XmaxSDK
//
//  Author: 翁跃庭 (Yueting Weng)
//  GitHub: https://github.com/XingMai/XmaxSDK-Unity
//  Copyright (c) 2026 XMAX.AI PTE. LTD.
//

using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Xmax.Examples
{

    /// <summary>Builds the standalone desktop camera example from a minimal scene.</summary>
    internal static class DesktopCameraBuild
    {

        /// <summary>The native macOS bundle containing versioned frameworks.</summary>
        private const string MacWrapper = "AgoraRtcWrapperUnity.bundle";

        /// <summary>Builds an Apple Silicon macOS application.</summary>
        [MenuItem("Xmax/Build Desktop Camera/macOS Apple Silicon")]
        public static void Mac()
        {
#if UNITY_STANDALONE_OSX
            UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
            Build(
                BuildTarget.StandaloneOSX,
                "Builds/XmaxDesktopCamera.app",
                MacWrapper
            );
#else
            throw new BuildFailedException("Switch the active Unity build target to macOS.");
#endif
        }

        /// <summary>Builds a Windows x64 executable.</summary>
        [MenuItem("Xmax/Build Desktop Camera/Windows x64")]
        public static void Windows()
        {
#if UNITY_STANDALONE_WIN
            UnityEditor.WindowsStandalone.UserBuildSettings.architecture = OSArchitecture.x64;
            Build(
                BuildTarget.StandaloneWindows64,
                "Builds/Windows/XmaxDesktopCamera.exe",
                "AgoraRtcWrapper.dll"
            );
#else
            throw new BuildFailedException("Switch the active Unity build target to Windows.");
#endif
        }

        /// <summary>Creates a scene that contains camera controls and builds it with the native plug-in.</summary>
        private static void Build(
            BuildTarget target,
            string output,
            string nativeWrapper
        )
        {
            var wrapper = PluginImporter.GetImporters(target).FirstOrDefault(
                importer => importer.isNativePlugin && Path.GetFileName(importer.assetPath) == nativeWrapper
            );
            if (wrapper == null)
                throw new BuildFailedException($"Install {nativeWrapper} for {target} before building.");

            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single
            );
            var background = new GameObject("Background").AddComponent<Camera>();
            background.clearFlags = CameraClearFlags.SolidColor;
            background.backgroundColor = new Color(
                0.05f,
                0.05f,
                0.05f
            );
            background.cullingMask = 0;
            new GameObject("Desktop Camera").AddComponent<DesktopCameraDemo>();

            const string scenePath = "Assets/DesktopCamera.unity";
            if (!EditorSceneManager.SaveScene(
                scene,
                scenePath
            ))
                throw new BuildFailedException("Unable to save the desktop camera sample scene.");

            PlayerSettings.companyName = "Xmax";
            PlayerSettings.productName = "Xmax Desktop Camera";
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.runInBackground = true;
            PlayerSettings.iOS.cameraUsageDescription = "Use your camera as the video input for Xmax realtime generation.";
            PlayerSettings.SetApplicationIdentifier(
                NamedBuildTarget.Standalone,
                "ai.xmax.examples.desktopcamera"
            );
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var signMac = target == BuildTarget.StandaloneOSX && Application.platform == RuntimePlatform.OSXEditor;
            if (signMac)
            {
                // Unity's signer writes framework aliases in parallel during an incremental build.
                var previous = MacPlugInPath(output);
                if (Directory.Exists(previous))
                    FileUtil.DeleteFileOrDirectory(previous);
            }

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { scenePath },
                locationPathName = output,
                target = target,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Build failed: {report.summary.result} ({report.summary.totalErrors} errors).");

            if (signMac)
                SignMacExample(
                    wrapper.assetPath,
                    report.summary.outputPath
                );
        }

        /// <summary>Resolves the installed Agora plug-in inside a macOS example application.</summary>
        private static string MacPlugInPath(
            string appPath
        ) => Path.Combine(
            Path.GetFullPath(appPath),
            "Contents",
            "PlugIns",
            MacWrapper
        );

        /// <summary>Restores the framework symlinks flattened by Unity and signs the local example.</summary>
        private static void SignMacExample(
            string source,
            string appPath
        )
        {
            var app = Path.GetFullPath(appPath);
            var plugIn = MacPlugInPath(app);
            if (!Directory.Exists(plugIn) || !Directory.Exists(source))
                throw new BuildFailedException("The macOS build must contain the Agora RTC plug-in.");

            var stagedPlugIn = plugIn + ".staged";
            if (Directory.Exists(stagedPlugIn))
                FileUtil.DeleteFileOrDirectory(stagedPlugIn);
            RunMacTool(
                "/usr/bin/ditto",
                Quote(Path.GetFullPath(source)) + " " + Quote(stagedPlugIn)
            );
            FileUtil.DeleteFileOrDirectory(plugIn);
            Directory.Move(
                stagedPlugIn,
                plugIn
            );
            RunMacTool(
                "/usr/bin/codesign",
                "--force --deep --sign - " + Quote(app)
            );
            RunMacTool(
                "/usr/bin/codesign",
                "--verify --deep --strict " + Quote(app)
            );
        }

        /// <summary>Runs a macOS build tool and reports its diagnostic output if it fails.</summary>
        private static void RunMacTool(
            string command,
            string arguments
        )
        {
            using var process = Process.Start(new ProcessStartInfo(
                command,
                arguments
            )
            {
                UseShellExecute = false,
                RedirectStandardError = true
            });
            if (process == null)
                throw new BuildFailedException($"Unable to start {command}.");

            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new BuildFailedException($"{command} failed: {error.Trim()}");
        }

        /// <summary>Escapes a path passed to a macOS build tool without a shell.</summary>
        private static string Quote(
            string path
        )
        {
            return "\"" + path.Replace(
                "\\",
                "\\\\"
            ).Replace(
                "\"",
                "\\\""
            ) + "\"";
        }
    }
}
