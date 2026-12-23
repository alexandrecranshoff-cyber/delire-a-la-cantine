using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// Diagnostics en ligne de commande.
public static class Inspect
{
    public static void Characters()
    {
        foreach (var p in new[] { "Assets/Art/Characters/grobill.glb", "Assets/Art/Characters/prof.glb", "Assets/Art/Animations/grobill_marche.glb" })
        {
            var sb = new StringBuilder("CANTINE " + p + "\n");
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p)) sb.Append("  asset " + o.GetType().Name + " " + o.name + (o is AnimationClip c ? $" len={c.length} legacy={c.legacy} humanMotion={c.humanMotion}" : "") + "\n");
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go != null)
            {
                void Walk(Transform t, int d) { sb.Append(new string(' ', 2 + d * 2) + t.name + " " + t.localPosition.ToString("F3") + " " + t.localRotation.eulerAngles.ToString("F1") + (t.GetComponent<Renderer>() ? " [" + t.GetComponent<Renderer>().GetType().Name + "]" : "") + (t.GetComponent<Animation>() ? " [Animation]" : "") + (t.GetComponent<Animator>() ? " [Animator]" : "") + "\n"); if (d < 6) foreach (Transform c in t) Walk(c, d + 1); }
                Walk(go.transform, 0);
                var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr) sb.Append($"  bounds {smr.sharedMesh.bounds} bones={smr.bones.Length} verts={smr.sharedMesh.vertexCount} mat={smr.sharedMaterial?.shader?.name}\n");
            }
            Debug.Log(sb.ToString());
        }
    }

    public static void Clips()
    {
        foreach (var n in new[] { "Walk", "Idle", "Throw" })
        {
            var c = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Generated/Clips/" + n + ".anim");
            var b = EditorCurveBinding.FloatCurve("", typeof(Animator), "RootT.y");
            var cv = AnimationUtility.GetEditorCurve(c, b);
            Debug.Log($"CANTINE clip {n} humanMotion={c.humanMotion} RootT.y={cv?.Evaluate(0)} keys={cv?.length} len={c.length}");
        }
        foreach (var n in new[] { "grobill", "zieugloque", "source_Walk" })
        {
            var a = AssetDatabase.LoadAssetAtPath<Avatar>("Assets/Generated/Avatars/" + n + ".asset");
            Debug.Log($"CANTINE avatar {n} valid={a?.isValid} human={a?.isHuman} scale={a?.humanDescription.skeleton.Length}");
        }
        var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/grobill.prefab"));
        var an = go.GetComponent<Animator>();
        Debug.Log($"CANTINE grobill humanScale={an.humanScale} isHuman={an.isHuman} root={go.transform.Find("Hips").position}");
        foreach (Transform t in go.transform) Debug.Log($"CANTINE enfant {t.name} scale={t.localScale} pos={t.localPosition}");
        var z = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/zieugloque.prefab"));
        foreach (Transform t in z.transform) Debug.Log($"CANTINE zieu enfant {t.name} scale={t.localScale} pos={t.localPosition} rot={t.localRotation.eulerAngles}");
        Debug.Log($"CANTINE zieu hips {z.transform.Find("Hips").position} bornes {z.GetComponentInChildren<SkinnedMeshRenderer>().bounds} mesh {z.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh.bounds}");
    }
}
