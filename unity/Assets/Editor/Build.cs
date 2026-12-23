using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Scène unique du jeu et versions construites (PC et navigateur), lancées en ligne de commande.
public static class Build
{
    public const string ScenePath = "Assets/Scenes/Cantine.unity";

    [MenuItem("Cantine/Construire la scène")]
    public static void Scene()
    {
        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Jeu").AddComponent<Cantine.Ui.Main>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("CANTINE scène construite");
    }

    [MenuItem("Cantine/Version PC")]
    public static void Windows()
    {
        Setup.Run();
        Textures.ShrinkCharacters();
        Scene();
        Player(BuildTarget.StandaloneWindows64, "Builds/Windows/Cantine.exe");
    }

    [MenuItem("Cantine/Version navigateur")]
    public static void WebGL()
    {
        Setup.Run();
        Textures.ShrinkCharacters();
        Scene();
        PlayerSettings.WebGL.template = Directory.Exists("Assets/WebGLTemplates/Cantine") ? "PROJECT:Cantine" : "APPLICATION:Default";
        Player(BuildTarget.WebGL, "Builds/Web");
    }

    static void Player(BuildTarget target, string path)
    {
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = path, target = target });
        Debug.Log($"CANTINE version {target} : {r.summary.result}, {r.summary.totalErrors} erreurs, {r.summary.totalSize / 1048576} Mo, {r.summary.totalTime.TotalSeconds:F0} s");
        if (Application.isBatchMode) EditorApplication.Exit(r.summary.result == BuildResult.Succeeded ? 0 : 3);
    }
}
