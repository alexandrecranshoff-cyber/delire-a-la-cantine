using System.Collections.Generic;
using UnityEngine;

namespace Cantine.View
{
    /// Petits objets 3D du décor, modelés par le code (portage de props.gd) : couverts, pichets, chariots,
    /// lavabos… Style BD : aplats de couleur (couleur par sommet), ombrage en deux tons et contour à l'encre
    /// obtenu par une coque retournée, un peu plus grande que la forme.
    public static class Props
    {
        public static readonly Color InkC = Bd.Hex("1d1d1d");
        public static readonly Color Inox = Bd.Hex("c3ccd3");
        public static readonly Color InoxDark = Bd.Hex("8f9aa3");
        public static readonly Color White = Bd.Hex("f6f2e6");
        public static readonly Color Wood = Bd.Hex("9a643a");

        /// Assemble des formes simples dans un seul maillage coloré par sommet.
        public sealed class Builder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Color> colors = new List<Color>();
            public Matrix4x4 origin = Matrix4x4.identity;

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 outward, bool flip = false, Vector3? na = null, Vector3? nb = null, Vector3? nc = null)
            {
                // Unity attend des triangles dans le sens horaire vus de face : (b - a) × (c - a) vers l'extérieur.
                var n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, outward) < 0f) { (b, c) = (c, b); (nb, nc) = (nc, nb); n = -n; }
                n = n.normalized;
                if (flip) { (b, c) = (c, b); (nb, nc) = (nc, nb); }
                Add(a, na ?? n, col); Add(b, nb ?? n, col); Add(c, nc ?? n, col);
            }

            void Add(Vector3 p, Vector3 n, Color col)
            {
                verts.Add(origin.MultiplyPoint3x4(p));
                normals.Add(origin.MultiplyVector(n).normalized);
                colors.Add(col);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, Vector3 outward, bool flip = false, Vector3[] smooth = null)
            {
                if (smooth == null) { Tri(a, b, c, col, outward, flip); Tri(a, c, d, col, outward, flip); }
                else { Tri(a, b, c, col, outward, flip, smooth[0], smooth[1], smooth[2]); Tri(a, c, d, col, outward, flip, smooth[0], smooth[2], smooth[3]); }
            }

            void RawBox(Vector3 center, Vector3 size, Color col, bool flip)
            {
                var h = size / 2f;
                for (int axis = 0; axis < 3; axis++)
                    foreach (var s in new[] { -1f, 1f })
                    {
                        var n = Vector3.zero; n[axis] = s;
                        var u = Vector3.zero; var v = Vector3.zero;
                        u[(axis + 1) % 3] = 1f; v[(axis + 2) % 3] = 1f;
                        var o = center + Vector3.Scale(n, h);
                        var du = Vector3.Scale(u, h); var dv = Vector3.Scale(v, h);
                        Quad(o - du - dv, o + du - dv, o + du + dv, o - du + dv, col, n, flip);
                    }
            }

            /// Boîte, avec son contour à l'encre si `ink` > 0.
            public void Box(Vector3 center, Vector3 size, Color col, float ink = 0f)
            {
                RawBox(center, size, col, false);
                if (ink > 0f) RawBox(center, size + Vector3.one * ink * 2f, InkC, true);
            }

            void RawCyl(Vector3 b, float r0, float r1, float h, Color col, int seg, bool flip)
            {
                var top = b + new Vector3(0, h, 0);
                for (int i = 0; i < seg; i++)
                {
                    float a0 = Mathf.PI * 2f * i / seg, a1 = Mathf.PI * 2f * (i + 1) / seg;
                    var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0));
                    var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                    Quad(b + d0 * r0, b + d1 * r0, top + d1 * r1, top + d0 * r1, col, d0 + d1, flip, new[] { d0, d1, d1, d0 });
                    Tri(top, top + d0 * r1, top + d1 * r1, col, Vector3.up, flip);
                    Tri(b, b + d0 * r0, b + d1 * r0, col, Vector3.down, flip);
                }
            }

            /// Cylindre ou tronc de cône debout, posé sur `base`.
            public void Cyl(Vector3 b, float r0, float r1, float h, Color col, float ink = 0f, int seg = 12)
            {
                RawCyl(b, r0, r1, h, col, seg, false);
                if (ink > 0f) RawCyl(b - new Vector3(0, ink, 0), r0 + ink, r1 + ink, h + ink * 2f, InkC, seg, true);
            }

            /// Petit tas arrondi (purée, pain…).
            public void Mound(Vector3 b, float r, float h, Color col, float ink = 0f, int seg = 10)
            {
                Cyl(b, r, r * 0.8f, h * 0.55f, col, ink, seg);
                Cyl(b + new Vector3(0, h * 0.55f, 0), r * 0.8f, r * 0.35f, h * 0.45f, col, 0f, seg);
            }

            public Mesh Commit(string name = "props")
            {
                var m = new Mesh { name = name, indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                m.SetVertices(verts); m.SetNormals(normals); m.SetColors(colors);
                var idx = new int[verts.Count];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                m.SetTriangles(idx, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();
        static Mesh Cached(string key, System.Action<Builder> build)
        {
            if (!cache.TryGetValue(key, out var m) || m == null) { var b = new Builder(); build(b); cache[key] = m = b.Commit(key); }
            return m;
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        // --- Couverts -----------------------------------------------------------------

        public static readonly Color[] TrayColors = { Bd.Hex("d9503c"), Bd.Hex("3f7fd0"), Bd.Hex("e9b93b") };
        static readonly Color[] FoodColors = { Bd.Hex("a5c94f"), Bd.Hex("cf7a33"), Bd.Hex("f0d27a") };
        static readonly Color[] FoodExtra = { Bd.Hex("8a4b2d"), Bd.Hex("7fb04a"), Bd.Hex("c9432f") };

        /// Plateau-repas complet : assiette garnie, verre, yaourt, pain, couverts. Origine au centre du plateau,
        /// posé sur la table ; +Z vers le convive.
        public static Mesh Tray(int variant)
        {
            variant = ((variant % 3) + 3) % 3;
            return Cached("tray" + variant, b =>
            {
                var col = TrayColors[variant];
                b.Box(V(0, 0.02f, 0), V(0.82f, 0.04f, 0.56f), col, 0.016f);
                b.Box(V(0, 0.042f, 0), V(0.74f, 0.006f, 0.48f), col.Lighten(0.22f));
                var p = V(-0.15f, 0.045f, 0.03f);
                b.Cyl(p, 0.15f, 0.2f, 0.03f, White, 0.014f, 14);
                b.Cyl(p + V(0, 0.03f, 0), 0.165f, 0.165f, 0.004f, Bd.Hex("e4dfd0"), 0f, 14);
                b.Mound(p + V(-0.03f, 0.03f, 0.01f), 0.11f, 0.075f, FoodColors[variant]);
                b.Box(p + V(0.09f, 0.05f, -0.04f), V(0.05f, 0.04f, 0.13f), FoodExtra[variant], 0.006f);
                var g = V(0.27f, 0.045f, -0.15f);
                b.Cyl(g, 0.05f, 0.065f, 0.17f, Bd.Hex("d6f0f7"), 0.012f, 10);
                b.Cyl(g + V(0, 0.17f, 0), 0.052f, 0.052f, 0.004f, Bd.Hex("6fc3ea"), 0f, 10);
                var y = V(0.28f, 0.045f, 0.13f);
                b.Cyl(y, 0.045f, 0.055f, 0.08f, White, 0.01f, 10);
                b.Cyl(y + V(0, 0.08f, 0), 0.058f, 0.058f, 0.008f, new[] { Bd.Hex("e87aa0"), Bd.Hex("7ab8e8"), Bd.Hex("f0a020") }[variant], 0f, 10);
                b.Box(V(0.05f, 0.075f, -0.2f), V(0.2f, 0.06f, 0.085f), Bd.Hex("dba85c"), 0.012f);
                b.Box(V(0.05f, 0.107f, -0.2f), V(0.15f, 0.006f, 0.05f), Bd.Hex("f0cf8e"));
                b.Box(V(0.09f, 0.05f, 0.08f), V(0.022f, 0.008f, 0.27f), Inox, 0.006f);
                b.Box(V(0.14f, 0.05f, 0.08f), V(0.028f, 0.008f, 0.27f), Inox, 0.006f);
            });
        }

        public static Mesh Pitcher() => Cached("pitcher", b =>
        {
            b.Cyl(Vector3.zero, 0.12f, 0.1f, 0.32f, Bd.Hex("cfe9f2"), 0.014f, 12);
            b.Cyl(V(0, 0.32f, 0), 0.085f, 0.085f, 0.005f, Bd.Hex("6fc3ea"), 0f, 12);
            b.Box(V(0.15f, 0.2f, 0), V(0.05f, 0.2f, 0.04f), Bd.Hex("cfe9f2"), 0.01f);
            b.Box(V(-0.115f, 0.31f, 0), V(0.06f, 0.03f, 0.06f), Bd.Hex("cfe9f2"), 0.008f);
        });

        public static Mesh Basket() => Cached("basket", b =>
        {
            b.Cyl(Vector3.zero, 0.17f, 0.24f, 0.12f, Bd.Hex("c58a45"), 0.014f, 12);
            b.Cyl(V(0, 0.12f, 0), 0.21f, 0.21f, 0.004f, Bd.Hex("8a5a2a"), 0f, 12);
            b.Box(V(-0.06f, 0.15f, 0.02f), V(0.22f, 0.07f, 0.09f), Bd.Hex("dba85c"), 0.01f);
            b.Box(V(0.07f, 0.16f, -0.05f), V(0.09f, 0.07f, 0.2f), Bd.Hex("e2b56c"), 0.01f);
            b.Box(V(0.04f, 0.2f, 0.06f), V(0.18f, 0.06f, 0.08f), Bd.Hex("cf9a4e"), 0.01f);
        });

        public static Mesh Plates() => Cached("plates", b =>
        {
            for (int i = 0; i < 5; i++) b.Cyl(V(0, i * 0.035f, 0), 0.15f, 0.2f, 0.028f, White, i % 2 == 0 ? 0.012f : 0f, 14);
        });

        /// Bac gastro en inox rempli d'un plat, posé sur le comptoir du self. Origine au fond du bac.
        public static Mesh Gastro(Color food) => Cached("gastro" + food, b =>
        {
            b.Box(V(0, 0.07f, 0), V(0.62f, 0.14f, 0.46f), Inox, 0.012f);
            b.Box(V(0, 0.145f, 0), V(0.54f, 0.02f, 0.38f), food);
            for (int i = 0; i < 3; i++) b.Mound(V(-0.16f + i * 0.16f, 0.15f, 0.04f * (i % 2)), 0.1f, 0.06f, food.Lighten(0.12f));
            b.Box(V(0.18f, 0.3f, -0.1f), V(0.03f, 0.34f, 0.03f), InoxDark, 0.006f);
        });

        /// Grande marmite à couvercle. Origine au sol.
        public static Mesh Stockpot(Color color) => Cached("marmite" + color, b =>
        {
            b.Cyl(Vector3.zero, 0.26f, 0.26f, 0.42f, color, 0.014f, 14);
            b.Cyl(V(0, 0.42f, 0), 0.28f, 0.2f, 0.05f, color.Darken(0.25f), 0.012f, 14);
            b.Cyl(V(0, 0.47f, 0), 0.05f, 0.05f, 0.05f, Bd.Hex("2b2b33"), 0f, 8);
            foreach (var sx in new[] { -1f, 1f }) b.Box(V(sx * 0.3f, 0.33f, 0), V(0.08f, 0.04f, 0.12f), Bd.Hex("2b2b33"));
        });

        /// Poubelle de cantine : cuve verte, couvercle basculant, un papier qui dépasse. Origine au sol.
        public static Mesh Bin() => Cached("poubelle", b =>
        {
            b.Cyl(Vector3.zero, 0.24f, 0.27f, 0.72f, Bd.Hex("3f8a4f"), 0.014f, 14);
            b.Cyl(V(0, 0.72f, 0), 0.29f, 0.29f, 0.05f, Bd.Hex("2f6a3c"), 0.012f, 14);
            b.Box(V(0, 0.82f, 0), V(0.3f, 0.12f, 0.12f), Bd.Hex("2f6a3c"), 0.01f);
            b.Box(V(0.08f, 0.8f, 0.12f), V(0.14f, 0.16f, 0.03f), White, 0.008f);
            b.Mound(V(-0.12f, 0.77f, -0.08f), 0.08f, 0.06f, Bd.Hex("e3c56a"), 0.006f);
        });

        /// Plante verte en pot, celle que personne n'arrose. Origine au sol.
        public static Mesh Plant() => Cached("plante", b =>
        {
            b.Cyl(Vector3.zero, 0.2f, 0.26f, 0.42f, Bd.Hex("c9643a"), 0.014f, 12);
            b.Cyl(V(0, 0.42f, 0), 0.27f, 0.27f, 0.04f, Bd.Hex("a8502c"), 0.01f, 12);
            b.Mound(V(0, 0.44f, 0), 0.24f, 0.05f, Bd.Hex("5a3a22"));
            var leaf = Bd.Hex("4f9a3a");
            for (int i = 0; i < 7; i++)
            {
                float a = i * Mathf.PI * 2f / 7f, r = 0.16f + 0.05f * (i % 2);
                b.Mound(V(Mathf.Cos(a) * r, 0.6f + 0.18f * (i % 3), Mathf.Sin(a) * r), 0.15f, 0.22f, i % 2 == 0 ? leaf : leaf.Lighten(0.15f), 0.008f, 8);
            }
            b.Mound(V(0, 0.95f, 0), 0.16f, 0.24f, leaf.Darken(0.1f), 0.008f, 8);
        });

        /// Sapin de Noël du repas de décembre : trois étages de cônes, boules et étoile, dans un seau rouge.
        public static Mesh XmasTree() => Cached("sapin", b =>
        {
            b.Cyl(Vector3.zero, 0.26f, 0.3f, 0.36f, Bd.Hex("c8322e"), 0.014f, 12);
            b.Cyl(V(0, 0.36f, 0), 0.07f, 0.07f, 0.2f, Bd.Hex("6b4426"), 0.006f, 8);
            var green = Bd.Hex("2f8a3e");
            float[] baseY = { 0.5f, 1.05f, 1.55f }; float[] rad = { 0.62f, 0.48f, 0.33f }; float[] hgt = { 0.8f, 0.7f, 0.62f };
            for (int i = 0; i < 3; i++) b.Cyl(V(0, baseY[i], 0), rad[i], 0.02f, hgt[i], i % 2 == 0 ? green : green.Lighten(0.08f), 0.014f, 12);
            var balls = new[] { Bd.Hex("e8433a"), Bd.Hex("ffcf33"), Bd.Hex("3a7fe6"), Bd.Hex("f2f2f2") };
            for (int i = 0; i < 14; i++)
            {
                int tier = i % 3; float t = 0.25f + 0.2f * ((i / 3) % 3);
                float y = baseY[tier] + hgt[tier] * t, r = rad[tier] * (1f - t) + 0.03f;
                float a = i * 2.39996f;
                b.Box(V(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), V(0.09f, 0.09f, 0.09f), balls[i % balls.Length], 0.005f);
            }
            b.Box(V(0, 2.22f, 0), V(0.2f, 0.2f, 0.06f), Bd.Yellow, 0.008f);
            b.Box(V(0, 2.22f, 0), V(0.06f, 0.2f, 0.2f), Bd.Yellow, 0.008f);
        });

        /// Paquet cadeau au pied du sapin (variant 0..2 : couleur du papier).
        public static Mesh Present(int variant) => Cached("cadeau" + variant, b =>
        {
            var paper = new[] { Bd.Hex("e8433a"), Bd.Hex("3a7fe6"), Bd.Hex("4fb04a") }[variant % 3];
            var ribbon = variant % 3 == 0 ? Bd.Hex("ffcf33") : Bd.Hex("f5f0e6");
            float w = 0.3f + 0.06f * variant, h = 0.22f + 0.05f * (variant % 2);
            b.Box(V(0, h / 2f, 0), V(w, h, w * 0.85f), paper, 0.01f);
            b.Box(V(0, h / 2f, 0), V(0.05f, h + 0.01f, w * 0.85f + 0.01f), ribbon);
            b.Box(V(0, h / 2f, 0), V(w + 0.01f, h + 0.01f, 0.05f), ribbon);
            b.Box(V(0, h + 0.04f, 0), V(0.14f, 0.07f, 0.05f), ribbon, 0.004f);
        });

        /// Guirlande de Noël accrochée au mur, en festons : longueur le long de x, origine au milieu, en haut.
        public static Mesh Garland(float length) => Cached("guirlande" + length.ToString("0.0"), b =>
        {
            var tinsel = new[] { Bd.Hex("2f8a3e"), Bd.Hex("e8433a"), Bd.Hex("ffcf33") };
            int swags = Mathf.Max(1, Mathf.RoundToInt(length / 1.6f));
            float swag = length / swags;
            int n = Mathf.RoundToInt(length / 0.07f);
            for (int i = 0; i <= n; i++)
            {
                float x = -length / 2f + length * i / n;
                float u = Mathf.Repeat((x + length / 2f) / swag, 1f);
                float y = -0.32f * 4f * u * (1f - u);
                int k = Mathf.FloorToInt((x + length / 2f) / swag);
                b.Box(V(x, y, 0), V(0.1f, 0.1f, 0.06f), tinsel[k % tinsel.Length]);
            }
            for (int k = 0; k <= swags; k++)
            {
                float x = -length / 2f + k * swag;
                b.Box(V(x, -0.08f, 0.02f), V(0.13f, 0.13f, 0.08f), Bd.Hex("e8433a"), 0.006f);
                b.Box(V(x, -0.2f, 0.02f), V(0.05f, 0.16f, 0.05f), Bd.Hex("ffcf33"));
            }
        });

        /// Restes tombés par terre : quignon de pain, gobelet renversé, fourchette, serviette en papier.
        public static Mesh Debris(int variant) => Cached("debris" + variant, b =>
        {
            switch (variant % 4)
            {
                case 0: b.Mound(Vector3.zero, 0.09f, 0.06f, Bd.Hex("d9a45a"), 0.008f, 8); break;
                case 1:
                    b.origin = Matrix4x4.TRS(V(0, 0.05f, 0), Quaternion.Euler(0, 0, 90), Vector3.one);
                    b.Cyl(V(0, -0.06f, 0), 0.045f, 0.055f, 0.12f, Bd.Hex("e8f4f8"), 0.006f, 10);
                    b.origin = Matrix4x4.identity;
                    b.Mound(V(0.12f, 0, 0.03f), 0.12f, 0.004f, Bd.Hex("bfe3f0"));
                    break;
                case 2: b.Box(V(0, 0.006f, 0), V(0.2f, 0.012f, 0.025f), Inox, 0.004f); b.Box(V(0.11f, 0.006f, 0), V(0.05f, 0.012f, 0.05f), Inox, 0.004f); break;
                default: b.Box(V(0, 0.004f, 0), V(0.18f, 0.008f, 0.18f), White, 0.005f); break;
            }
        });

        /// Bout de banc de cantine, rose comme le chant des tables, sur pieds de métal : assise à 1 m (on
        /// l'écrase à la hauteur voulue), long de 0,96 m le long de la table (axe x). Origine au sol.
        public static Mesh Stool() => Cached("banc", b =>
        {
            var leg = Bd.Hex("8f9aa3"); var pink = Bd.Hex("d9718d");
            foreach (var x in new[] { -0.38f, 0.38f })
            {
                b.Box(V(x, 0.46f, 0), V(0.05f, 0.92f, 0.05f), leg, 0.006f);
                b.Box(V(x, 0.06f, 0), V(0.06f, 0.06f, 0.3f), leg, 0.006f);
            }
            b.Box(V(0, 0.96f, 0), V(0.96f, 0.08f, 0.34f), pink, 0.014f);
        });

        public static Mesh TrayStack() => Cached("tray_stack", b =>
        {
            for (int i = 0; i < 5; i++) b.Box(V(0.01f * (i % 2), 0.025f + i * 0.05f, 0), V(0.8f, 0.04f, 0.54f), TrayColors[i % 3], 0.012f);
        });

        /// Paquet cadeau (carton de bûches) : cube coloré et ruban jaune.
        public static Mesh GiftBox(Color color) => Cached("gift" + color, b =>
        {
            b.Box(V(0, 0.12f, 0), V(0.34f, 0.24f, 0.3f), color, 0.012f);
            b.Box(V(0, 0.12f, 0), V(0.36f, 0.25f, 0.06f), Bd.Hex("f2c230"));
            b.Box(V(0, 0.12f, 0), V(0.06f, 0.25f, 0.32f), Bd.Hex("f2c230"));
        });

        // --- Chariot ------------------------------------------------------------------

        /// Chariot de service en inox avec son bac plein. Origine au sol, au centre de la case ; poignée côté -X.
        public static Mesh Cart(Color food) => Cached("cart" + food, b =>
        {
            float w = 0.92f, d = 0.62f;
            foreach (var sx in new[] { -1f, 1f })
                foreach (var sz in new[] { -1f, 1f })
                {
                    var corner = V(sx * (w / 2f - 0.05f), 0, sz * (d / 2f - 0.05f));
                    b.Cyl(corner, 0.07f, 0.07f, 0.1f, Bd.Hex("2b2b33"), 0f, 8);
                    b.Box(corner + V(0, 0.5f, 0), V(0.055f, 0.8f, 0.055f), InoxDark, 0.012f);
                }
            b.Box(V(0, 0.3f, 0), V(w, 0.05f, d), Inox, 0.014f);
            for (int i = 0; i < 3; i++) b.Cyl(V(-0.2f + 0.3f * (i % 2), 0.325f, -0.08f + 0.16f * (i / 2)), 0.12f, 0.15f, 0.1f, White, 0.01f, 10);
            b.Box(V(0, 0.82f, 0), V(w + 0.04f, 0.26f, d + 0.04f), Inox, 0.018f);
            b.Box(V(0, 0.955f, 0), V(w - 0.08f, 0.012f, d - 0.08f), food);
            b.Mound(V(-0.18f, 0.955f, 0.05f), 0.17f, 0.12f, food.Lighten(0.12f));
            b.Mound(V(0.18f, 0.955f, -0.06f), 0.14f, 0.1f, food.Lighten(0.06f));
            b.Mound(V(0.05f, 0.955f, 0.14f), 0.09f, 0.07f, food.Darken(0.08f));
            foreach (var sz in new[] { -1f, 1f }) b.Box(V(0, 0.82f, sz * (d / 2f + 0.025f)), V(w - 0.2f, 0.14f, 0.012f), food.Darken(0.12f), 0.008f);
            b.Cyl(V(0.3f, 0.95f, 0.12f), 0.018f, 0.018f, 0.34f, InoxDark, 0.008f, 6);
            b.Cyl(V(0.3f, 1.29f, 0.12f), 0.035f, 0.035f, 0.03f, Bd.Hex("2b2b33"), 0f, 6);
            b.Box(V(-w / 2f - 0.1f, 1.0f, 0), V(0.05f, 0.05f, d), InoxDark, 0.012f);
            foreach (var sz in new[] { -1f, 1f }) b.Box(V(-w / 2f - 0.05f, 0.96f, sz * (d / 2f - 0.04f)), V(0.14f, 0.04f, 0.04f), InoxDark, 0.008f);
        });

        // --- Lavabo -------------------------------------------------------------------

        /// Panneau de faïence verte derrière le lavabo. Origine au sol, au centre de la case du mur ; +Z vers la salle.
        public static Mesh SinkPanel(float height) => Cached("sink_panel" + height.ToString("0.00"), b =>
        {
            b.Box(V(0, 0.15f + height / 2f, -0.12f), V(0.98f, height, 0.06f), Bd.Hex("3f9a6a"), 0.016f);
            int rows = (int)(height / 0.45f);
            for (int i = 0; i < rows; i++) b.Box(V(0, 0.15f + height * (i + 1) / (rows + 1), -0.088f), V(0.94f, 0.012f, 0.008f), Bd.Hex("2f7a52"));
            for (int i = 0; i < 2; i++) b.Box(V(-0.16f + i * 0.32f, 0.15f + height / 2f, -0.088f), V(0.012f, height - 0.1f, 0.008f), Bd.Hex("2f7a52"));
        });

        /// Lavabo avec son robinet. Origine au sol, au centre de la case du mur ; +Z vers la salle.
        public static Mesh Sink() => Cached("sink", b =>
        {
            b.Box(V(0, 0.36f, 0.1f), V(0.24f, 0.72f, 0.24f), White, 0.014f);
            b.Box(V(0, 0.8f, 0.14f), V(0.84f, 0.2f, 0.52f), White, 0.018f);
            b.Box(V(0, 0.903f, 0.16f), V(0.7f, 0.008f, 0.36f), Bd.Hex("6fc3ea"));
            b.Cyl(V(0, 0.9f, -0.04f), 0.04f, 0.04f, 0.34f, Inox, 0.012f, 8);
            b.Box(V(0, 1.24f, 0.07f), V(0.07f, 0.06f, 0.28f), Inox, 0.012f);
            b.Box(V(0, 1.17f, 0.18f), V(0.06f, 0.1f, 0.06f), Inox, 0.01f);
            b.Cyl(V(-0.2f, 0.9f, -0.04f), 0.045f, 0.045f, 0.09f, Bd.Hex("e23b30"), 0.01f, 8);
            b.Cyl(V(0.2f, 0.9f, -0.04f), 0.045f, 0.045f, 0.09f, Bd.Hex("2f7fe6"), 0.01f, 8);
            b.Box(V(0, 1.02f, 0.18f), V(0.03f, 0.22f, 0.03f), Bd.Hex("9fdcf5"));
        });

        // --- Mobilier mural -------------------------------------------------------------

        /// Rail de portemanteau en bois avec ses patères. Origine au milieu du rail, +Z vers la salle.
        public static Mesh CoatRail(float length, int pegs) => Cached("rail" + length + "_" + pegs, b =>
        {
            b.Box(Vector3.zero, V(length, 0.12f, 0.04f), Wood, 0.014f);
            for (int i = 0; i < pegs; i++) b.Box(V(-length / 2f + length * (i + 0.5f) / pegs, -0.01f, 0.06f), V(0.04f, 0.04f, 0.1f), InoxDark, 0.008f);
        });

        /// Élément de comptoir de self : façade turquoise, dessus inox. Origine au sol.
        public static Mesh Counter(float height) => Cached("counter" + height, b =>
        {
            b.Box(V(0, height / 2f, 0), V(1f, height, 1f), Bd.Hex("4fb3ad"));
            b.Box(V(0, 0.09f, 0), V(1.02f, 0.18f, 1.02f), Bd.Hex("2f6f6e"));
            b.Box(V(0, height + 0.03f, 0), V(1.08f, 0.06f, 1.08f), Inox);
        });

        /// Barre murale de cuisine avec louches, écumoires et poêles pendues. Origine au milieu de la barre.
        public static Mesh UtensilRail(float length) => Cached("ustensiles" + length, b =>
        {
            b.Box(V(0, 0, 0.05f), V(length, 0.04f, 0.04f), InoxDark, 0.01f);
            int n = Mathf.Max(3, (int)(length / 0.22f));
            for (int i = 0; i < n; i++)
            {
                float x = -length / 2f + length * (i + 0.5f) / n;
                switch (i % 4)
                {
                    case 0: case 2:
                        b.Box(V(x, -0.2f, 0.07f), V(0.025f, 0.38f, 0.02f), Inox, 0.006f);
                        b.Cyl(V(x, -0.46f, 0.11f), 0.07f, 0.08f, 0.06f, i % 4 == 0 ? Inox : InoxDark, 0.01f, 8);
                        break;
                    case 1:
                        b.Box(V(x, -0.14f, 0.07f), V(0.03f, 0.26f, 0.02f), Bd.Hex("2b2b33"));
                        b.Cyl(V(x, -0.46f, 0.2f), 0.15f, 0.15f, 0.04f, Bd.Hex("2b2b33"), 0.012f, 12);
                        break;
                    default:
                        b.Box(V(x, -0.12f, 0.07f), V(0.03f, 0.22f, 0.02f), Bd.Hex("8a5a2b"));
                        b.Cyl(V(x, -0.4f, 0.17f), 0.12f, 0.12f, 0.05f, Bd.Hex("c8763a"), 0.012f, 12);
                        break;
                }
            }
        });

        /// Étagère murale de cuisine avec casseroles. Origine au milieu, +Z vers la pièce.
        public static Mesh Shelf(float length) => Cached("shelf" + length, b =>
        {
            b.Box(V(0, 0, 0.12f), V(length, 0.05f, 0.3f), Inox, 0.012f);
            int n = (int)(length / 0.6f);
            for (int i = 0; i < n; i++)
            {
                float x = -length / 2f + length * (i + 0.5f) / n;
                if (i % 3 == 0)
                {
                    b.Cyl(V(x, 0.025f, 0.12f), 0.16f, 0.16f, 0.2f, Bd.Hex("b9482f"), 0.012f, 10);
                    b.Box(V(x, 0.24f, 0.12f), V(0.36f, 0.03f, 0.06f), Bd.Hex("2b2b33"));
                }
                else if (i % 3 == 1) b.Cyl(V(x, 0.025f, 0.12f), 0.13f, 0.15f, 0.28f, InoxDark, 0.012f, 10);
                else for (int k = 0; k < 3; k++) b.Cyl(V(x, 0.025f + k * 0.035f, 0.12f), 0.12f, 0.16f, 0.028f, White, k == 0 ? 0.01f : 0f, 10);
            }
        });

        /// Tas de nourriture dans un bac (purée, tripes) : quatre petits monticules.
        public static Mesh TubFood(Color col, System.Func<float, float, float> rand)
        {
            var b = new Builder();
            for (int i = 0; i < 4; i++) b.Mound(V(-0.6f + i * 0.4f, 0, rand(-0.15f, 0.15f)), rand(0.16f, 0.24f), rand(0.1f, 0.18f), col.Lighten(0.1f * (i % 2)));
            return b.Commit("bac");
        }
    }
}
