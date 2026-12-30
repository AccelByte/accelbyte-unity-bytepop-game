using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
namespace BytePop.Editor
{
    /// <summary>
    /// Toggles the iOS scripting define that makes IosAppleSignInPostprocess add the
    /// "Sign in with Apple" capability to the exported Xcode project. Keep it on for builds signed with the paid
    /// Apple Developer team; turn it off only to sign test builds with a free (Personal Team) account.
    /// Not wrapped in UNITY_IOS, so it also works on machines without iOS Build Support.
    /// </summary>
    public static class AppleSignInCapability
    {
        public const string Define="BYTEPOP_APPLE_SIGNIN_CAPABILITY";
        const string Menu="Byte Pop/iOS: Sign in with Apple capability";

        public static bool Enabled=>Defines().Contains(Define);

        [MenuItem(Menu)]
        static void Toggle()
        {
            var defines=Defines().ToList();
            if(!defines.Remove(Define))defines.Add(Define);
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.iOS,string.Join(";",defines));
            AssetDatabase.SaveAssets();
            Debug.Log($"[AppleSignInCapability] {Define} is now {(Enabled?"ON":"OFF")} for iOS.");
        }

        [MenuItem(Menu,true)]
        static bool ToggleValidate(){UnityEditor.Menu.SetChecked(Menu,Enabled);return true;}

        static string[] Defines()=>PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.iOS)
            .Split(';').Select(d=>d.Trim()).Where(d=>d.Length>0).ToArray();
    }
}
