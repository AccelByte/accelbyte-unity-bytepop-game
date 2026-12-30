#if UNITY_IOS
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace BytePop.Editor
{
    // Links AuthenticationServices.framework (needed by com.lupidan.apple-signin-unity) into exported
    // Xcode projects. The "Sign in with Apple" entitlement is only added when the scripting define
    // BYTEPOP_APPLE_SIGNIN_CAPABILITY is set, because free (Personal Team) Apple accounts can't sign
    // apps that carry it. Enable it with Byte Pop > iOS: Sign in with Apple capability (AppleSignInCapability).
    static class IosAppleSignInPostprocess
    {
        [PostProcessBuild(100)]
        static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS) return;

            var projectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);

            // Weak-linked so the app still launches on iOS < 13.
            project.AddFrameworkToProject(project.GetUnityFrameworkTargetGuid(), "AuthenticationServices.framework", true);
            project.WriteToFile(projectPath);

#if BYTEPOP_APPLE_SIGNIN_CAPABILITY
            var manager = new ProjectCapabilityManager(projectPath, "Unity-iPhone/Unity-iPhone.entitlements", null, project.GetUnityMainTargetGuid());
            AppleAuth.Editor.ProjectCapabilityManagerExtension.AddSignInWithAppleWithCompatibility(manager);
            manager.WriteToFile();
#endif
        }
    }
}
#endif
