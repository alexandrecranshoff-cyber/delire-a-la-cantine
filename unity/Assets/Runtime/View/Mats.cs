using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cantine.View
{
    /// Matériaux du décor, tous en rendu BD (Cantine/Toon) ou en aplat (Overlay, Sprite), mis en cache.
    public static class Mats
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Shader toon, overlay, sprite;
        static Shader Toon => toon ? toon : toon = Shader.Find("Cantine/Toon");
        static Shader OverlayShader => overlay ? overlay : overlay = Shader.Find("Cantine/Overlay");
        static Shader SpriteShader => sprite ? sprite : sprite = Shader.Find("Cantine/Sprite");

        static Material Cached(string key, System.Func<Material> make)
        {
            if (!cache.TryGetValue(key, out var m) || m == null) cache[key] = m = make();
            return m;
        }

        static Material NewToon(bool outline = false)
        {
            var m = new Material(Toon);
            m.SetFloat("_OutlineWidth", outline ? 0.012f : 0f);
            return m;
        }

        /// Aplat de couleur éclairé en deux tons ; `unshaded` : couleur franche, sans lumière.
        public static Material Flat(Color c, bool unshaded = false) => Cached("flat" + c + unshaded, () =>
        {
            var m = NewToon();
            m.SetColor("_BaseColor", c);
            if (unshaded) { m.EnableKeyword("_UNLIT"); m.SetFloat("_Unlit", 1); }
            return m;
        });

        /// Texture plaquée dans le monde (carrelage, murs, inox) : `scale` répétitions par mètre.
        public static Material Tiled(Texture2D tex, Vector3 scale, Vector3 offset = default) => Cached("tiled" + (tex ? tex.name : "") + scale + offset, () =>
        {
            var m = NewToon();
            m.SetTexture("_BaseMap", tex);
            m.EnableKeyword("_WORLD_UV"); m.SetFloat("_WorldUV", 1);
            m.SetVector("_WorldScale", scale);
            m.SetVector("_WorldOffset", offset);
            if (tex) { tex.wrapMode = TextureWrapMode.Repeat; tex.anisoLevel = 8; }
            return m;
        });

        /// Texture posée par les coordonnées du maillage (dessus de table, portes).
        public static Material Textured(Texture2D tex, bool twoSided = false) => Cached("tex" + (tex ? tex.name : "") + twoSided, () =>
        {
            var m = NewToon();
            m.SetTexture("_BaseMap", tex);
            if (twoSided) m.SetFloat("_Cull", (float)CullMode.Off);
            if (tex) tex.anisoLevel = 8;
            return m;
        });

        /// Objets modelés par le code : couleur par sommet, l'encre fait partie du maillage.
        public static Material VertexColor => Cached("vertex", () =>
        {
            var m = NewToon();
            m.EnableKeyword("_VERTEX_COLOR"); m.SetFloat("_VertexColor", 1);
            return m;
        });

        /// Aplat transparent sans lumière (ombres dessinées, flaques, marques au sol).
        public static Material Transparent(Color c, Texture2D tex = null) => Cached("transp" + c + (tex ? tex.GetHashCode().ToString() : ""), () =>
        {
            var m = new Material(OverlayShader);
            m.SetColor("_BaseColor", c);
            if (tex) m.SetTexture("_BaseMap", tex);
            return m;
        });

        /// Dessin plat (décor mural, projectiles, bulles) avec sa transparence.
        public static Material Sprite(Texture2D tex, bool twoSided = true) => Cached("sprite" + (tex ? tex.GetHashCode().ToString() : "") + twoSided, () =>
        {
            var m = new Material(SpriteShader);
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Cull", twoSided ? 0 : 2);
            if (tex) { tex.wrapMode = TextureWrapMode.Clamp; tex.anisoLevel = 4; }
            return m;
        });

        /// Dégradé radial (taches de graisse, ombre ronde) : opaque au centre, transparent au bord.
        public static Texture2D Radial(Color inner, Color outer, float midAt = -1f, Color mid = default, int size = 64, float edge = 1f)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                    d = Mathf.Clamp01(d / edge);
                    Color c;
                    if (midAt > 0 && d < midAt) c = Color.Lerp(inner, mid, d / midAt);
                    else if (midAt > 0) c = Color.Lerp(mid, outer, (d - midAt) / (1 - midAt));
                    else c = Color.Lerp(inner, outer, d);
                    px[y * size + x] = c;
                }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        /// Dégradé linéaire vertical (ombre au pied des murs).
        public static Texture2D Linear(Color from, Color to, int h = 32)
        {
            var t = new Texture2D(4, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++) for (int x = 0; x < 4; x++) t.SetPixel(x, y, Color.Lerp(from, to, y / (h - 1f)));
            t.Apply();
            return t;
        }
    }
}
