using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace BytePop.Editor
{
    public static class BytePopProjectBuilder
    {
        public const string AppPath="Assets/BytePop/Prefabs/App/AppRoot.prefab";
        public const string ScenePath="Assets/BytePop/Scenes/BytePop.unity";
        [MenuItem("Byte Pop/Assemble scene from prefabs")]
        public static void Build()
        {
            if(EditorApplication.isPlaying)throw new System.InvalidOperationException("Stop Play mode first.");
            var app=AssetDatabase.LoadAssetAtPath<GameObject>(AppPath);
            if(!app)throw new System.InvalidOperationException("AppRoot prefab is missing.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            PrefabUtility.InstantiatePrefab(app);
            var camera=new GameObject("Main Camera",typeof(Camera));camera.tag="MainCamera";
            camera.GetComponent<Camera>().clearFlags=CameraClearFlags.SolidColor;
            camera.GetComponent<Camera>().backgroundColor=new Color(.72f,.94f,1);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(),ScenePath);
            Debug.Log("Scene assembled from existing prefabs. Component designs were preserved.");
        }
        [MenuItem("Byte Pop/Reset component styles to theme (destructive)")]
        public static void ResetStyles()
        {
            if(!EditorUtility.DisplayDialog("Reset component styles?","This overwrites font and common rounded style settings in component prefabs using BytePopTheme defaults.","Reset styles","Cancel"))return;
            var theme=AssetDatabase.LoadAssetAtPath<BytePopTheme>("Assets/BytePop/UI/BytePopTheme.asset");
            foreach(var guid in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/BytePop/Prefabs/Controls","Assets/BytePop/Prefabs/Containers"}))
            {
                var path=AssetDatabase.GUIDToAssetPath(guid);var root=PrefabUtility.LoadPrefabContents(path);
                try
                {
                    foreach(var label in root.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                        label.font = label.font == theme.displayFont || label.fontStyle == FontStyle.Bold
                            ? theme.displayFont : theme.font;
                    foreach(var rounded in root.GetComponentsInChildren<RoundedImageView>(true))
                    {
                        var image=rounded.GetComponent<UnityEngine.UI.Image>();if(!image.sprite)continue;
                        switch(image.sprite.name)
                        {case "panel":rounded.radius=theme.panelRadius;break;case "modal":rounded.radius=theme.modalRadius;break;case "primary":case "destructive":rounded.radius=theme.buttonRadius;break;}
                        rounded.Apply();
                    }
                    PrefabUtility.SaveAsPrefabAsset(root,path);
                }
                finally{PrefabUtility.UnloadPrefabContents(root);}
            }
        }
    }
}
