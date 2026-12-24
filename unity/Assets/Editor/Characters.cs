using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cantine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// Personnages : des modèles glTF du jeu Godot (squelette Meshy à 24 os, mêmes noms pour tous) aux pions
/// animés d'Unity. Même méthode que le jeu Godot (game_assets.gd, extraire_animations.gd) : les quatre
/// gestes joués par Grobill sont réduits, os par os, à une rotation « par rapport à la pose de liaison »
/// dans le repère du squelette, puis recomposés avec la pose de liaison de chaque personnage.
/// Les hanches bougent en fraction de leur hauteur, ce qui s'adapte à la taille du personnage.
public static class Characters
{
    public const string OutDir = "Assets/Resources/Characters";
    const string GenDir = "Assets/Generated";
    const float Fps = 30f;

    /// Gestes du jeu Godot : fichier source -> état de l'animateur, boucle, sur place, bras rabattus (degrés).
    static readonly (string file, string state, bool loop, bool inPlace, float armDrop)[] Clips =
    {
        ("grobill_repos", "Idle", true, false, 32f), ("grobill_marche", "Walk", true, true, 0f),
        ("grobill_lancer", "Throw", false, false, 0f), ("grobill_touche", "Hit", false, false, 0f),
    };
    static readonly string[] ArmBones = { "Arm", "ForeArm", "Hand" };

    /// Geste extrait, indépendant du personnage : par image, rotation relative de chaque os et décalage des hanches.
    class Gesture
    {
        public string state; public bool loop; public float length;
        public List<float> times = new List<float>();
        public List<Dictionary<string, Quaternion>> deltas = new List<Dictionary<string, Quaternion>>();
        public List<Vector3> hips = new List<Vector3>();
    }

    [MenuItem("Cantine/Personnages")]
    public static void Build()
    {
        foreach (var d in new[] { OutDir, GenDir + "/Meshes", GenDir + "/Materials", GenDir + "/Clips", GenDir + "/Controllers" }) Directory.CreateDirectory(d);
        var gestures = Clips.Select(c => Extract("Assets/Art/Animations/" + c.file + ".glb", c.state, c.loop, c.inPlace, c.armDrop)).Where(g => g != null).ToList();

        GameData.Reader = p => File.ReadAllText("Assets/Resources/Data/" + p);
        var habits = GameData.ReadJson("habits.json").O("personnages");
        foreach (var path in Directory.GetFiles("Assets/Art/Characters", "*.glb"))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            BuildCharacter(path.Replace('\\', '/'), name, gestures, habits.ContainsKey(name) ? habits.O(name) : null);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("CANTINE personnages faits : " + string.Join(", ", gestures.Select(g => g.state)));
    }

    /// Le squelette d'un modèle : racine (le nœud qui porte les hanches et le maillage), os dans l'ordre
    /// parent avant enfant, et pose de liaison (rotation et position dans le repère de la racine) d'après la peau.
    class Rig
    {
        public Transform root, hips;
        public List<Transform> bones = new List<Transform>();
        public Dictionary<string, Quaternion> bindRot = new Dictionary<string, Quaternion>();
        public Vector3 hipsBind;
    }

    static Rig ReadRig(GameObject go)
    {
        var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
        var rig = new Rig { root = go.transform };
        rig.hips = go.GetComponentsInChildren<Transform>(true).First(t => t.name == "Hips");
        rig.bones = rig.hips.GetComponentsInChildren<Transform>(true).ToList(); // ordre parent avant enfant
        // Le maillage est posé sous la racine sans décalage : son repère est celui du squelette.
        for (int i = 0; i < smr.bones.Length; i++)
        {
            if (smr.bones[i] == null) continue;
            var inv = smr.sharedMesh.bindposes[i].inverse;
            rig.bindRot[smr.bones[i].name] = inv.rotation;
            if (smr.bones[i] == rig.hips) rig.hipsBind = inv.GetColumn(3);
        }
        return rig;
    }

    static Quaternion InRoot(Rig rig, Transform t) => Quaternion.Inverse(rig.root.rotation) * t.rotation;

    static Gesture Extract(string path, string state, bool loop, bool inPlace, float armDrop)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var src = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
        if (prefab == null || src == null) { Debug.LogWarning("CANTINE geste absent : " + path); return null; }
        var go = Object.Instantiate(prefab);
        foreach (var a in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
        var rig = ReadRig(go);
        // Bras rabattus le long du corps autour de l'axe avant-arrière : le repos de Grobill garde les bras
        // écartés comme un mannequin. Le repère d'Unity est le miroir de celui de Godot : le sens s'inverse.
        var drops = new Dictionary<string, Quaternion>();
        if (armDrop != 0f)
            foreach (var side in new[] { "Left", "Right" })
                foreach (var b in ArmBones)
                    drops[side + b] = Quaternion.AngleAxis(armDrop * (side == "Left" ? 1f : -1f), Vector3.forward);
        var g = new Gesture { state = state, loop = loop, length = src.length };
        src.SampleAnimation(go, 0f); var first = rig.hips.localPosition;
        src.SampleAnimation(go, src.length); var last = rig.hips.localPosition;
        int frames = Mathf.CeilToInt(src.length * Fps);
        var rawDev = new List<float>();
        for (int f = 0; f <= frames; f++)
        {
            float time = Mathf.Min(f / Fps, src.length);
            src.SampleAnimation(go, time);
            var deltas = new Dictionary<string, Quaternion>();
            float dev = 0f; int devN = 0;
            foreach (var b in rig.bones)
            {
                if (!rig.bindRot.TryGetValue(b.name, out var bind)) continue;
                var d = (InRoot(rig, b) * Quaternion.Inverse(bind)).normalized;
                dev += Quaternion.Angle(Quaternion.identity, d); devN++;
                if (drops.TryGetValue(b.name, out var drop)) d = drop * d;
                deltas[b.name] = d;
            }
            var pos = rig.hips.localPosition;
            if (inPlace)
            {
                // La marche se joue sur place : c'est le jeu qui déplace le pion.
                var drift = Vector3.Lerp(first, last, time / src.length) - first;
                pos -= new Vector3(drift.x, 0f, drift.z);
            }
            rawDev.Add(devN > 0 ? dev / devN : 0f);
            g.times.Add(time); g.deltas.Add(deltas); g.hips.Add((pos - rig.hipsBind) / rig.hipsBind.y);
        }
        Object.DestroyImmediate(go);
        DropStrayFrames(g, rawDev);
        return g;
    }

    /// Certaines sources gardent des images en pose de liaison (bras en croix, tout le corps raide) : elles
    /// apparaissent comme un sursaut à chaque boucle. On les reconnaît à leur écart moyen, avant correction
    /// des bras, presque nul par rapport à la pose de liaison, alors que le reste du geste s'en éloigne.
    static void DropStrayFrames(Gesture g, List<float> rawDev)
    {
        if (g.times.Count < 5) return;
        var median = rawDev.OrderBy(a => a).ElementAt(rawDev.Count / 2);
        Debug.Log($"CANTINE geste {g.state} : écart min {rawDev.Min():F1}°, médian {median:F1}°, max {rawDev.Max():F1}°");
        if (median < 4f) return;
        int removed = 0;
        for (int k = g.times.Count - 1; k >= 0; k--)
        {
            bool bind = rawDev[k] < median * 0.25f;
            bool spike = g.state == "Idle" && rawDev[k] > median + 15f; // le repos ne doit pas sursauter
            if (!(bind || spike) || g.times.Count <= 4) continue;
            g.times.RemoveAt(k); g.deltas.RemoveAt(k); g.hips.RemoveAt(k); removed++;
        }
        if (removed > 0) Debug.Log($"CANTINE geste {g.state} : {removed} image(s) hors de la pose de repos écartée(s) (écart médian {median:F1}°)");
        if (g.state == "Idle")
        {
            // Le repos d'origine se retourne et écarte les bras : à la cantine, il doit rester un balancement
            // tranquille. On garde 30 % de l'écart à la première image, et le bassin ne tourne plus.
            var refDeltas = g.deltas[0]; var refHips = g.hips[0];
            for (int k = 0; k < g.times.Count; k++)
            {
                foreach (var key in g.deltas[k].Keys.ToList())
                    if (refDeltas.TryGetValue(key, out var r))
                        g.deltas[k][key] = key == "Hips" ? r : Quaternion.Slerp(r, g.deltas[k][key], 0.3f);
                g.hips[k] = Vector3.Lerp(refHips, g.hips[k], 0.3f);
            }
        }
        if (g.times.Count > 1 && g.times[0] > 0f)
        {
            float t0 = g.times[0];
            for (int k = 0; k < g.times.Count; k++) g.times[k] -= t0;
        }
        g.length = g.times[g.times.Count - 1];
    }

    static string PathOf(Transform root, Transform t) => AnimationUtility.CalculateTransformPath(t, root);

    /// Le geste recomposé pour un personnage : clip générique sur ses propres os.
    static AnimationClip Retarget(Gesture g, Rig rig, string name)
    {
        var clip = new AnimationClip { name = g.state, frameRate = Fps };
        var rot = new Dictionary<Transform, AnimationCurve[]>();
        var hipsPos = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
        var prev = new Dictionary<Transform, Quaternion>();
        for (int k = 0; k < g.times.Count; k++)
        {
            var globals = new Dictionary<Transform, Quaternion>();
            foreach (var b in rig.bones)
            {
                var parentG = b == rig.hips ? Quaternion.identity : globals[b.parent];
                Quaternion gl;
                if (g.deltas[k].TryGetValue(b.name, out var delta) && rig.bindRot.TryGetValue(b.name, out var bind))
                {
                    gl = delta * bind;
                    var local = (Quaternion.Inverse(parentG) * gl).normalized;
                    // Même hémisphère que l'image précédente, sinon l'interpolation fait un tour complet.
                    if (prev.TryGetValue(b, out var p) && Quaternion.Dot(p, local) < 0f) local = new Quaternion(-local.x, -local.y, -local.z, -local.w);
                    prev[b] = local;
                    if (!rot.TryGetValue(b, out var c)) rot[b] = c = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
                    c[0].AddKey(g.times[k], local.x); c[1].AddKey(g.times[k], local.y); c[2].AddKey(g.times[k], local.z); c[3].AddKey(g.times[k], local.w);
                }
                else gl = parentG * b.localRotation;
                globals[b] = gl;
            }
            var hp = rig.hipsBind + g.hips[k] * rig.hipsBind.y;
            hipsPos[0].AddKey(g.times[k], hp.x); hipsPos[1].AddKey(g.times[k], hp.y); hipsPos[2].AddKey(g.times[k], hp.z);
        }
        foreach (var kv in rot)
        {
            var path = PathOf(rig.root, kv.Key);
            for (int i = 0; i < 4; i++) clip.SetCurve(path, typeof(Transform), "localRotation." + "xyzw"[i], kv.Value[i]);
        }
        var hipsPath = PathOf(rig.root, rig.hips);
        for (int i = 0; i < 3; i++) clip.SetCurve(hipsPath, typeof(Transform), "localPosition." + "xyz"[i], hipsPos[i]);
        clip.EnsureQuaternionContinuity();
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = g.loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        var outPath = GenDir + "/Clips/" + name + "_" + g.state + ".anim";
        Save(clip, outPath);
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
    }

    static void Save(Object o, string path)
    {
        var old = AssetDatabase.LoadMainAssetAtPath(path);
        if (old != null && old.GetType() == o.GetType()) { EditorUtility.CopySerialized(o, old); EditorUtility.SetDirty(old); }
        else { if (old != null) AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(o, path); }
    }

    /// Animateur d'un personnage : un état par geste, « Speed » multiplie la vitesse de lecture.
    /// Lancer et touché reviennent d'eux-mêmes au repos.
    static AnimatorController BuildController(string name, Dictionary<string, AnimationClip> clips)
    {
        var path = GenDir + "/Controllers/" + name + ".controller";
        if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.parameters = ac.parameters.Select(p => { if (p.name == "Speed") p.defaultFloat = 1f; return p; }).ToArray();
        var sm = ac.layers[0].stateMachine;
        foreach (var kv in clips)
        {
            var st = sm.AddState(kv.Key);
            st.motion = kv.Value;
            st.speedParameterActive = true; st.speedParameter = "Speed";
            st.writeDefaultValues = true;
            if (kv.Key == "Idle") sm.defaultState = st;
        }
        var idle = sm.states.First(s => s.state.name == "Idle").state;
        foreach (var s in sm.states)
        {
            if (s.state.name != "Throw" && s.state.name != "Hit") continue;
            var tr = s.state.AddTransition(idle);
            tr.hasExitTime = true; tr.exitTime = 0.92f; tr.duration = 0.18f; tr.hasFixedDuration = true;
        }
        EditorUtility.SetDirty(ac);
        return ac;
    }

    static void BuildCharacter(string path, string name, List<Gesture> gestures, JObj habit)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { Debug.LogWarning("CANTINE modèle illisible : " + path); return; }
        var model = Object.Instantiate(prefab);
        foreach (var a in model.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
        foreach (var a in model.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(a);
        var rig = ReadRig(model);
        var clips = gestures.ToDictionary(g => g.state, g => Retarget(g, rig, name));

        var smr = model.GetComponentInChildren<SkinnedMeshRenderer>();
        // Position et normale au repos dans des canaux libres : les taches restent sur le tissu quand il bouge.
        var mesh = Object.Instantiate(smr.sharedMesh);
        mesh.name = name;
        mesh.SetUVs(2, mesh.vertices.ToList());
        mesh.SetUVs(3, mesh.normals.ToList());
        var meshPath = GenDir + "/Meshes/" + name + ".asset";
        Save(mesh, meshPath);
        smr.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        smr.updateWhenOffscreen = true;
        var tex = smr.sharedMaterial != null ? smr.sharedMaterial.GetTexture("baseColorTexture") ?? smr.sharedMaterial.mainTexture : null;
        var mat = new Material(Shader.Find("Cantine/Toon")) { name = name };
        mat.SetTexture("_BaseMap", tex);
        mat.EnableKeyword("_CHARACTER"); mat.SetFloat("_Character", 1);
        mat.SetFloat("_Saturation", 1.18f);
        var mask = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Characters/" + name + "_habits.png");
        if (mask != null) { mat.SetTexture("_ClothMask", mask); mat.SetFloat("_ClothRef", habit != null && habit.ContainsKey("ref") ? (float)habit.D("ref") : 0.4f); }
        var matPath = GenDir + "/Materials/" + name + ".mat";
        Save(mat, matPath);
        smr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath);

        // Le modèle (racine réduite à 0,01 : il est en centimètres) sous une racine d'échelle 1, que le jeu déplace.
        var go = new GameObject(name);
        model.name = "Model";
        model.transform.SetParent(go.transform, false);
        var animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = BuildController(name, clips);
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        PrefabUtility.SaveAsPrefabAsset(go, OutDir + "/" + name + ".prefab");
        Object.DestroyImmediate(go);
    }
}
