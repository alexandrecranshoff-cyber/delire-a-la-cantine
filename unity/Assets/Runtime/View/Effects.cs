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
    
        // --- Éclaboussures et étoiles ---------------------------------------------------------

        static Texture2D blobTex, starTex;
        static Texture2D[] splatTex;

        /// Pâté de BD irrégulier (bord ondulé, petite goutte détachée), cerné d'encre, comme sur la planche
        /// d'effets : trois variantes pour que deux gouttes voisines ne se ressemblent pas.
        static Texture2D Splat(int variant)
        {
            splatTex ??= new Texture2D[3];
            if (splatTex[variant] != null) return splatTex[variant];
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "pate" + variant };
            float ph = variant * 1.7f; int lobes = 5 + variant;
            var sat = new Vector2(Mathf.Cos(ph * 2.3f), Mathf.Sin(ph * 2.3f)) * 0.72f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float ang = Mathf.Atan2(dy, dx);
                    float edge = 0.62f + 0.1f * Mathf.Sin(ang * lobes + ph) + 0.05f * Mathf.Sin(ang * (lobes + 3) - ph * 2f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / edge;
                    float rs = Vector2.Distance(new Vector2(dx, dy), sat) / 0.16f;
                    float d = Mathf.Min(r, rs);
                    float a = Mathf.Clamp01((1f - d) * n * 0.3f);
                    float ink = Mathf.Clamp01((d - 0.8f) * n * 0.3f) * 0.85f;
                    float shine = r < 1f ? Mathf.Clamp01(1f - Vector2.Distance(new Vector2(dx, dy), new Vector2(-0.18f, 0.2f)) / 0.14f) : 0f;
                    var c = Color.Lerp(Color.white, new Color(0.12f, 0.1f, 0.14f), ink);
                    c = Color.Lerp(c, new Color(2f, 2f, 2f), shine * 0.7f * (1f - ink));
                    c.a = a;
                    t.SetPixel(x, y, c);
                }
            t.Apply(true);
            return splatTex[variant] = t;
        }
        readonly List<GameObject> drops = new List<GameObject>();
        const int MaxDrops = 160;

        /// Goutte de BD : disque plein, cerné d'un trait d'encre, avec un reflet.
        static Texture2D Blob()
        {
            if (blobTex != null) return blobTex;
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "goutte" };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((1f - r) * n * 0.5f);
                    float ink = Mathf.Clamp01((r - 0.84f) * n * 0.5f) * 0.85f;
                    float shine = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(dx, dy), new Vector2(-0.3f, 0.32f)) / 0.22f);
                    var c = Color.Lerp(Color.white, new Color(0.12f, 0.1f, 0.14f), ink);
                    c = Color.Lerp(c, new Color(2f, 2f, 2f), shine * 0.8f * (1f - ink));
                    c.a = a;
                    t.SetPixel(x, y, c);
                }
            t.Apply(true);
            return blobTex = t;
        }

        /// Étoile jaune cernée d'encre (personnage sonné).
        static Texture2D Star()
        {
            if (starTex != null) return starTex;
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "etoile" };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx) + Mathf.PI / 2f;
                    float edge = 0.55f + 0.4f * Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2.5f)), 3f);
                    float inside = Mathf.Clamp01((edge - r) * n * 0.5f);
                    float ink = Mathf.Clamp01((r - (edge - 0.16f)) * n * 0.5f);
                    var c = Color.Lerp(Bd.Yellow, new Color(0.12f, 0.1f, 0.14f), ink);
                    c.a = inside;
                    t.SetPixel(x, y, c);
                }
            t.Apply(true);
            return starTex = t;
        }

        // Arc de visée en pointillés, du lanceur à la cible, comme sur la maquette de l'écran de jeu.
        readonly List<GameObject> aimDots = new List<GameObject>();
        const int AimDotCount = 16;

        /// Montre l'arc (from : main du lanceur, to : corps de la cible) ; ok = tir possible (blanc) ou non (gris).
        public void AimArc(Vector3 from, Vector3 to, bool ok)
        {
            while (aimDots.Count < AimDotCount)
            {
                var d = BlobSprite(Blob(), 0.11f, Color.white, 3110);
                d.name = "visée"; d.GetComponent<Billboard>().roll = 0; aimDots.Add(d);
            }
            float dist = Vector3.Distance(new Vector3(from.x, 0, from.z), new Vector3(to.x, 0, to.z));
            float height = Mathf.Clamp(dist * 0.22f, 0.4f, 2.2f);
            var col = ok ? new Color(1f, 1f, 1f, 0.95f) : new Color(0.55f, 0.55f, 0.6f, 0.7f);
            for (int i = 0; i < AimDotCount; i++)
            {
                // Les points défilent doucement vers la cible.
                float t = (i + Mathf.Repeat(Time.unscaledTime * 1.5f, 1f)) / AimDotCount;
                var p = Vector3.Lerp(from, to, t) + Vector3.up * (4f * height * t * (1f - t));
                var d = aimDots[i];
                d.SetActive(true);
                d.transform.position = p;
                float sz = Mathf.Lerp(0.1f, 0.17f, t);
                d.transform.GetChild(0).localScale = new Vector3(sz, sz, 1);
                d.transform.GetChild(0).GetComponent<Renderer>().sharedMaterial.SetColor("_BaseColor", col);
            }
        }

        public void HideAimArc() { foreach (var d in aimDots) if (d != null) d.SetActive(false); }

        GameObject BlobSprite(Texture2D tex, float size, Color col, int queue = 3105)
        {
            var holder = new GameObject("goutte");
            holder.transform.SetParent(transform, false);
            holder.AddComponent<Billboard>().roll = Random.value * 360f;
            var q = MeshKit.Place(MeshKit.QuadXY, new Material(Mats.Sprite(tex)), holder.transform, Vector3.zero, Quaternion.identity, new Vector3(size, size, 1), false, "dessin");
            var m = q.GetComponent<Renderer>().sharedMaterial;
            m.SetColor("_BaseColor", col);
            m.SetFloat("_ZTest", 8); // toujours devant : une goutte cachée par le corps ne se voit pas
            m.renderQueue = queue;
            return holder;
        }

        /// Gerbe de nourriture au point d'impact : les gouttes partent à l'opposé du lanceur, retombent
        /// et laissent de petites taches au sol (ou sur la table).
        public void Splash(Vector3 at, Color col, Vector3 away, int count = 14, float floorY = 0.02f)
        {
            away.y = 0;
            away = away.sqrMagnitude > 0.001f ? away.normalized : Vector3.zero;
            for (int i = 0; i < count; i++) StartCoroutine(DropRun(at, col, away, floorY));
        }

        IEnumerator DropRun(Vector3 at, Color col, Vector3 away, float floorY)
        {
            float size = Random.Range(0.08f, 0.17f);
            var shade = Color.Lerp(col, col * 0.8f, Random.value); shade.a = 1f;
            var tex = Splat(Random.Range(0, 3));
            var d = BlobSprite(tex, size, shade);
            // Gerbe serrée autour de la cible : les gouttes ne partent plus à deux cases de là.
            var side = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f));
            var v = away * Random.Range(0.35f, 1.1f) + side * 0.45f + Vector3.up * Random.Range(1.2f, 2.5f);
            var p = at;
            float life = 0f;
            while (life < 2f)
            {
                v += Vector3.down * 11f * Time.deltaTime;
                p += v * Time.deltaTime;
                life += Time.deltaTime;
                d.transform.position = p;
                float stretch = Mathf.Clamp(v.magnitude * 0.08f, 1f, 1.6f);
                d.transform.localScale = new Vector3(1f / Mathf.Sqrt(stretch), stretch, 1f);
                if (p.y <= floorY && v.y < 0) break;
                yield return null;
            }
            Destroy(d);
            if (p.y > floorY + 0.3f) yield break;
            // Petite tache aplatie là où la goutte retombe.
            var flat = MeshKit.Place(MeshKit.QuadXY, new Material(Mats.Sprite(tex)), transform, new Vector3(p.x, floorY + 0.006f + drops.Count * 0.00002f, p.z),
                Quaternion.Euler(90, Random.value * 360f, 0), new Vector3(size * 1.5f, size * Random.Range(1.1f, 1.6f), 1), false, "goutte au sol");
            var fm = flat.GetComponent<Renderer>().sharedMaterial;
            var fc = shade; fc.a = 0.92f;
            fm.SetColor("_BaseColor", fc);
            fm.renderQueue = 3001;
            drops.Add(flat);
            if (drops.Count > MaxDrops) { Destroy(drops[0]); drops.RemoveAt(0); }
        }

        /// Étoiles qui tournent autour de la tête d'un personnage sonné.
        public void Stars(Transform follow, float height, float time = 1.6f) => StartCoroutine(StarsRun(follow, height, time));

        IEnumerator StarsRun(Transform follow, float height, float time)
        {
            const int n = 3;
            var stars = new GameObject[n];
            for (int i = 0; i < n; i++) stars[i] = BlobSprite(Star(), 0.26f, Color.white, 3120);
            for (float t = 0; t < time && follow != null; t += Time.deltaTime)
            {
                float fade = Mathf.Clamp01((time - t) / 0.3f) * Mathf.Clamp01(t / 0.15f);
                for (int i = 0; i < n; i++)
                {
                    float a = t * 6f + i * Mathf.PI * 2f / n;
                    stars[i].transform.position = follow.position + new Vector3(Mathf.Cos(a) * 0.42f, height + 0.15f + Mathf.Sin(a * 2f) * 0.05f, Mathf.Sin(a) * 0.42f);
                    stars[i].transform.localScale = Vector3.one * fade;
                    stars[i].GetComponent<Billboard>().roll = t * 200f + i * 40f;
                }
                yield return null;
            }
            foreach (var s in stars) Destroy(s);
        }

        /// Vapeur au-dessus des marmites : de petits nuages qui montent et se dissipent, sans fin.
        public void Steam(Vector3 at) => StartCoroutine(SteamRun(at));

        IEnumerator SteamRun(Vector3 at)
        {
            yield return new WaitForSeconds(Random.value * 2f);
            while (true)
            {
                StartCoroutine(SteamPuff(at + new Vector3(Random.Range(-0.15f, 0.15f), 0, Random.Range(-0.15f, 0.15f))));
                yield return new WaitForSeconds(Random.Range(0.5f, 0.9f));
            }
        }

        IEnumerator SteamPuff(Vector3 at)
        {
            var s = Sprite("Fx", "nuage", 0.45f, false, 3040);
            var m = MatOf(s);
            var drift = new Vector3(Random.Range(-0.2f, 0.2f), 0, Random.Range(-0.2f, 0.2f));
            const float life = 2.6f;
            for (float t = 0; t < life; t += Time.deltaTime)
            {
                float k = t / life;
                s.transform.position = at + Vector3.up * (k * 1.4f) + drift * k;
                s.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.5f, k);
                m.SetColor("_BaseColor", new Color(1, 1, 1, 0.45f * Mathf.Sin(k * Mathf.PI)));
                yield return null;
            }
            Destroy(s);
        }
}
}
