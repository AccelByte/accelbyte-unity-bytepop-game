using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
namespace BytePop.Editor
{
    /// <summary>Independent of game/SDK assemblies so dependency errors do not disable recovery.</summary>
    [InitializeOnLoad]
    public static class NativeProviderPackageRecovery
    {
        const string AttemptKey="BytePop.NativeProviders.PackageResolveAttempt";
        static readonly string[] Providers={"com.accelbyte.unitysdkgoogle","com.accelbyte.unitysdkapple","com.lupidan.apple-signin-unity"};
        static double nextCheck;
        static NativeProviderPackageRecovery(){EditorApplication.update+=Check;}
        public static string[] MissingPackages(string manifest,string[] registered)
        {
            return Providers.Where(name=>Regex.IsMatch(manifest,"\\\""+Regex.Escape(name)+"\\\"\\s*:")&&!registered.Contains(name)).ToArray();
        }
        static void Check()
        {
            if(EditorApplication.timeSinceStartup<nextCheck||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
            nextCheck=EditorApplication.timeSinceStartup+3;
            string path=Path.GetFullPath("Packages/manifest.json");if(!File.Exists(path))return;
            string manifest;
            try{manifest=File.ReadAllText(path);}catch(IOException){return;}
            var missing=MissingPackages(manifest,UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Select(p=>p.name).ToArray());
            if(missing.Length==0){SessionState.EraseString(AttemptKey);return;}
            string signature=Hash128.Compute(manifest).ToString()+":"+string.Join(",",missing);
            if(SessionState.GetString(AttemptKey,"")==signature)return;
            SessionState.SetString(AttemptKey,signature);
            Debug.Log("Byte Pop: resolving unregistered native-provider dependencies: "+string.Join(", ",missing));
            try{Client.Resolve();}
            catch(Exception){Debug.LogWarning("Byte Pop could not request package resolution. Use Byte Pop > Repair native-provider packages, or resolve packages in Package Manager.");}
        }
        [MenuItem("Byte Pop/Repair native-provider packages")]
        public static void Repair()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode){Debug.LogWarning("Stop Play mode before repairing package dependencies.");return;}
            SessionState.EraseString(AttemptKey);nextCheck=EditorApplication.timeSinceStartup+3;
            Client.Resolve();
            Debug.Log("Byte Pop: package resolution requested. If it fails, check Package Manager's connection/authentication errors.");
        }
    }
}

