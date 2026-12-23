using UnityEngine;

namespace Cantine.View
{
    /// Texte dans la scène, tourné vers la caméra, avec un contour à l'encre (équivalent du Label3D de Godot) :
    /// huit copies décalées en encre derrière le texte, puis le texte en couleur.
    public sealed class Text3D : MonoBehaviour
    {
        TextMesh front;
        readonly TextMesh[] back = new TextMesh[8];
        Material frontMat, backMat;
        float outline;
        public bool billboard = true;

        public static Text3D Create(Transform parent, string text, Vector3 localPos, Color color, float height, float outlineFrac = 0.14f, bool title = true, bool alwaysOnTop = true, int order = 0)
        {
            var go = new GameObject("texte");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<Text3D>();
            t.Init(title ? Bd.TitleFont : Bd.HandFont, height, outlineFrac, alwaysOnTop, order);
            t.Set(text, color);
            return t;
        }

        void Init(Font font, float height, float outlineFrac, bool onTop, int order)
        {
            var shader = Shader.Find("Cantine/Text");
            frontMat = new Material(shader) { mainTexture = font.material.mainTexture, renderQueue = 4000 + order * 2 + 1 };
            backMat = new Material(shader) { mainTexture = font.material.mainTexture, renderQueue = 4000 + order * 2 };
            frontMat.SetFloat("_ZTest", onTop ? 8 : 4); backMat.SetFloat("_ZTest", onTop ? 8 : 4);
            backMat.color = Bd.Ink;
            const int size = 96;
            float charSize = height / (size * 0.1f) * 1.25f;
            outline = height * outlineFrac;
            TextMesh Make(string n, Material m)
            {
                var g = new GameObject(n);
                g.transform.SetParent(transform, false);
                var tm = g.AddComponent<TextMesh>();
                tm.font = font; tm.fontSize = size; tm.characterSize = charSize;
                tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
                var mr = g.GetComponent<MeshRenderer>();
                mr.sharedMaterial = m;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return tm;
            }
            for (int i = 0; i < 8; i++)
            {
                back[i] = Make("encre", backMat);
                float a = i * Mathf.PI / 4f;
                back[i].transform.localPosition = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0.001f) * outline;
            }
            front = Make("lettres", frontMat);
        }

        public void Set(string text, Color color)
        {
            front.text = text; front.color = Color.white;
            frontMat.color = color;
            foreach (var b in back) { b.text = text; b.color = Color.white; }
        }

        public void SetColor(Color c) => frontMat.color = c;
        public void SetAlpha(float a)
        {
            var c = frontMat.color; c.a = a; frontMat.color = c;
            var k = backMat.color; k.a = a; backMat.color = k;
        }

        void LateUpdate()
        {
            if (!billboard) return;
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }
}
