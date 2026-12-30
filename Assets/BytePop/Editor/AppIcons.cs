using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
namespace BytePop.Editor
{
    /// <summary>
    /// Assigns the Byte Pop art to each platform's own icon slots. The Default Icon is not enough:
    /// Android API 26+ launchers use the Adaptive icon, and iOS needs opaque icons for every slot.
    /// Re-run after replacing any of the images below.
    /// </summary>
    public static class AppIcons
    {
        const string Folder="Assets/BytePop/Art/AppIcon/";
        const string AndroidLegacy="Assets/BytePop/Art/app-icon.png";
        const string AndroidRound=Folder+"android-round.png";
        // Background holds the original art sized to the visible area; foreground is transparent on purpose.
        const string AndroidAdaptiveBackground=Folder+"android-adaptive-background.png";
        const string AndroidAdaptiveForeground=Folder+"android-adaptive-foreground.png";
        // Opaque (no alpha channel): the App Store rejects icons with alpha. iOS rounds the corners itself.
        const string Ios=Folder+"ios-icon.png";

        [MenuItem("Byte Pop/Apply App Icons (Android + iOS)")]
        public static void ApplyAll(){ApplyAndroid();ApplyIos();AssetDatabase.SaveAssets();}

        public static void ApplyAndroid()
        {
            var legacy=Load(AndroidLegacy);var round=Load(AndroidRound);
            var background=Load(AndroidAdaptiveBackground);var foreground=Load(AndroidAdaptiveForeground);
            // Match kinds by name so this compiles without UnityEditor.Android. Banner (Android TV) stays empty.
            Assign(NamedBuildTarget.Android,"Android",kind=>kind=="Adaptive"?new[]{background,foreground}:
                kind=="Round"?new[]{round}:kind=="Legacy"?new[]{legacy}:null);
        }

        public static void ApplyIos()
        {
            var icon=Load(Ios);
            // Every iOS kind (Application, Spotlight, Settings, Notification, Marketing) uses the same art.
            Assign(NamedBuildTarget.iOS,"iOS",_=>new[]{icon});
        }

        static void Assign(NamedBuildTarget target,string label,Func<string,Texture2D[]> layersFor)
        {
            var kinds=PlayerSettings.GetSupportedIconKinds(target);
            if(kinds==null||kinds.Length==0)
            {
                Debug.LogWarning($"[AppIcons] {label} icons skipped: {label} Build Support is not installed in this Editor. " +
                    "Install the module, or run Byte Pop → Apply App Icons on a machine that has it.");
                return;
            }
            int assigned=0;
            foreach(var kind in kinds)
            {
                var layers=layersFor(kind.ToString());
                if(layers==null)continue;
                var icons=PlayerSettings.GetPlatformIcons(target,kind);
                foreach(var icon in icons)
                {
                    var set=new Texture2D[icon.maxLayerCount];
                    for(int i=0;i<set.Length&&i<layers.Length;i++)set[i]=layers[i];
                    icon.SetTextures(set);
                }
                PlayerSettings.SetPlatformIcons(target,kind,icons);
                assigned+=icons.Length;
            }
            Debug.Log($"[AppIcons] Assigned {assigned} {label} icon sizes. Rebuild to see them on the device.");
        }

        static Texture2D Load(string path)
        {
            PrepareImport(path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path)??throw new InvalidOperationException($"Missing icon texture: {path}");
        }

        // Icons are scaled from the imported texture, so keep it large and uncompressed.
        static void PrepareImport(string path)
        {
            if(!(AssetImporter.GetAtPath(path) is TextureImporter importer))return;
            if(importer.textureCompression==TextureImporterCompression.Uncompressed&&importer.maxTextureSize>=1024&&!importer.mipmapEnabled)return;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.maxTextureSize=Math.Max(importer.maxTextureSize,1024);
            importer.mipmapEnabled=false;
            importer.SaveAndReimport();
        }
    }
}
