using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BytePop.EditorTools
{
    // Command-line builds: Unity.exe -batchmode -quit -projectPath . -buildTarget Android
    //   -executeMethod BytePop.EditorTools.BytePopBatchBuild.Android [-outputPath Builds/Android/BytePop.apk]
    //
    // Google Play upload build (signed Android App Bundle):
    //   -executeMethod BytePop.EditorTools.BytePopBatchBuild.AndroidRelease -versionCode 1 [-packageName <application ID>]
    //   -development makes a development build, which the AGS SDK needs to log every request. Never upload it.
    //   -packageName builds for another Play app. The project keeps its own application ID.
    //   Reads the upload keystore from environment variables, never from the repo:
    //   BYTEPOP_KEYSTORE (path), BYTEPOP_KEYSTORE_PASS, BYTEPOP_KEY_ALIAS, BYTEPOP_KEY_PASS.
    public static class BytePopBatchBuild
    {
        public static void Android() => Run(BuildTarget.Android, BuildTargetGroup.Android, "Builds/Android/BytePop.apk");
        public static void IOS() => Run(BuildTarget.iOS, BuildTargetGroup.iOS, "Builds/iOS");

        public static void AndroidRelease()
        {
            string keystore = RequireEnv("BYTEPOP_KEYSTORE");
            // Google Play refuses a version code it has seen before, so never fall back to the one in ProjectSettings.
            if (!int.TryParse(Arg("-versionCode"), out int newVersionCode) || newVersionCode < 1)
                throw new Exception("-versionCode <number> is required for a Google Play build");
            string packageName = Arg("-packageName");
            int versionCode = PlayerSettings.Android.bundleVersionCode;
            string applicationId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            bool bundle = EditorUserBuildSettings.buildAppBundle;
            bool custom = PlayerSettings.Android.useCustomKeystore;
            string keystoreName = PlayerSettings.Android.keystoreName, aliasName = PlayerSettings.Android.keyaliasName;
            try
            {
                PlayerSettings.Android.bundleVersionCode = newVersionCode;
                if (packageName != null) PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, packageName);
                EditorUserBuildSettings.buildAppBundle = true;
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keystore;
                PlayerSettings.Android.keystorePass = RequireEnv("BYTEPOP_KEYSTORE_PASS");
                PlayerSettings.Android.keyaliasName = RequireEnv("BYTEPOP_KEY_ALIAS");
                PlayerSettings.Android.keyaliasPass = RequireEnv("BYTEPOP_KEY_PASS");
                Debug.Log($"[BytePopBatchBuild] Android release, package={PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)}, versionCode={PlayerSettings.Android.bundleVersionCode}");
                Run(BuildTarget.Android, BuildTargetGroup.Android, "Builds/Android/BytePop.aab");
            }
            finally
            {
                // Put back the project's own version, ID and signing settings; passwords are never kept.
                PlayerSettings.Android.bundleVersionCode = versionCode;
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, applicationId);
                PlayerSettings.Android.useCustomKeystore = custom;
                PlayerSettings.Android.keystoreName = keystoreName;
                PlayerSettings.Android.keyaliasName = aliasName;
                PlayerSettings.Android.keystorePass = "";
                PlayerSettings.Android.keyaliasPass = "";
                EditorUserBuildSettings.buildAppBundle = bundle;
            }
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static bool HasArg(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        static string RequireEnv(string name)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrEmpty(value)) throw new Exception($"Environment variable {name} is not set");
            return value;
        }

        static void Run(BuildTarget target, BuildTargetGroup group, string defaultOutput)
        {
            var output = Arg("-outputPath") ?? defaultOutput;
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) throw new Exception("No enabled scenes in EditorBuildSettings");
            if (EditorUserBuildSettings.activeBuildTarget != target)
                EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, locationPathName = output, target = target, options = HasArg("-development") ? BuildOptions.Development : BuildOptions.None
            });
            var s = report.summary;
            Debug.Log($"[BytePopBatchBuild] {target} result={s.result} errors={s.totalErrors} size={s.totalSize} time={s.totalTime} output={output}");
            // Throwing also ends batch mode with exit code 1, and lets AndroidRelease put the project settings back.
            if (s.result != BuildResult.Succeeded) throw new Exception($"{target} build failed: {s.result}");
        }
    }
}
