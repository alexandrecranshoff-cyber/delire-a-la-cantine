using System.IO;
using UnityEditor;
using UnityEngine;

/// Copie dans le projet Unity les assets et les données du dépôt (../assets, ../data), qui restent la seule source.
/// Les copies ne sont pas suivies par Git. Version « hd » : celle du PC ; la version navigateur garde « hd » aussi
/// (les textures sont réduites à l'import par plateforme).
public static class Sync
{
    static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

    static readonly (string from, string to, string pattern)[] Plan =
    {
        ("data", "Assets/Resources/Data", "*.json"),
        ("data/niveaux", "Assets/Resources/Data/niveaux", "*.json"),
        ("assets/hd/personnages", "Assets/Art/Characters", "*.glb"),
        ("assets/hd/personnages", "Assets/Art/Characters", "*_habits.png"),
        ("assets/reference/animations", "Assets/Art/Animations", "*.glb"),
        ("assets/hd/accessoires", "Assets/Resources/Art/Props", "*.png"),
        ("assets/hd/decor", "Assets/Resources/Art/Decor", "*.png"),
        ("assets/hd/effets", "Assets/Resources/Art/Fx", "*.png"),
        ("assets/hd/projectiles", "Assets/Resources/Art/Projectiles", "*.png"),
        ("assets/hd/portraits", "Assets/Resources/Art/Portraits", "*.png"),
        ("assets/hd/textures", "Assets/Resources/Art/Textures", "*.png"),
        // Écrans : en webp, que Unity ne lit pas ; convertis une fois en png dans Assets/Resources/Screens.
        ("assets/hd/musique", "Assets/Resources/Art/Music", "*.ogg"),
        ("assets/audio/sfx", "Assets/Resources/Art/Sfx", "*.wav"),
        ("assets/fonts", "Assets/Resources/Art/Fonts", "*.ttf"),
    };

    [MenuItem("Cantine/Copier les assets du dépôt")]
    public static void Run()
    {
        int copied = 0;
        foreach (var (from, to, pattern) in Plan)
        {
            var src = Path.Combine(Repo, from);
            if (!Directory.Exists(src)) { Debug.LogWarning("CANTINE dossier absent : " + src); continue; }
            var dst = Path.GetFullPath(Path.Combine(Application.dataPath, "..", to));
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src, pattern))
            {
                var d = Path.Combine(dst, Path.GetFileName(f));
                if (File.Exists(d) && File.GetLastWriteTimeUtc(d) >= File.GetLastWriteTimeUtc(f) && new FileInfo(d).Length == new FileInfo(f).Length) continue;
                File.Copy(f, d, true);
                copied++;
            }
        }
        AssetDatabase.Refresh();
        Debug.Log("CANTINE copie : " + copied + " fichiers mis à jour");
    }
}
