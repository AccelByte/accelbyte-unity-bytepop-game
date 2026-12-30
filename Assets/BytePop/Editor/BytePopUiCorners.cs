using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
namespace BytePop.Editor
{
    /// <summary>Keep corner pixels outside the stretchable center of every rounded sprite.</summary>
    public static class BytePopUiCorners
    {
        // Radius and border are source pixels; PPU determines their unscaled UI size.
        public static (float radius, float border, float ppu) Shape(string spriteName)
        {
            switch(spriteName)
            {
                case "round": return (16,16,100);
                case "pill": return (20,20,100);
                case "panel": return (18,21,100);
                case "modal": return (25,29,100);
                case "event": return (18,21,100);
                case "board": return (19,24,100);
                case "boost": case "shuffle": return (15,18,100);
                case "destructive": case "primary": return (13,14,100);
                case "reward": return (14,15,100);
                case "outline": return (17,20,100);
                case "progress-cap": return (8,8,200);
                default: return (0,0,100);
            }
        }
        public static void ConfigureTexture(TextureImporter importer)
        {
            var shape=Shape(System.IO.Path.GetFileNameWithoutExtension(importer.assetPath));
            importer.spritePixelsPerUnit=shape.ppu;
            importer.spriteBorder=Vector4.one*shape.border;
        }
        public static void ConfigureImage(Image image)
        {
            if(!image.sprite)return;
            var shape=Shape(image.sprite.name);
            if(shape.radius==0)return;
            // Invisible hit targets need no rounded texture.
            if(image.color.a==0)
            {
                image.sprite=null;image.type=Image.Type.Simple;return;
            }
            var rounded=image.GetComponent<RoundedImageView>();
            if(rounded)rounded.Apply();
        }

        public static string[] FindIssues(GameObject root)
        {
            var issues=new List<string>();
            foreach(var image in root.GetComponentsInChildren<Image>(true))
            {
                if(!image.sprite||image.color.a==0)continue;
                var shape=Shape(image.sprite.name);
                var size=image.rectTransform.rect.size;
                if(shape.radius==0)
                {
                    // Tile artwork is intentionally scaled as a whole, but must stay square.
                    if(image.sprite.name.StartsWith("tile")&&size.y>0&&Mathf.Abs(size.x/size.y-1)>.01f)
                        issues.Add(image.name+": tile artwork is stretched non-uniformly");
                    continue;
                }
                if(image.type!=Image.Type.Sliced)
                {
                    issues.Add(image.name+": rounded sprite is not sliced");continue;
                }
                var source=image.sprite.border;
                if(source.x<shape.radius||source.y<shape.radius||source.z<shape.radius||source.w<shape.radius)
                    issues.Add(image.name+": slice border cuts through a curved corner");
                if(size.x<=0||size.y<=0)continue;
                var border=source/(image.pixelsPerUnit*image.pixelsPerUnitMultiplier);
                float xScale=Mathf.Min(1,size.x/Mathf.Max(.01f,border.x+border.z));
                float yScale=Mathf.Min(1,size.y/Mathf.Max(.01f,border.y+border.w));
                if(Mathf.Abs(xScale-yScale)>.001f)
                    issues.Add(image.name+": corner borders shrink differently on X and Y");
            }
            return issues.ToArray();
        }
        [MenuItem("Byte Pop/Validate rounded UI")]
        public static void Validate()
        {
            var controller=Object.FindAnyObjectByType<ApplicationFlow>();
            if(!controller){Debug.LogWarning("Open the Byte Pop scene first.");return;}
            var issues=FindIssues(controller.gameObject);
            if(issues.Length==0)Debug.Log("Rounded UI audit passed: all visible rounded sprites preserve their corners.");
            else foreach(var issue in issues)Debug.LogError(issue);
        }
    }
}

