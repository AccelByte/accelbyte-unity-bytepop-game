using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using BytePop;
public static class VerifyPrefabStructure
{
 public static object Main()
 {
  const string basePath="Assets/BytePop/Prefabs/Controls/ButtonBase.prefab";
  var appPath=BytePop.Editor.BytePopProjectBuilder.AppPath;
  var asset=AssetDatabase.LoadAssetAtPath<GameObject>(appPath);
  if(asset.GetComponentsInChildren<Canvas>(true).Length!=1||asset.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true).Length!=1)throw new Exception("Canvas/EventSystem count");
  var f=asset.GetComponent<ApplicationFlow>();
  foreach(var prefab in new[]{"PrimaryButton","SecondaryButton","DestructiveButton"})
   if(PrefabUtility.GetPrefabAssetType(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BytePop/Prefabs/Controls/"+prefab+".prefab"))!=PrefabAssetType.Variant)throw new Exception("Not a variant: "+prefab);
  var original=File.ReadAllBytes(basePath);
  int before=AssetDatabase.LoadAssetAtPath<GameObject>(basePath).GetComponent<ButtonView>().label.fontSize;
  try
  {
   var root=PrefabUtility.LoadPrefabContents(basePath);root.GetComponent<ButtonView>().label.fontSize=before+1;PrefabUtility.SaveAsPrefabAsset(root,basePath);PrefabUtility.UnloadPrefabContents(root);
   var reloaded=PrefabUtility.LoadPrefabContents(appPath);var flow=reloaded.GetComponent<ApplicationFlow>();
   // The login button is nested in AppRoot; the page templates are the PrimaryButton/DestructiveButton variants MobilePages clones.
   foreach(var action in new[]{flow.login.login,flow.primaryButtonTemplate,flow.logoutButtonTemplate})
    if(action.label.fontSize!=before+1)throw new Exception("Base button did not propagate to "+action.name);
   if(flow.login.login.GetComponent<Image>().sprite.name!="primary"||flow.primaryButtonTemplate.GetComponent<Image>().sprite.name!="primary"||flow.logoutButtonTemplate.GetComponent<Image>().sprite.name!="destructive")throw new Exception("Variant styling lost");
   if(flow.shopItemTemplate==null)throw new Exception("Shop item template missing");
   PrefabUtility.UnloadPrefabContents(reloaded);
  }
  finally{File.WriteAllBytes(basePath,original);AssetDatabase.ImportAsset(basePath,ImportAssetOptions.ForceUpdate);}
  var paths=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/BytePop/Prefabs"}).Select(AssetDatabase.GUIDToAssetPath).ToArray();
  var hashes=paths.Select(p=>File.ReadAllText(p)).ToArray();BytePop.Editor.BytePopProjectBuilder.Build();
  for(int i=0;i<paths.Length;i++)if(hashes[i]!=File.ReadAllText(paths[i]))throw new Exception("Assembly modified component design: "+paths[i]);
  return new {prefabs=paths.Length,nestedBaseButtonPropagation=true,variantStylePreserved=true,assemblyPreservesDesign=true,appGuid=AssetDatabase.AssetPathToGUID(appPath),tileGuid=AssetDatabase.AssetPathToGUID("Assets/BytePop/Prefabs/Gameplay/Tile.prefab")};
 }
}
