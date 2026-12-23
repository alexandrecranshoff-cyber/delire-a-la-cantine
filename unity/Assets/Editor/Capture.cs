using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;

/// Images de contrôle prises sans ouvrir l'éditeur : -executeMethod Capture.Characters (sans -nographics).
public static class Capture
{
    public static string OutDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures"));

    public static void Shot(Camera cam, string file, int w = 1600, int h = 900)
    {
        Directory.CreateDirectory(OutDir);
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(Path.Combine(OutDir, file), tex.EncodeToPNG());
        cam.targetTexture = null; RenderTexture.active = null;
        Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
    }

    public static void Characters()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var light = new GameObject("Soleil").AddComponent<Light>();
        light.type = LightType.Directional; light.shadows = LightShadows.Soft; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(50, -30, 0);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.localScale = Vector3.one * 3;
        floor.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Cantine/Toon")) { color = new Color(.85f, .82f, .75f) };
        floor.GetComponent<Renderer>().sharedMaterial.SetColor("_BaseColor", new Color(.85f, .82f, .75f));
        var prefabs = Directory.GetFiles("Assets/Resources/Characters", "*.prefab").OrderBy(p => p).ToArray();
        var cam = new GameObject("Camera").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.93f, .9f, .82f);
        cam.fieldOfView = 30;
        foreach (var state in new[] { "Idle", "Walk", "Throw", "Hit" })
        {
            var made = new System.Collections.Generic.List<GameObject>();
            var graphs = new System.Collections.Generic.List<UnityEngine.Playables.PlayableGraph>();
            for (int i = 0; i < prefabs.Length; i++)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabs[i]));
                go.transform.position = new Vector3((i - prefabs.Length / 2f) * 1.1f, 0, 0);
                go.transform.rotation = Quaternion.Euler(0, 200, 0);
                var anim = go.GetComponentInChildren<Animator>();
                var st = ((UnityEditor.Animations.AnimatorController)anim.runtimeAnimatorController).layers[0].stateMachine.states.FirstOrDefault(s => s.state.name == state).state;
                var motion = st?.motion as AnimationClip;
                if (motion != null)
                {
                    // Graphe d'animation évalué à la main : marche aussi hors du mode jeu.
                    var graph = UnityEngine.Playables.PlayableGraph.Create();
                    var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "a", anim);
                    var play = UnityEngine.Animations.AnimationClipPlayable.Create(graph, motion);
                    output.SetSourcePlayable(play);
                    play.SetTime(motion.length * 0.45f);
                    graph.Evaluate();
                    graphs.Add(graph);
                }
                made.Add(go);
                if (state == "Idle") { var h = go.transform.Find("Hips"); Debug.Log($"CANTINE {go.name} hanches {h?.position} {h?.rotation.eulerAngles} bornes {go.GetComponentInChildren<SkinnedMeshRenderer>().bounds}"); }
            }
            cam.transform.position = new Vector3(0, 1.6f, -11); cam.transform.LookAt(new Vector3(0, 0.8f, 0));
            Shot(cam, "persos_" + state + ".png");
            foreach (var g in graphs) g.Destroy();
            foreach (var g in made) Object.DestroyImmediate(g);
        }
        Debug.Log("CANTINE captures faites dans " + OutDir);
    }
}
