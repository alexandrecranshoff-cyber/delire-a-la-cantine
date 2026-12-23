using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cantine.View
{
    /// Formes de base (boîte, plan, quad) et regroupement de copies en un seul maillage par matériau,
    /// l'équivalent des MultiMesh du jeu Godot.
    public static class MeshKit
    {
        static Mesh cube, planeXZ, quadXY;

        /// Cube d'un mètre centré sur l'origine, coordonnées de texture par face.
        public static Mesh Cube
        {
            get
            {
                if (cube != null) return cube;
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                for (int axis = 0; axis < 3; axis++)
                    foreach (var s in new[] { -1f, 1f })
                    {
                        var nn = Vector3.zero; nn[axis] = s;
                        var u = Vector3.zero; u[(axis + 1) % 3] = 0.5f;
                        var w = Vector3.zero; w[(axis + 2) % 3] = 0.5f;
                        var o = nn * 0.5f;
                        int b = v.Count;
                        v.Add(o - u - w); v.Add(o + u - w); v.Add(o + u + w); v.Add(o - u + w);
                        for (int k = 0; k < 4; k++) n.Add(nn);
                        uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                        // Sens horaire vu de l'extérieur.
                        bool flip = Vector3.Dot(Vector3.Cross(v[b + 1] - v[b], v[b + 2] - v[b]), nn) < 0;
                        if (flip) t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
                        else t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                    }
                cube = new Mesh { name = "cube" };
                cube.SetVertices(v); cube.SetNormals(n); cube.SetUVs(0, uv); cube.SetTriangles(t, 0); cube.RecalculateBounds();
                return cube;
            }
        }

        /// Plan horizontal d'un mètre, face vers le haut ; u suit +x, v suit le y du plateau (-z du monde).
        public static Mesh PlaneXZ
        {
            get
            {
                if (planeXZ != null) return planeXZ;
                planeXZ = new Mesh { name = "plan" };
                planeXZ.SetVertices(new List<Vector3> { new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(-0.5f, 0, -0.5f) });
                planeXZ.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
                planeXZ.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                planeXZ.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
                planeXZ.RecalculateBounds();
                return planeXZ;
            }
        }

        /// Quad vertical d'un mètre, visible depuis +Z (son côté face), coordonnées de texture à l'endroit.
        public static Mesh QuadXY
        {
            get
            {
                if (quadXY != null) return quadXY;
                quadXY = new Mesh { name = "quad" };
                quadXY.SetVertices(new List<Vector3> { new Vector3(0.5f, -0.5f, 0), new Vector3(-0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0) });
                quadXY.SetNormals(new List<Vector3> { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward });
                quadXY.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                quadXY.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                quadXY.RecalculateBounds();
                return quadXY;
            }
        }

        public static Matrix4x4 TRS(Vector3 p, Quaternion r, Vector3 s) => Matrix4x4.TRS(p, r, s);
        public static Matrix4x4 At(Vector3 p, Vector3 size) => Matrix4x4.TRS(p, Quaternion.identity, size);

        /// Une pièce posée dans la scène.
        public static GameObject Place(Mesh mesh, Material mat, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, bool shadows = true, string name = null)
        {
            var go = new GameObject(name ?? mesh.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localRotation = rot; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        /// Copies d'un maillage regroupées : un seul objet par matériau.
        public sealed class Batch
        {
            readonly Dictionary<(Mesh, Material, Transform, bool), List<CombineInstance>> parts = new Dictionary<(Mesh, Material, Transform, bool), List<CombineInstance>>();

            public void Add(Mesh mesh, Material mat, Transform parent, Matrix4x4 m, bool shadows = true, Color? tint = null)
            {
                var key = (mesh, mat, parent, shadows);
                if (!parts.TryGetValue(key, out var list)) parts[key] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mesh, transform = m });
            }

            public void Build(string name = "lot")
            {
                foreach (var kv in parts)
                {
                    var (mesh, mat, parent, shadows) = kv.Key;
                    for (int start = 0; start < kv.Value.Count; start += 4000)
                    {
                        var chunk = kv.Value.GetRange(start, Mathf.Min(4000, kv.Value.Count - start));
                        var combined = new Mesh { name = name + "_" + mesh.name, indexFormat = IndexFormat.UInt32 };
                        combined.CombineMeshes(chunk.ToArray(), true, true);
                        combined.RecalculateBounds();
                        Place(combined, mat, parent, Vector3.zero, Quaternion.identity, Vector3.one, shadows, combined.name);
                    }
                }
                parts.Clear();
            }
        }
    }
}
