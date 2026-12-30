using System;
using System.IO;
using UnityEngine;
namespace BytePop
{
    public sealed class LocalSave
    {
        public string Path { get; }
        public LocalSave(string path = null) =>
            Path = path ?? System.IO.Path.Combine(Application.persistentDataPath, "byte-pop-v1.json");

        public BytePopState Load()
        {
            foreach (string candidate in new[] { Path, Path + ".bak" })
            {
                try
                {
                    if (!File.Exists(candidate)) continue;
                    var state = JsonUtility.FromJson<BytePopState>(File.ReadAllText(candidate));
                    if (BytePopGame.IsValid(state)) return state;
                }
                catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException) { }
            }
            return null;
        }
        public void Delete()
        {
            foreach (string file in new[] { Path, Path + ".bak", Path + ".tmp" })
            {
                try { File.Delete(file); }
                catch (DirectoryNotFoundException) { }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                { Debug.LogWarning("Byte Pop could not delete local progress."); }
            }
        }
        public bool Write(BytePopState state)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                File.WriteAllText(Path + ".tmp", JsonUtility.ToJson(state));
                if (File.Exists(Path)) File.Replace(Path + ".tmp", Path, Path + ".bak");
                else File.Move(Path + ".tmp", Path);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            { Debug.LogWarning("Byte Pop could not save local progress. Check available storage."); return false; }
        }
    }
}
