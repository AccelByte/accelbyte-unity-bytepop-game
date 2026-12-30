using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
namespace BytePop.Editor
{
    public static class AccountButtonStyles
    {
        const string Root="Assets/BytePop/Prefabs/Controls/";
        [MenuItem("Byte Pop/Apply account button colors")]
        public static void Apply()
        {
            if(EditorApplication.isPlaying)throw new System.InvalidOperationException("Stop Play mode first.");
            var theme=AssetDatabase.LoadAssetAtPath<BytePopTheme>("Assets/BytePop/UI/BytePopTheme.asset");
            ApplyVariant("AccountSecondaryButton",theme.accountSecondary,Color.white,new Color(.57f,.45f,.70f));
            ApplyVariant("ProviderButton",theme.providerButton,theme.ink,new Color(.57f,.63f,.70f));
        }
        static void ApplyVariant(string name,Sprite art,Color text,Color shadow)
        {
            var primary=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"PrimaryButton.prefab");
            string path=Root+name+".prefab";
            bool editing=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var go=editing?PrefabUtility.LoadPrefabContents(path):(GameObject)PrefabUtility.InstantiatePrefab(primary);
            try
            {
                go.name=name;
                var image=go.GetComponent<Image>();image.sprite=art;image.color=Color.white;
                var depth=go.GetComponent<Shadow>();depth.effectColor=shadow;
                go.GetComponent<RoundedImageView>().sourceRadius=art.border.x;
                go.GetComponent<ButtonView>().label.color=text;
                go.GetComponent<LayoutElement>().flexibleWidth=1;
                PrefabUtility.SaveAsPrefabAsset(go,path);
            }
            finally{if(editing)PrefabUtility.UnloadPrefabContents(go);else Object.DestroyImmediate(go);}
        }
    }
}
