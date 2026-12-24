using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Cantine.View
{
    /// Pion d'un personnage (portage de pawn_view.gd) : modèle 3D animé façon BD (contour à l'encre, ombrage
    /// en deux tons), avec sa jauge de moral. Les élèves portent des habits à la couleur de leur bande, et les
    /// projectiles laissent des taches peintes sur leurs vêtements. Les chariots sont des objets étiquetés.
    public sealed class PawnView : MonoBehaviour
    {
        /// Épaisseur du contour pour 1 m de zoom (hauteur de vue) : environ 2 px à l'écran quel que soit le zoom.
        const float OutlinePerZoom = 0.0011f / 1.6f;
        const float ThrowSpeed = 2.2f, ThrowRelease = 0.42f, ThrowEnd = 0.6f;
        const int MaxHits = 5, Drops = 3;
        static readonly Dictionary<string, Color> StainColors = new Dictionary<string, Color>
        {
            ["tache_creme"] = Bd.Hex("f6e6b4"), ["tache_marron"] = Bd.Hex("8a4f22"), ["tache_verte"] = Bd.Hex("86ad3c"), ["tache_orange"] = Bd.Hex("ef6a12"),
        };

        /// Couleur d'une tache de nourriture (famille d'image et teinte du projectile).
        public static Color StainColor(string kind, Color tint)
        {
            var b = StainColors.TryGetValue(kind, out var sc) ? sc : Bd.Hex("f6e6b4");
            return new Color(b.r * tint.r, b.g * tint.g, b.b * tint.b, 1f);
        }

        public Unit unit;
        public Vector2 facing = new Vector2(0, 1);  // direction regardée, sur le plateau (x, y)
        public bool shown = true;                   // visible pour le joueur (brouillard)
        public float Height { get; private set; } = 1.4f;

        Transform lift, body, pivot;
        Animator anim;
        Material mat;
        SkinnedMeshRenderer skin;
        Renderer cartRenderer;
        Transform ring, gaugeBack, gaugeFill;
        Material gaugeBackMat, gaugeFillMat;
        Text3D label;
        bool isModel, selected, clothes;
        float outlineW = 0.012f;
        Color ink = Bd.Ink;
        Coroutine turn;
        int action;
        float bob;
        Vector3[] stainPoints, stainNormals;
        readonly List<List<(Vector3 c, float r, Color col, float a, Vector3 n, float seed)>> hits = new List<List<(Vector3, float, Color, float, Vector3, float)>>();

        public static PawnView Create(Transform parent, Unit u)
        {
            var go = new GameObject(u.name + " #" + u.id);
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<PawnView>();
            p.Setup(u);
            return p;
        }

        void Setup(Unit u)
        {
            unit = u;
            var look = Art.LookFor(u);
            Height = look.height;
            lift = new GameObject("saut").transform; lift.SetParent(transform, false);
            body = new GameObject("corps").transform; body.SetParent(lift, false);
            pivot = new GameObject("vers la caméra").transform; pivot.SetParent(lift, false);
            if (u.kind == Kind.Cart) SetupCart();
            else SetupModel(look.image);
            SetupRing();
            SetupDisc();
            SetupGauge();
            Refresh();
        }

        void SetupModel(string image)
        {
            var prefab = Art.Character(image);
            if (prefab == null) { Debug.LogWarning("Modèle absent : " + image); return; }
            isModel = true;
            var model = Instantiate(prefab, body, false);
            anim = model.GetComponentInChildren<Animator>();
            skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            mat = skin.material; // copie propre au pion : couleur de bande, taches, éclair
            skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            clothes = Art.HasClothes(image) && mat.GetTexture("_ClothMask") != null;
            var mesh = skin.sharedMesh;
            var rest = new List<Vector3>(); mesh.GetUVs(2, rest);
            var restN = new List<Vector3>(); mesh.GetUVs(3, restN);
            stainPoints = rest.ToArray(); stainNormals = restN.ToArray();
            FindBones(model.transform);
            RestPose();
        }

        void SetupCart()
        {
            var food = unit.name.Contains("pur") ? Bd.Hex("a5c94f") : Bd.Hex("cf7a33");
            var go = MeshKit.Place(Props.Cart(food), new Material(Mats.VertexColor), body, Vector3.zero, Quaternion.identity, Vector3.one);
            cartRenderer = go.GetComponent<Renderer>();
            Height = 1.05f;
            // Étiquette permanente : on doit reconnaître les chariots de loin.
            Text3D.Create(transform, unit.name.ToUpper(), new Vector3(0, 1.7f, 0), food.Lighten(0.45f), 0.31f);
        }

        // --- Anneau, jauge ---------------------------------------------------------------

        static Mesh ringMesh;
        static Mesh Ring()
        {
            if (ringMesh != null) return ringMesh;
            var b = new Props.Builder();
            const int seg = 32;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * 2f * i / seg, a1 = Mathf.PI * 2f * (i + 1) / seg;
                var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)); var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                b.Quad(d0 * 0.5f, d1 * 0.5f, d1 * 0.62f, d0 * 0.62f, Color.white, Vector3.up);
            }
            return ringMesh = b.Commit("anneau");
        }

        static Material OnTop(Color c, int queue)
        {
            var m = new Material(Shader.Find("Cantine/Text")) { mainTexture = Texture2D.whiteTexture, renderQueue = queue };
            m.color = c;
            return m;
        }

        void SetupRing()
        {
            var m = Mats.Flat(Bd.Yellow, true);
            ring = MeshKit.Place(Ring(), m, transform, new Vector3(0, 0.06f, 0), Quaternion.identity, Vector3.one, false, "anneau").transform;
            ring.gameObject.SetActive(false);
        }

        // Pastille au sol : couleur de la bande pour les élèves, gris clair pour les neutres. On repère ainsi
        // chacun d'un coup d'œil, même au milieu de la foule.
        static Texture2D discTex;
        Transform disc;
        Material discMat;

        static Texture2D DiscTexture()
        {
            if (discTex != null) return discTex;
            const int n = 64;
            discTex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "pastille" };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((1f - r) * n * 0.5f);
                    float ink = Mathf.Clamp01((r - 0.8f) * n * 0.5f);
                    var c = Color.Lerp(new Color(1, 1, 1, 0.55f), new Color(0.12f, 0.1f, 0.14f, 0.9f), ink);
                    c.a *= a;
                    discTex.SetPixel(x, y, c);
                }
            discTex.Apply(true);
            return discTex;
        }

        void SetupDisc()
        {
            if (unit.kind == Kind.Cart) return;
            discMat = new Material(Mats.Sprite(DiscTexture(), false)) { renderQueue = 2990 };
            disc = MeshKit.Place(MeshKit.QuadXY, discMat, transform, new Vector3(0, 0.022f, 0), Quaternion.Euler(90, 0, 0), new Vector3(0.95f, 0.95f, 1), false, "pastille").transform;
        }

        void SetupGauge()
        {
            gaugeBackMat = OnTop(Bd.Ink, 3990);
            gaugeFillMat = OnTop(Color.green, 3991);
            gaugeBack = MeshKit.Place(MeshKit.QuadXY, gaugeBackMat, pivot, new Vector3(0, Height + 0.38f, 0), Quaternion.identity, new Vector3(0.78f, 0.15f, 1), false, "jauge").transform;
            gaugeFill = MeshKit.Place(MeshKit.QuadXY, gaugeFillMat, pivot, new Vector3(0, Height + 0.38f, -0.01f), Quaternion.identity, new Vector3(0.7f, 0.085f, 1), false, "moral").transform;
            label = Text3D.Create(pivot, unit.name, new Vector3(0, Height + 0.68f, 0), Bd.Yellow, 0.48f, 0.14f, true, true, 3);
            label.gameObject.SetActive(false);
        }

        public bool HasGauge => unit.kind == Kind.Student || unit.kind == Kind.Teacher || unit.kind == Kind.Cook || unit.rallied || unit.status == Status.Berserk;

        public void Refresh()
        {
            bool onBoard = unit.IsOnBoard;
            gameObject.SetActive(onBoard && (shown || unit.kind == Kind.Cart));
            if (!onBoard) return;
            transform.localPosition = Grid.World(unit.pos, unit.onTable ? BoardView.TableHeight : 0f);
            lift.localScale = Vector3.one;
            lift.localRotation = Quaternion.identity;
            bool isTeam = unit.kind == Kind.Student || unit.rallied;
            var teamCol = Bd.TeamColor(isTeam ? unit.team : -1);
            if (unit.kind == Kind.Teacher) teamCol = Bd.TeacherColor;
            else if (unit.kind == Kind.Cook) teamCol = Color.white;
            ink = isTeam ? teamCol.Darken(0.15f) : Bd.Ink;
            if (gaugeBackMat != null) gaugeBackMat.color = isTeam ? teamCol.Darken(0.25f) : Bd.Ink;
            if (discMat != null)
            {
                bool neutral = unit.kind == Kind.Neutral && !unit.rallied;
                discMat.SetColor("_BaseColor", neutral ? Bd.Hex("d9d4e2") : teamCol.Lighten(0.1f));
                disc.localScale = neutral ? new Vector3(0.7f, 0.7f, 1) : new Vector3(0.95f, 0.95f, 1);
            }
            if (cartRenderer != null) cartRenderer.material.SetColor("_BaseColor", shown ? Color.white : new Color(0.5f, 0.5f, 0.58f));
            if (mat != null)
            {
                var tint = Color.white; float amount = 0;
                switch (unit.status)
                {
                    case Status.Saturated: tint = Bd.Hex("8fd14f"); amount = 0.7f; break;
                    case Status.Berserk: tint = Bd.Hex("ff3d6e"); amount = 0.55f; break;
                    case Status.Fleeing: tint = Bd.Hex("c8c8d8"); amount = 0.35f; break;
                }
                mat.SetColor("_Tint", tint); mat.SetFloat("_TintAmount", amount);
                bool spent = unit.IsControllable && unit.ap <= 0 && unit.hasShot;
                mat.SetFloat("_ClothAmount", isTeam && clothes ? 1f : 0f);
                mat.SetColor("_ClothColor", spent ? teamCol.Darken(0.3f) : teamCol);
                ApplyOutline();
            }
            if (unit.status == Status.Captured)
            {
                lift.localScale = Vector3.one * 0.8f;
                lift.localRotation = Quaternion.Euler(0, 0, -0.5f * Mathf.Rad2Deg);
                transform.localPosition += Grid.Dir(new Vector2(0.45f, 0.2f));
            }
            bool gauge = HasGauge;
            gaugeBack.gameObject.SetActive(gauge); gaugeFill.gameObject.SetActive(gauge);
            if (gauge)
            {
                float ratio = Mathf.Clamp01(unit.moral / Mathf.Max(1f, unit.maxMoral));
                gaugeFill.localScale = new Vector3(0.7f * Mathf.Max(0.001f, ratio), 0.085f, 1);
                gaugeFill.localPosition = new Vector3(-0.35f * (1f - ratio), Height + 0.38f, -0.01f);
                var c = Color.Lerp(Color.Lerp(Bd.Hex("5fd34a"), Bd.Hex("ffcf33"), Mathf.Clamp01((1f - ratio) * 2f)), Bd.Hex("e8433a"), Mathf.Clamp01((0.5f - ratio) * 2f));
                gaugeFillMat.color = c;
            }
            UpdateView(true);
        }

        void ApplyOutline()
        {
            if (mat == null) return;
            bool team = ink != Bd.Ink;
            mat.SetColor("_OutlineColor", selected ? Bd.Yellow : ink);
            mat.SetFloat("_OutlineWidth", outlineW * (selected ? 1.7f : team ? 1.4f : 1f));
        }

        public void SetSelected(bool on)
        {
            selected = on;
            ring.gameObject.SetActive(on);
            label.gameObject.SetActive(on);
            label.Set(unit.name, Bd.Yellow);
            ApplyOutline();
        }

        /// Affiche le nom au survol.
        public void SetHover(bool on, string text = "")
        {
            if (selected) return;
            label.gameObject.SetActive(on);
            label.Set(text != "" ? text : unit.name, Color.white);
        }

        public void LookAtCell(Cell c)
        {
            var d = new Vector2(c.x - unit.pos.x, c.y - unit.pos.y);
            if (d != Vector2.zero) SetFacing(d);
        }

        public void SetFacing(Vector2 d, bool instant = false)
        {
            if (d == Vector2.zero) return;
            facing = d.normalized;
            UpdateView(instant);
        }

        public void SetZoom(float zoom)
        {
            float w = zoom * OutlinePerZoom;
            if (Mathf.Abs(w - outlineW) < 0.0003f) return;
            outlineW = w;
            ApplyOutline();
        }

        /// Jauge et nom se tournent vers la caméra (autour de la verticale seulement).
        public void FaceCamera(float angleDeg) => pivot.localRotation = Quaternion.Euler(0, 180f - angleDeg, 0);

        void UpdateView(bool instant)
        {
            // Le modèle pivote vers la direction regardée, par le plus court chemin.
            var goal = Quaternion.LookRotation(Grid.Dir(facing), Vector3.up);
            if (turn != null) StopCoroutine(turn);
            if (instant || !gameObject.activeInHierarchy || Quaternion.Angle(body.localRotation, goal) < 0.5f) { body.localRotation = goal; return; }
            turn = StartCoroutine(Turn(goal));
        }

        IEnumerator Turn(Quaternion goal)
        {
            var from = body.localRotation;
            for (float t = 0; t < 0.14f; t += Time.deltaTime)
            {
                body.localRotation = Quaternion.Slerp(from, goal, t / 0.14f);
                yield return null;
            }
            body.localRotation = goal;
        }

        void Update()
        {
            if (selected)
            {
                bob += Time.deltaTime;
                float s = 1f + 0.08f * Mathf.Sin(bob * 5f);
                ring.localScale = new Vector3(s, 1, s);
            }
        }

        // --- Animations -------------------------------------------------------------------

        void Play(string state, float speed, float fade = 0.15f, float offset = 0f)
        {
            if (anim == null) return;
            anim.SetFloat("Speed", speed);
            anim.CrossFadeInFixedTime(state, fade, 0, offset);
        }

        /// Repos : tout le monde respire doucement, chacun à son rythme, pour que la salle ne soit pas figée.
        void RestPose()
        {
            if (anim == null) return;
            anim.SetFloat("Speed", 0.55f + (unit.id * 0.13f) % 0.3f);
            anim.Play("Idle", 0, (unit.id * 0.37f) % 1f);
        }

        /// Marche sur place pendant que le jeu déplace le pion.
        public void Walk(bool on)
        {
            action++;
            walking = on;
            if (on) Play("Walk", 1.9f, 0.1f);
            else if (selected) Play("Idle", 1f, 0.15f);
            else { Play("Idle", 0.55f + (unit.id * 0.13f) % 0.3f, 0.2f); }
        }

        float ClipLength(string state)
        {
            if (anim == null || anim.runtimeAnimatorController == null) return 1f;
            foreach (var c in anim.runtimeAnimatorController.animationClips) if (c.name == state) return c.length;
            return 1f;
        }

        IEnumerator PlayOnce(string state, float speed, float until = 1f)
        {
            if (anim == null) yield break;
            int mine = ++action;
            Play(state, speed, 0.08f);
            yield return new WaitForSeconds(ClipLength(state) * until / speed);
            if (mine == action) Play("Idle", selected ? 1f : 0.6f, 0.25f);
        }

        /// Geste du lancer : rend la main au moment où le projectile doit partir.
        public IEnumerator ThrowAnim()
        {
            if (anim == null) { Hop(0.3f); yield break; }
            // La fin du clip fait basculer le lanceur presque à l'horizontale : on s'arrête juste après le lâcher.
            StartCoroutine(PlayOnce("Throw", ThrowSpeed, ThrowEnd));
            yield return new WaitForSeconds(ClipLength("Throw") * ThrowRelease / ThrowSpeed);
        }

        /// Éclair blanc quand le pion est touché, avec un petit sursaut.
        public void HitFlash()
        {
            StartCoroutine(Flash());
            StartCoroutine(Squash());
            StartCoroutine(PlayOnce("Hit", 1.6f));
        }

        IEnumerator Flash()
        {
            if (mat == null) yield break;
            for (float t = 0; t < 0.35f; t += Time.deltaTime) { mat.SetFloat("_Flash", Mathf.Lerp(0.9f, 0f, t / 0.35f)); yield return null; }
            mat.SetFloat("_Flash", 0);
        }

        IEnumerator Squash()
        {
            var big = new Vector3(1.25f, 0.8f, 1.25f);
            for (float t = 0; t < 0.07f; t += Time.deltaTime) { lift.localScale = Vector3.Lerp(Vector3.one, big, t / 0.07f); yield return null; }
            for (float t = 0; t < 0.25f; t += Time.deltaTime) { lift.localScale = Vector3.LerpUnclamped(big, Vector3.one, Tween.ElasticOut(t / 0.25f)); yield return null; }
            lift.localScale = Vector3.one;
        }

        /// Petit saut sur place (lancer, joie, sursaut).
        public void Hop(float height = 0.35f, float time = 0.22f) => StartCoroutine(HopRun(height, time));

        IEnumerator HopRun(float height, float time)
        {
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = t / time;
                float y = k < 0.5f ? Tween.QuadOut(k * 2f) * height : (1f - Tween.QuadIn((k - 0.5f) * 2f)) * height;
                lift.localPosition = new Vector3(0, y, 0);
                yield return null;
            }
            lift.localPosition = Vector3.zero;
        }

        // --- Gestes ajoutés par-dessus l'animation -------------------------------------------
        // Les clips du jeu sont peu nombreux (repos, marche, lancer, touché) : joie, dépit, recul, repas des
        // neutres et regard se calculent ici, après l'animateur, en orientant les os dans le monde. Les directions
        // visées sont exprimées dans le repère du pion, si bien que les axes propres à chaque squelette n'importent pas.

        Transform hips, spine, neck, head, armL, foreL, handL, armR, foreR, handR;
        Transform upLegL, legL, footL, upLegR, legR, footR;
        // Neutres assis à leur table : poids de la pose assise (0 debout, 1 assis), tabouret, descente du bassin.
        public bool canSit;
        float sit, sitDrop, stoolHeight;
        Transform stool;
        float cheerT, sulkT, staggerT, pointT;
        Vector3 staggerDir, pointAt;
        float eatPhase, lookPhase;
        bool walking;

        void FindBones(Transform root)
        {
            var all = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) all[t.name] = t;
            Transform B(string n) => all.TryGetValue(n, out var t) ? t : null;
            hips = B("Hips"); spine = B("Spine02"); neck = B("neck"); head = B("Head");
            armL = B("LeftArm"); foreL = B("LeftForeArm"); handL = B("LeftHand");
            armR = B("RightArm"); foreR = B("RightForeArm"); handR = B("RightHand");
            upLegL = B("LeftUpLeg"); legL = B("LeftLeg"); footL = B("LeftFoot");
            upLegR = B("RightUpLeg"); legR = B("RightLeg"); footR = B("RightFoot");
            if (hips != null && legL != null && footL != null)
            {
                // Assis, le tibia tombe droit : le bassin descend jusqu'à « longueur du tibia + pied » au-dessus du sol.
                float hipY = hips.position.y - transform.position.y;
                float shin = Vector3.Distance(legL.position, footL.position);
                float footY = footL.position.y - transform.position.y;
                float seated = shin + Mathf.Max(0.04f, footY);
                sitDrop = Mathf.Max(0, hipY - seated) * 0.8f; // un peu plus haut : cuisses légèrement en pente, comme sur une chaise
                stoolHeight = Mathf.Max(0.2f, hipY - sitDrop - 0.08f);
            }
            eatPhase = (unit.id * 1.618f) % 1f * 7f;
            lookPhase = unit.id * 2.3f;
        }

        /// Les bras en l'air : touché réussi, adversaire saturé.
        public void Cheer(float time = 1.3f) { cheerT = lastCheer = time; sulkT = 0; Hop(0.3f, 0.25f); }
        /// Épaules basses et tête baissée : tir raté.
        public void Sulk(float time = 1.4f) { sulkT = lastSulk = time; cheerT = 0; }
        /// Le corps part en arrière, à l'opposé du projectile.
        public void Stagger(Vector3 from, float time = 0.6f)
        {
            var d = transform.position - from; d.y = 0;
            staggerDir = d.sqrMagnitude > 0.001f ? d.normalized : -body.forward;
            staggerT = lastStagger = time;
        }
        /// Bras tendu vers un point (le prof qui désigne un élève).
        public void Point(Vector3 at, float time = 1.2f) { pointAt = at; pointT = lastPoint = time; }

        static float Envelope(float left, float total, float fadeIn = 0.15f, float fadeOut = 0.3f)
        {
            float t = total - left;
            return Mathf.Clamp01(t / fadeIn) * Mathf.Clamp01(left / fadeOut);
        }

        /// Tourne l'os pour que son enfant aille vers `dir` (monde), avec un poids.
        static void Aim(Transform bone, Transform child, Vector3 dir, float w)
        {
            if (bone == null || child == null || w <= 0.001f) return;
            var cur = child.position - bone.position;
            if (cur.sqrMagnitude < 1e-6f) return;
            var q = Quaternion.FromToRotation(cur.normalized, dir.normalized);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, q, w) * bone.rotation;
        }

        /// Penche un os vers une direction horizontale (le haut du corps part vers `toward`).
        static void Lean(Transform bone, Vector3 toward, float degrees)
        {
            if (bone == null || Mathf.Abs(degrees) < 0.01f) return;
            var axis = Vector3.Cross(Vector3.up, toward);
            if (axis.sqrMagnitude < 1e-6f) return;
            bone.rotation = Quaternion.AngleAxis(degrees, axis.normalized) * bone.rotation;
        }

        float lastCheer = 1.3f, lastSulk = 1.4f, lastStagger = 0.6f, lastPoint = 1.2f;

        void LateUpdate()
        {
            if (!isModel || hips == null) return;
            float dt = Time.deltaTime;
            var fwd = body.forward; var right = body.right; var up = Vector3.up;
            if (cheerT > 0)
            {
                float w = Envelope(cheerT, lastCheer);
                float wave = Mathf.Sin(Time.time * 14f) * 0.12f;
                Aim(armL, foreL, up * 1.0f - right * (0.35f + wave) + fwd * 0.1f, w);
                Aim(foreL, handL, up - right * 0.15f, w);
                Aim(armR, foreR, up * 1.0f + right * (0.35f - wave) + fwd * 0.1f, w);
                Aim(foreR, handR, up + right * 0.15f, w);
                Lean(spine, -fwd, 8f * w);
                cheerT -= dt;
            }
            if (sulkT > 0 || unit.status == Status.Saturated || unit.status == Status.Fleeing)
            {
                float w = 1f;
                if (sulkT > 0) { w = Envelope(sulkT, lastSulk, 0.2f, 0.4f); sulkT -= dt; }
                else w = 0.8f;
                Lean(spine, fwd, 12f * w);
                Lean(head, fwd, 26f * w);
                Aim(armL, foreL, -up - right * 0.05f, 0.5f * w);
                Aim(armR, foreR, -up + right * 0.05f, 0.5f * w);
            }
            if (staggerT > 0)
            {
                float k = 1f - staggerT / lastStagger;
                float w = Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * (1f - k * 0.3f);
                Lean(spine, staggerDir, 24f * w);
                Lean(head, staggerDir, 16f * w);
                Aim(armL, foreL, staggerDir * 0.6f + up * 0.5f - right * 0.6f, 0.6f * w);
                Aim(armR, foreR, staggerDir * 0.6f + up * 0.5f + right * 0.6f, 0.6f * w);
                staggerT -= dt;
            }
            if (pointT > 0)
            {
                float w = Envelope(pointT, lastPoint);
                var d = pointAt - armR.position; d.y = Mathf.Max(d.y, 0.1f);
                Aim(armR, foreR, d, w);
                Aim(foreR, handR, d, w);
                pointT -= dt;
            }
            bool idle = !walking && cheerT <= 0 && staggerT <= 0 && sulkT <= 0 && pointT <= 0;
            UpdateSit(dt, fwd, up, idle);
            if (idle && unit.kind == Kind.Neutral && unit.status == Status.Active && !unit.rallied)
            {
                // Les neutres mangent : une bouchée de temps en temps, et ils mâchent en regardant autour d'eux.
                eatPhase += dt;
                float cycle = 6.5f, t = eatPhase % cycle;
                if (t < 1.6f && head != null)
                {
                    float w = Mathf.Sin(t / 1.6f * Mathf.PI);
                    var mouth = head.position + fwd * 0.12f - up * 0.05f;
                    Aim(armR, foreR, -up * 0.7f + fwd * 0.5f + right * 0.15f, 0.8f * w);
                    Aim(foreR, handR, mouth - foreR.position, w);
                    Lean(head, fwd, 6f * w);
                }
                else if (head != null)
                {
                    float chew = Mathf.Max(0, Mathf.Sin(eatPhase * 9f)) * 3f * Mathf.Clamp01((t - 1.6f) / 0.3f) * Mathf.Clamp01((3.2f - t) / 0.3f);
                    Lean(head, fwd, chew);
                }
            }
            if (idle && head != null && unit.status == Status.Active)
            {
                // Le regard se promène, doucement.
                lookPhase += dt;
                float yaw = (Mathf.Sin(lookPhase * 0.43f) + 0.5f * Mathf.Sin(lookPhase * 1.07f + 1f)) * 18f;
                head.rotation = Quaternion.AngleAxis(yaw, up) * head.rotation;
            }
        }

        /// Les neutres mangent assis sur un tabouret, face à leur table ; ils se lèvent dès qu'ils bougent,
        /// sont ralliés, partent ou deviennent berserk.
        void UpdateSit(float dt, Vector3 fwd, Vector3 up, bool idle)
        {
            bool want = canSit && sitDrop > 0 && !walking && unit.kind == Kind.Neutral && unit.status == Status.Active && !unit.rallied && unit.IsOnBoard;
            sit = Mathf.MoveTowards(sit, want ? 1f : 0f, dt * 3f);
            if (stool == null && canSit && sitDrop > 0)
            {
                stool = MeshKit.Place(Props.Stool(), Mats.VertexColor, lift, Vector3.zero, Quaternion.identity, Vector3.one, true, "tabouret").transform;
            }
            if (stool != null)
            {
                stool.gameObject.SetActive(sit > 0.01f);
                stool.localScale = new Vector3(1f, stoolHeight * Mathf.SmoothStep(0, 1, sit), 1f);
                stool.position = new Vector3(hips.position.x, transform.position.y, hips.position.z) - fwd * 0.06f;
                stool.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            }
            float s = Mathf.SmoothStep(0, 1, sit);
            body.localPosition = new Vector3(0, -sitDrop * s, 0) - body.localRotation * Vector3.forward * (0.12f * s);
            if (s <= 0.001f) return;
            Aim(upLegL, legL, fwd + up * 0.05f, s);
            Aim(upLegR, legR, fwd + up * 0.05f, s);
            Aim(legL, footL, -up + fwd * 0.15f, s);
            Aim(legR, footR, -up + fwd * 0.15f, s);
            // Avant-bras posés sur la table, de part et d'autre du plateau (sauf pendant un geste).
            if (!idle) return;
            var right = body.right;
            Aim(armL, foreL, -up * 0.75f + fwd * 0.35f - right * 0.12f, s);
            Aim(armR, foreR, -up * 0.75f + fwd * 0.35f + right * 0.12f, s);
            Aim(foreL, handL, fwd + right * 0.25f, s);
            Aim(foreR, handR, fwd - right * 0.25f, s);
        }

        // --- Taches ------------------------------------------------------------------------

        /// La tache reste sur le personnage jusqu'à la fin du service, peinte sur le vêtement, du côté d'où
        /// vient le projectile (`from` : position du lanceur dans le monde).
        public void AddStain(string kind, Color color, Vector3? from)
        {
            if (!isModel || stainPoints == null || stainPoints.Length == 0) return;
            var baseCol = StainColors.TryGetValue(kind, out var sc) ? sc : Bd.Hex("f6e6b4");
            PaintStain(new Color(baseCol.r * color.r, baseCol.g * color.g, baseCol.b * color.b), color.a, from);
        }

        void PaintStain(Color col, float opacity, Vector3? from)
        {
            // Le point visé : la face du corps tournée vers le lanceur, sous la tête, de préférence au ventre et au torse.
            var toward = Vector3.zero;
            if (from.HasValue) { toward = from.Value - BodyPosition; toward.y = 0; toward = toward.normalized; }
            float top = 0; foreach (var p in stainPoints) top = Mathf.Max(top, p.y);
            int best = -1; float bestScore = float.NegativeInfinity;
            var toMesh = skin.transform.worldToLocalMatrix; // repère du maillage au repos ≈ repère du modèle
            var towardLocal = toMesh.MultiplyVector(toward).normalized;
            for (int attempt = 0; attempt < 64; attempt++)
            {
                int i = Random.Range(0, stainPoints.Length);
                float h = stainPoints[i].y / Mathf.Max(0.01f, top);
                if (h < 0.3f || h > 0.78f) continue;
                float score = Random.value * 0.5f - Mathf.Abs(h - 0.56f) * 1.5f;
                if (toward != Vector3.zero) score += Vector3.Dot(stainNormals[i].normalized, towardLocal) * 2f;
                if (score > bestScore) { bestScore = score; best = i; }
            }
            if (best < 0) best = Random.Range(0, stainPoints.Length);
            var center = stainPoints[best];
            var normal = stainNormals[best].normalized;
            float size = top * Random.Range(0.08f, 0.11f);
            var hit = new List<(Vector3, float, Color, float, Vector3, float)> { (center, size, col, opacity, normal, Random.value * 10f) };
            var tangent = Vector3.Cross(normal, Vector3.up);
            if (tangent.magnitude < 0.1f) tangent = Vector3.right;
            tangent.Normalize();
            var bitangent = Vector3.Cross(normal, tangent).normalized;
            for (int k = 0; k < Drops; k++)
            {
                float ang = Random.value * Mathf.PI * 2f, dist = size * Random.Range(1.15f, 1.8f);
                var spot = center + (tangent * Mathf.Cos(ang) + bitangent * Mathf.Sin(ang)) * dist;
                int near = Closest(spot);
                hit.Add((stainPoints[near], size * Random.Range(0.18f, 0.32f), col, opacity, stainNormals[near].normalized, Random.value * 10f));
            }
            hits.Add(hit);
            if (hits.Count > MaxHits) hits.RemoveAt(0);
            var pos = new Vector4[MaxHits * (Drops + 1)]; var cols = new Vector4[pos.Length]; var nrms = new Vector4[pos.Length];
            int n = 0;
            foreach (var h in hits)
                foreach (var st in h)
                {
                    pos[n] = new Vector4(st.Item1.x, st.Item1.y, st.Item1.z, st.Item2);
                    cols[n] = new Vector4(st.Item3.r, st.Item3.g, st.Item3.b, st.Item4);
                    nrms[n] = new Vector4(st.Item5.x, st.Item5.y, st.Item5.z, st.Item6);
                    n++;
                }
            mat.SetVectorArray("_StainPos", pos); mat.SetVectorArray("_StainCol", cols); mat.SetVectorArray("_StainNrm", nrms);
        }

        int Closest(Vector3 spot)
        {
            int best = 0; float bestD = float.PositiveInfinity;
            for (int i = 0; i < stainPoints.Length; i += 4)
            {
                float d = (stainPoints[i] - spot).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public Vector3 HeadPosition => transform.position + new Vector3(0, Height + 0.2f, 0);
        public Vector3 BodyPosition => transform.position + new Vector3(0, Height * 0.6f, 0);
    }

    /// Courbes d'animation (équivalents des transitions des Tween de Godot).
    public static class Tween
    {
        public static float QuadOut(float t) => 1f - (1f - t) * (1f - t);
        public static float QuadIn(float t) => t * t;
        public static float SineInOut(float t) => -(Mathf.Cos(Mathf.PI * t) - 1f) / 2f;
        public static float BackOut(float t) { const float c1 = 1.70158f, c3 = c1 + 1f; return 1f + c3 * Mathf.Pow(t - 1f, 3) + c1 * Mathf.Pow(t - 1f, 2); }
        public static float ElasticOut(float t)
        {
            if (t <= 0f) return 0f; if (t >= 1f) return 1f;
            return Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * (2f * Mathf.PI / 3f)) + 1f;
        }
    }
}
