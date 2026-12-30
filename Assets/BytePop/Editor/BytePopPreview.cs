using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
namespace BytePop.Editor
{
    public static class BytePopPreview
    {
        [MenuItem("Byte Pop/Preview/Small phone (320 x 568)")] public static void Small()=>SetSize(320,568);
        [MenuItem("Byte Pop/Preview/Phone (390 x 844)")] public static void Phone()=>SetSize(390,844);
        [MenuItem("Byte Pop/Preview/Tall phone (430 x 932)")] public static void Tall()=>SetSize(430,932);
        public static void SetSize(int width,int height)
        {
            var assembly=typeof(UnityEditor.Editor).Assembly;
            var sizesType=assembly.GetType("UnityEditor.GameViewSizes");
            var singleton=typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
            var sizes=singleton.GetProperty("instance",BindingFlags.Public|BindingFlags.Static|BindingFlags.FlattenHierarchy).GetValue(null);
            var group=sizesType.GetProperty("currentGroup",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).GetValue(sizes);
            var sizeType=assembly.GetType("UnityEditor.GameViewSize");
            var enumType=assembly.GetType("UnityEditor.GameViewSizeType");
            var size=Activator.CreateInstance(sizeType,new object[]{Enum.Parse(enumType,"FixedResolution"),width,height,"Byte Pop "+width+"x"+height});
            group.GetType().GetMethod("AddCustomSize").Invoke(group,new[]{size});
            int index=(int)group.GetType().GetMethod("GetTotalCount").Invoke(group,null)-1;
            var viewType=assembly.GetType("UnityEditor.GameView");
            var view=EditorWindow.GetWindow(viewType);
            viewType.GetProperty("selectedSizeIndex",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(view,index);
            view.Repaint();
        }
    }
}
