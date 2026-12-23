using System.IO;
using UnityEditor;
using UnityEngine;

/// Allège les versions construites : les textures des personnages, intégrées aux glTF en 2048 non
/// compressées, sont recopiées en PNG 1024 et compressées par l'importeur de textures d'Unity.
public static class Textures
{
    const string Dir = "Assets/Generated/Textures";

    [MenuItem("Cantine/Alléger les textures des personnages")]
    public static void ShrinkCharacters()
    {
        Directory.CreateDirectory(Dir);
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Generated/Materials" }))
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            // La texture d'origine est le JPEG du personnage dans les assets du jeu Godot (sans carte graphique
            // en mode batch, on ne peut pas relire celle du glTF).
            var src = Directory.GetFiles("../assets/hd/personnages", mat.name + "_Color_*.jpg");
            if (src.Length == 0) { Debug.LogWarning("CANTINE texture d'origine absente : " + mat.name); continue; }
            var path = Dir + "/" + mat.name + "_couleur.jpg";
            if (!File.Exists(path)) { File.Copy(src[0], path); AssetDatabase.ImportAsset(path); }
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.maxTextureSize = 1024;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.sRGBTexture = true;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            EditorUtility.SetDirty(mat);
            n++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"CANTINE textures allégées : {n}");
    }
}
