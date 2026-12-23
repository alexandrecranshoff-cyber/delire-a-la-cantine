using System.Collections.Generic;
using UnityEngine;

namespace Cantine.Ui
{
    /// Curseurs de visée dessinés à la volée, au trait BD (portage de cursors.gd), sans fichier image.
    public static class Cursors
    {
        public enum Kind { Default, Aim, Water, Blocked }

        const int Size = 48, Samples = 4;
        const float OutlineW = 2f;
        static readonly Color Ink = new Color32(0x1a, 0x14, 0x10, 255);
        static readonly Color AimColor = new Color32(0xe8, 0x32, 0x1e, 255);
        static readonly Color WaterColor = new Color32(0x2f, 0x7f, 0xe6, 255);
        static readonly Color BlockedColor = new Color32(0x9a, 0x9a, 0x9a, 255);
        static readonly Color SlashColor = new Color32(0xb3, 0x26, 0x1e, 255);
        static readonly Dictionary<Kind, Texture2D> images = new Dictionary<Kind, Texture2D>();
        static Kind current = Kind.Default;

        public static void Apply(Kind kind)
        {
            if (kind == current) return;
            current = kind;
            if (kind == Kind.Default) { Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto); return; }
            if (!images.TryGetValue(kind, out var tex)) images[kind] = tex = Make(kind);
            Cursor.SetCursor(tex, new Vector2(Size / 2f, Size / 2f), CursorMode.Auto);
        }

        static Texture2D Make(Kind kind)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { alphaIsTransparency = true };
            var main = kind == Kind.Water ? WaterColor : kind == Kind.Blocked ? BlockedColor : AimColor;
            float step = 1f / Samples;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float ink = 0, fill = 0, accent = 0;
                    for (int sy = 0; sy < Samples; sy++)
                        for (int sx = 0; sx < Samples; sx++)
                        {
                            var p = new Vector2(x + (sx + 0.5f) * step, y + (sy + 0.5f) * step) - new Vector2(Size, Size) / 2f;
                            float dMain = Sight(p, kind);
                            float dAccent = kind == Kind.Blocked ? Slash(p) : float.PositiveInfinity;
                            if (Mathf.Min(dMain, dAccent) <= OutlineW) ink++;
                            if (dMain <= 0) fill++;
                            if (dAccent <= 0) accent++;
                        }
                    float n = Samples * Samples;
                    var c = Over(new Color(Ink.r, Ink.g, Ink.b, ink / n), new Color(main.r, main.g, main.b, fill / n));
                    c = Over(c, new Color(SlashColor.r, SlashColor.g, SlashColor.b, accent / n));
                    tex.SetPixel(x, Size - 1 - y, c);
                }
            tex.Apply();
            return tex;
        }

        static float Sight(Vector2 p, Kind kind)
        {
            float d = Mathf.Abs(p.magnitude - 13f) - 2f;
            foreach (var dir in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
                d = Mathf.Min(d, Segment(p, dir * 6f, dir * 19f) - 1.6f);
            if (kind != Kind.Blocked) d = Mathf.Min(d, p.magnitude - 2.2f);
            return d;
        }

        static float Slash(Vector2 p) => Segment(p, new Vector2(-11, -11), new Vector2(11, 11)) - 2.4f;

        static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        static Color Over(Color b, Color t)
        {
            float a = t.a + b.a * (1 - t.a);
            if (a <= 0) return new Color(0, 0, 0, 0);
            var rgb = (new Vector3(t.r, t.g, t.b) * t.a + new Vector3(b.r, b.g, b.b) * b.a * (1 - t.a)) / a;
            return new Color(rgb.x, rgb.y, rgb.z, a);
        }
    }
}
