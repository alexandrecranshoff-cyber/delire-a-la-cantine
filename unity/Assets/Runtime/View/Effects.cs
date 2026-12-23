using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Cantine.View
{
    /// Toujours face à la caméra.
    public sealed class Billboard : MonoBehaviour
    {
        public float roll;
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation * Quaternion.Euler(0, 180, roll);
        }
    }

    /// Effets de BD (portage de effects.gd) : projectiles qui volent, onomatopées, taches au sol, bulles,
    /// chiffres de dégâts, nuages de poussière.
    public sealed class Effects : MonoBehaviour
    {
        /// Projectile -> onomatopée, tache au sol, couleur de la tache.
        static readonly Dictionary<string, (string sound, string stain, Color color)> Impacts = new Dictionary<string, (string, string, Color)>
        {
            ["2"] = ("bloup", "tache_creme", new Color(0.6f, 0.85f, 1f, 0.8f)),
            ["3"] = ("floc", "tache_marron", new Color(0.75f, 0.8f, 0.85f)),
            ["4"] = ("splatch", "tache_verte", Color.white),
            ["5"] = ("floc", "tache_marron", new Color(1f, 0.8f, 0.5f)),
            ["6"] = ("schlurp", "tache_creme", Color.white),
            ["7"] = ("paf", "tache_marron", new Color(1f, 0.9f, 0.8f)),
            ["8"] = ("splatch", "tache_marron", Color.white),
            ["9"] = ("schlurp", "tache_creme", new Color(1f, 0.95f, 0.7f)),
            ["10"] = ("splatch", "tache_orange", Color.white),
            ["11"] = ("paf", "tache_creme", new Color(1f, 0.8f, 0.9f)),
            ["12"] = ("schlurp", "tache_verte", Color.white),
            ["robinet"] = ("bloup", "tache_creme", new Color(0.6f, 0.85f, 1f, 0.7f)),
            ["poisson"] = ("paf", "tache_creme", new Color(1f, 0.85f, 0.5f)),
            ["epinards"] = ("splatch", "tache_verte", new Color(0.6f, 0.8f, 0.5f)),
            ["semoule"] = ("floc", "tache_creme", new Color(1f, 0.95f, 0.6f)),
            ["brandade"] = ("schlurp", "tache_creme", Color.white),
            ["dinde"] = ("paf", "tache_marron", new Color(1f, 0.85f, 0.7f)),
            ["buche"] = ("splatch", "tache_marron", new Color(0.7f, 0.5f, 0.4f)),
        };
        const int MaxFloorStains = 70;

        public float camAngle = 45f;
        readonly List<GameObject> floorStains = new List<GameObject>();

        public static (string sound, string stain, Color color) ImpactInfo(string projectile) =>
            Impacts.TryGetValue(projectile, out var i) ? i : Impacts["7"];

        /// Dessin tourné vers la caméra, `height` mètres de haut ; `onTop` : par-dessus le décor.
        GameObject Sprite(string family, string name, float height, bool onTop = true, int queue = 3100)
        {
            var tex = Art.Texture(family, name);
            float w = tex != null ? height * tex.width / (float)tex.height : height;
            var holder = new GameObject(name);
            holder.transform.SetParent(transform, false);
            holder.AddComponent<Billboard>();
            var q = MeshKit.Place(MeshKit.QuadXY, new Material(Mats.Sprite(tex)), holder.transform, Vector3.zero, Quaternion.identity, new Vector3(w, height, 1), false, "dessin");
            var m = q.GetComponent<Renderer>().sharedMaterial;
            m.SetFloat("_ZTest", onTop ? 8 : 4);
            m.renderQueue = queue;
            return holder;
        }

        static Material MatOf(GameObject holder) => holder.GetComponentInChildren<Renderer>().sharedMaterial;

        /// Le projectile vole en cloche du tireur à sa cible. Attend l'arrivée.
        public IEnumerator ThrowProjectile(string projectile, Vector3 from, Vector3 to, float time)
        {
            var s = Sprite("Projectiles", "projectile_" + projectile, 0.75f, true, 3110);
            // Les projectiles sont dessinés filant vers la droite de l'écran.
            float a = camAngle * Mathf.Deg2Rad;
            var right = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            bool flip = Vector3.Dot(to - from, right) < 0f;
            var quad = s.transform.GetChild(0);
            if (flip) quad.localScale = Vector3.Scale(quad.localScale, new Vector3(-1, 1, 1));
            var bb = s.GetComponent<Billboard>();
            float arc = Mathf.Clamp(Vector3.Distance(from, to) * 0.22f, 0.6f, 2.6f);
            float nextDot = 0.08f;
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = t / time;
                s.transform.position = Vector3.Lerp(from, to, k) + new Vector3(0, Mathf.Sin(k * Mathf.PI) * arc, 0);
                bb.roll = (flip ? -1f : 1f) * (0.5f - k) * 0.9f * Mathf.Rad2Deg;
                // Traînée en pointillés, comme les trajectoires dessinées en BD.
                while (k >= nextDot)
                {
                    TrailDot(Vector3.Lerp(from, to, nextDot) + new Vector3(0, Mathf.Sin(nextDot * Mathf.PI) * arc, 0));
                    nextDot += 0.09f;
                }
                yield return null;
            }
            Destroy(s);
        }

        static Mesh dotMesh;
        void TrailDot(Vector3 pos)
        {
            if (dotMesh == null) { var b = new Props.Builder(); b.Cyl(new Vector3(0, -0.045f, 0), 0.045f, 0.045f, 0.09f, Color.white, 0, 8); dotMesh = b.Commit("point"); }
            var dot = MeshKit.Place(dotMesh, Mats.Flat(Bd.Ink, true), transform, pos, Quaternion.identity, Vector3.one, false, "point");
            StartCoroutine(ShrinkAndDie(dot, 0.35f, 0.3f));
        }

        IEnumerator ShrinkAndDie(GameObject go, float wait, float time)
        {
            yield return new WaitForSeconds(wait);
            for (float t = 0; t < time; t += Time.deltaTime) { go.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.01f, t / time); yield return null; }
            Destroy(go);
        }

        /// Onomatopée dessinée qui surgit puis s'efface.
        public void Onomatopoeia(string name, Vector3 pos, float size = 1.5f) => StartCoroutine(OnomatopoeiaRun(name, pos, size));

        IEnumerator OnomatopoeiaRun(string name, Vector3 pos, float size)
        {
            var s = Sprite("Fx", name, size, true, 3120);
            s.transform.position = pos;
            s.GetComponent<Billboard>().roll = Random.Range(-0.2f, 0.2f) * Mathf.Rad2Deg;
            var m = MatOf(s);
            for (float t = 0; t < 0.16f; t += Time.deltaTime) { s.transform.localScale = Vector3.one * Mathf.LerpUnclamped(0.2f, 1f, Tween.BackOut(t / 0.16f)); yield return null; }
            s.transform.localScale = Vector3.one;
            yield return new WaitForSeconds(0.55f);
            for (float t = 0; t < 0.25f; t += Time.deltaTime)
            {
                m.SetColor("_BaseColor", new Color(1, 1, 1, 1f - t / 0.25f));
                s.transform.position = pos + new Vector3(0, 0.6f * t / 0.25f, 0);
                yield return null;
            }
            Destroy(s);
        }

        /// Tache qui reste par terre jusqu'à la fin du service.
        public void FloorStain(string name, Vector3 cellPos, Color color) => StartCoroutine(FloorStainRun(name, cellPos, color));

        IEnumerator FloorStainRun(string name, Vector3 cellPos, Color color)
        {
            var tex = Art.Texture("Fx", name);
            if (tex == null) yield break;
            float size = Random.Range(0.8f, 1.15f);
            var mat = new Material(Mats.Sprite(tex));
            mat.SetColor("_BaseColor", new Color(color.r, color.g, color.b, 0.92f));
            mat.renderQueue = 2990;
            var pos = cellPos + new Vector3(Random.Range(-0.2f, 0.2f), 0.012f + 0.0004f * floorStains.Count, Random.Range(-0.2f, 0.2f));
            var go = MeshKit.Place(MeshKit.PlaneXZ, mat, transform, pos, Quaternion.Euler(0, Random.Range(0f, 360f), 0), Vector3.one * size * 0.1f, false, "tache");
            floorStains.Add(go);
            if (floorStains.Count > MaxFloorStains) { Destroy(floorStains[0]); floorStains.RemoveAt(0); }
            for (float t = 0; t < 0.18f; t += Time.deltaTime) { go.transform.localScale = Vector3.one * size * Mathf.LerpUnclamped(0.1f, 1f, Tween.BackOut(t / 0.18f)); yield return null; }
            go.transform.localScale = new Vector3(size, 1, size * tex.height / (float)tex.width);
        }

        /// Bulle de BD au-dessus d'une tête. `kind` : "ovale" (parole), "cri", "pensee".
        public void Bubble(string text, Vector3 pos, string kind = "ovale", float time = 1.4f, Color? color = null) => StartCoroutine(BubbleRun(text, pos, kind, time, color ?? Bd.Ink));

        IEnumerator BubbleRun(string text, Vector3 pos, string kind, float time, Color color)
        {
            var holder = new GameObject("bulle").transform;
            holder.SetParent(transform, false);
            holder.position = pos + new Vector3(0, 0.55f, 0);
            float width = Mathf.Clamp(0.5f + 0.2f * text.Length, 1.5f, 4.2f);
            var s = Sprite("Fx", "bulle_" + kind, 1f, true, 3130);
            s.transform.SetParent(holder, false);
            var tex = Art.Texture("Fx", "bulle_" + kind);
            if (tex != null)
            {
                var quad = s.transform.GetChild(0);
                quad.localScale = new Vector3(width, kind != "cri" ? 1.1f : 1.45f, 1);
            }
            var label = Text3D.Create(holder, text, new Vector3(0, kind != "cri" ? 0.07f : 0.02f, 0), color, 0.37f, 0f, true, true, 70);
            holder.localScale = Vector3.one * 0.1f;
            for (float t = 0; t < 0.18f; t += Time.deltaTime) { holder.localScale = Vector3.one * Mathf.LerpUnclamped(0.1f, 1f, Tween.BackOut(t / 0.18f)); yield return null; }
            holder.localScale = Vector3.one;
            yield return new WaitForSeconds(time);
            for (float t = 0; t < 0.15f; t += Time.deltaTime) { holder.localScale = Vector3.one * Mathf.Lerp(1f, 0.01f, t / 0.15f); yield return null; }
            Destroy(holder.gameObject);
        }

        /// Chiffre qui s'envole (points de moral perdus).
        public void FloatingText(string text, Vector3 pos, Color color, int size = 84) => StartCoroutine(FloatingRun(text, pos, color, size));

        IEnumerator FloatingRun(string text, Vector3 pos, Color color, int size)
        {
            var l = Text3D.Create(transform, text, pos, color, size * 0.007f * 0.75f, 0.14f, true, true, 80);
            for (float t = 0; t < 1f; t += Time.deltaTime)
            {
                float k = 1f - Mathf.Pow(1f - t, 3);
                l.transform.position = pos + new Vector3(0, 1.2f * k, 0);
                if (t > 0.6f) l.SetAlpha(1f - (t - 0.6f) / 0.4f);
                yield return null;
            }
            Destroy(l.gameObject);
        }

        /// Petit nuage de poussière (course, chute).
        public void Puff(Vector3 pos, float size = 0.8f) => StartCoroutine(PuffRun(pos, size));

        IEnumerator PuffRun(Vector3 pos, float size)
        {
            var s = Sprite("Fx", "nuage", size, false, 3050);
            s.transform.position = pos + new Vector3(0, size * 0.4f, 0);
            var m = MatOf(s);
            for (float t = 0; t < 0.35f; t += Time.deltaTime)
            {
                s.transform.localScale = Vector3.one * Mathf.Lerp(1f, 1.5f, t / 0.35f);
                m.SetColor("_BaseColor", new Color(1, 1, 1, 0.9f * (1f - t / 0.35f)));
                yield return null;
            }
            Destroy(s);
        }
    }
}
