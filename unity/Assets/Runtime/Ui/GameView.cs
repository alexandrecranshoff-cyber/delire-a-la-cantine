using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cantine.View;
using Grid = Cantine.View.Grid;
using UnityEngine;

namespace Cantine.Ui
{
    /// Scène de partie (portage de game_view.gd) : affiche l'état (GameState), traduit la souris en actions
    /// (GameActions) et met en scène les événements renvoyés par les règles. Aucune règle ici : tout passe
    /// par les règles et l'adversaire de Runtime/Rules.
    [DefaultExecutionOrder(-10)]
    public sealed class GameView : MonoBehaviour
    {
        public Action backToMenu, replay, campaignNext;

        const float StepTime = 0.085f;
        const float FastSpeed = 3f, SkipSpeed = 8f, OthersSpeed = 1.5f;

        public GameState state;
        Level level;
        Hud hud;
        BoardView boardView;
        Effects fx;
        CameraRig rig;
        readonly Dictionary<int, PawnView> pawns = new Dictionary<int, PawnView>();
        Transform pawnRoot;

        Unit selected, pushCart;
        bool watering, busy = true, over;
        int viewerTeam;
        readonly List<int> humanTeams = new List<int>();
        readonly Dictionary<int, Opponent> opponents = new Dictionary<int, Opponent>();

        MeshFilter overlay;
        Mesh overlayMesh;
        PawnView hovered;
        Cursors.Kind wantCursor = Cursors.Kind.Default;
        readonly Dictionary<int, Dictionary<string, int>> stats = new Dictionary<int, Dictionary<string, int>>();
        readonly Dictionary<int, (int touches, int satures)> unitStats = new Dictionary<int, (int, int)>();
        bool hudAuto;
        int lastTurnShown;
        bool tablesStocked = true;
        Odds odds;
        readonly Dictionary<int, string> pushedThisTurn = new Dictionary<int, string>();
        bool endQueued, skipping, advancing;
        JObj resume;
        long seed;
        Campaign year;
        JObj service = new JObj();
        string levelPath = "";
        SavePanel savePanel;
        Cell? lastHoverCell;
        Vector3 lastMouse;
        public bool Busy => busy;

        public static GameView Create(Transform parent)
        {
            var go = new GameObject("Partie");
            go.transform.SetParent(parent, false);
            return go.AddComponent<GameView>();
        }

        void Start()
        {
            var data = GameData.LoadDefault();
            long s = GameConfig.seed != 0 ? GameConfig.seed : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            resume = GameConfig.pendingLoad;
            GameConfig.pendingLoad = null;
            if (resume != null && resume.Count > 0)
            {
                var cfg = resume.O("config");
                GameConfig.solo = (bool)cfg["solo"];
                GameConfig.difficulty = cfg.S("difficulty");
                GameConfig.players = cfg.I("players");
                GameConfig.levelPath = cfg.Get("level", "niveaux/niveau_1.json") as string;
                GameConfig.campaign = cfg.Get("campaign", false) is bool c && c;
                s = long.Parse(cfg.S("seed"), CultureInfo.InvariantCulture);
            }
            else resume = null;
            seed = s;
            string path = GameConfig.levelPath;
            if (GameConfig.campaign)
            {
                year = CampaignStore.LoadYear();
                if (year == null) GameConfig.campaign = false;
                else
                {
                    service = year.CurrentService();
                    if (resume != null) service = year.ServiceById(resume.O("config").Get("service", service.S("id")) as string);
                    path = Campaign.LevelPath(service);
                    GameConfig.solo = true;
                    GameConfig.players = 2;
                    GameConfig.difficulty = year.Difficulty();
                }
            }
            level = Level.LoadFile(path);
            levelPath = path;
            var ai = GameConfig.solo ? new List<int> { 1 } : new List<int>();
            state = GameSetup.NewGame(level, data, s, GameConfig.players, ai, GameConfig.solo ? GameConfig.difficulty : "");
            if (year != null) year.PrepareState(state, 0, service);
            odds = new Odds(data);
            if (!GameConfig.solo) state.options["prof_periode"] = GameSetup.Difficulties().O("normal").I("prof_periode");
            if (resume != null && !SaveGame.Apply(state, resume.O("state"))) resume = null; // sauvegarde illisible : nouvelle partie
            foreach (var a in Main.Args)
                if (a.StartsWith("tours=")) state.options["tours_max"] = int.Parse(a.Substring(6)); // essais : partie courte
            hudAuto = Main.Args.Contains("auto");
            for (int t = 0; t < state.teamCount; t++)
            {
                if (state.aiTeams.Contains(t))
                {
                    var profile = GameSetup.Difficulties().O(GameConfig.difficulty).O("ia");
                    opponents[t] = new Opponent(t, profile, s + 77 * (t + 1));
                }
                else humanTeams.Add(t);
                stats[t] = new Dictionary<string, int> { ["tirs"] = 0, ["touches"] = 0, ["satures"] = 0, ["emmenes"] = 0, ["plonges"] = 0 };
                var saved = resume?.ObjOrEmpty("stats");
                if (saved != null && saved.ContainsKey(t.ToString()))
                    foreach (var k in stats[t].Keys.ToList()) stats[t][k] = Json.ToInt(saved.O(t.ToString()).Get(k, 0));
            }
            if (resume != null)
                foreach (var kv in resume.ObjOrEmpty("unit_stats"))
                {
                    var o = (JObj)kv.Value;
                    unitStats[int.Parse(kv.Key)] = (o.I("touches"), o.I("satures"));
                }
            viewerTeam = humanTeams.Count > 0 ? humanTeams[0] : 0;
            if (resume != null && humanTeams.Contains(state.currentTeam)) viewerTeam = state.currentTeam;

            Stage.Light();
            var room = new GameObject("Salle");
            room.transform.SetParent(transform, false);
            boardView = room.AddComponent<BoardView>();
            boardView.Build(state.board, level);
            fx = new GameObject("Effets").AddComponent<Effects>();
            fx.transform.SetParent(transform, false);
            pawnRoot = new GameObject("Pions").transform;
            pawnRoot.SetParent(transform, false);
            SetupCamera();
            foreach (var u in state.units.ToList()) AddPawn(u);
            SetupOverlay();
            foreach (var p in boardView.steamPoints) fx.Steam(p);

            hud = Hud.Create(transform);
            hud.autoPass = hudAuto;
            hud.endTurnPressed = () => StartCoroutine(EndTurn());
            hud.wateringToggled = on => { watering = on; RefreshCursor(); };
            hud.rotatePressed = d => rig.Rotate(d);
            hud.projectPressed = () => StartCoroutine(Project());
            hud.unitPicked = id => Pick(state.GetUnit(id));
            hud.menuPressed = () => backToMenu?.Invoke();
            hud.replayPressed = () => replay?.Invoke();
            hud.campaignPressed = () => campaignNext?.Invoke();
            hud.speedToggled = SetFast;
            hud.savePressed = OpenSavePanel;
            hud.SetFast(GameConfig.fast);
            SetFast(GameConfig.fast);
            string where = year != null ? $"{service.S("mois")}, « {service.S("titre")} »" : level.name;
            hud.LogLine($"[b]Service de midi : {where}.[/b] Graine des dés : {s}.");
            if (level.MenuName() != "") hud.LogLine("Menu du jour : " + level.MenuName().ToLowerInvariant() + ".");
            if (state.board.CellsOf(Terrain.Puddle).Count > 0)
                hud.LogLine($"Le toit fuit : une case de flaque coûte {state.data.rules.O("points_action").I("flaque")} PA.");
            Sound.Music("musique_partie");
            Sound.Ambience(true);
            RefreshAll();
            Debug.Log("CANTINE élèves : " + string.Join(", ", state.units.Where(u => u.kind == Kind.Student).Select(u => $"{u.name}/{u.team}@{u.pos.x},{u.pos.y}")));
            Debug.Log("CANTINE pions : " + string.Join(", ", state.units.GroupBy(u => u.kind).Select(g => $"{g.Key} {g.Count()} (sur le plateau {g.Count(u => u.IsOnBoard)}, visibles {g.Count(u => pawns[u.id].shown)})")));
            StartCoroutine(Intro());
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            Cursors.Apply(Cursors.Kind.Default);
        }

        void SetupCamera()
        {
            int w = state.board.width, h = state.board.height;
            rig = CameraRig.Create(Grid.World(w / 2f + 1.5f, h / 2f + 1.5f));
            rig.transform.SetParent(transform, false);
            Stage.Look(rig.cam);
            rig.boardMin = new Vector2(-2f, -(h + 2f));
            rig.boardMax = new Vector2(w + 2f, 2f);
            rig.onAngle = a =>
            {
                boardView?.FaceCamera(a);
                foreach (var p in pawns.Values) p.FaceCamera(a);
                if (fx != null) fx.camAngle = a;
            };
            rig.onZoom = z => { foreach (var p in pawns.Values) p.SetZoom(z); };
            // Réglages de contrôle visuel : zoom=12 angle=90 inclinaison=1.5 cible=10,8
            foreach (var a in Main.Args)
            {
                if (a.StartsWith("zoom=")) rig.zoom = Main.F(a);
                else if (a.StartsWith("angle=")) rig.angle = Main.F(a);
                else if (a.StartsWith("inclinaison=")) rig.tilt = Mathf.Clamp(Main.F(a), CameraRig.TiltMin, CameraRig.TiltMax);
                else if (a.StartsWith("cible="))
                {
                    var xy = a.Substring(6).Split(',');
                    rig.target = Grid.World(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
                    camFixed = true;
                }
            }
            rig.Apply();
        }

        bool camFixed;

        IEnumerator Intro()
        {
            lastTurnShown = state.turn;
            if (resume == null)
                yield return hud.ShowBanner("À TABLE !", Bd.Yellow, "Tour 1 : " + Bd.TeamName(state.currentTeam).ToLowerInvariant(), 1.0f);
            else
            {
                if (!state.TablesHaveAmmo()) { tablesStocked = false; boardView.SetTablesStocked(false); }
                hud.LogLine($"[b]Partie reprise[/b] au tour {state.turn}.");
                yield return hud.ShowBanner("REPRISE !", Bd.Yellow, $"Tour {state.turn} : " + Bd.TeamName(state.currentTeam).ToLowerInvariant(), 1.0f);
            }
            EndSkip();
            if (humanTeams.Count > 1) yield return hud.ShowPassScreen(state.currentTeam);
            busy = false;
            Autosave();
            SelectFirst();
            if (selected != null && !camFixed) yield return Focus(pawns[selected.id].transform.position);
            foreach (var a in Main.Args)
            {
                if (a == "rapide") { SetFast(true); hud.SetFast(true); }
                else if (a.StartsWith("survol="))
                {
                    var xy = a.Substring(7).Split(',');
                    forcedHover = true; // contrôle sur capture : la vraie souris ne remplace pas ce survol
                    Hover(new Cell(int.Parse(xy[0]), int.Parse(xy[1])));
                }
            }
            if (Main.Args.Contains("auto")) StartCoroutine(Autoplay());
            if (Main.Args.Contains("gestes")) StartCoroutine(GestureDemo());
        }

        /// Contrôle visuel des gestes : chaque élève enchaîne joie, recul et dépit, avec éclaboussures.
        IEnumerator GestureDemo()
        {
            var list = pawns.Values.Where(p => p.unit.kind == Kind.Student && p.unit.IsOnBoard).ToList();
            for (int round = 0; ; round++)
            {
                int k = 0;
                foreach (var p in list)
                {
                    switch ((k + round) % 3)
                    {
                        case 0: p.Cheer(); break;
                        case 1:
                            var from = p.transform.position + new Vector3(3, 0, 2);
                            p.HitFlash(); p.Stagger(from); fx.Splash(p.BodyPosition, PawnView.StainColor("tache_verte", Color.white), p.BodyPosition - from, 18);
                            fx.Stars(p.transform, p.Height + 0.25f);
                            break;
                        default: p.Sulk(); break;
                    }
                    k++;
                }
                yield return Hud.Wait(2.2f);
            }
        }

        /// Démonstration et essais : l'ordinateur joue aussi la bande du joueur, en passant par l'interface.
        IEnumerator Autoplay()
        {
            var bots = new Dictionary<int, Opponent>();
            foreach (var t in humanTeams) bots[t] = new Opponent(t, GameSetup.Difficulties().O("normal").O("ia"), 4242 + t);
            while (!over)
            {
                if (!CanAct) { yield return Hud.Wait(0.2f); continue; }
                var bot = bots[state.currentTeam];
                var events = bot.PlayNext(state);
                if (events.Count == 0) yield return EndTurn();
                else
                {
                    if (events[0].id.HasValue && pawns.ContainsKey(events[0].id.Value)) Select(state.GetUnit(events[0].id.Value));
                    yield return Run(events);
                    yield return Hud.Wait(0.1f);
                }
            }
        }

        // --- Surbrillances ----------------------------------------------------------------

        void SetupOverlay()
        {
            var go = new GameObject("Surbrillance");
            go.transform.SetParent(transform, false);
            overlay = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var mat = new Material(Shader.Find("Cantine/Overlay"));
            mat.SetTexture("_BaseMap", CellTexture());
            mat.renderQueue = 3010;
            mr.sharedMaterial = mat;
            overlayMesh = new Mesh { name = "cases" };
            overlayMesh.MarkDynamic();
            overlay.sharedMesh = overlayMesh;
        }

        /// Case surlignée : carré arrondi, bord plus marqué que le fond.
        static Texture2D CellTexture()
        {
            const int size = 64;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - size / 2f + 0.5f) - (size / 2f - 10f), 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - size / 2f + 0.5f) - (size / 2f - 10f), 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = dist <= 8f ? (dist >= 4.5f ? 1f : 0.55f) : 0f;
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.Apply(true);
            return t;
        }

        /// Surligne des cases.
        void ShowCells(List<(Cell c, Color col)> cells)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            const float h = 0.46f;
            foreach (var (c, color) in cells)
            {
                float y = state.board.IsTable(c) ? BoardView.TableHeight + 0.025f : 0.03f;
                var p = Grid.World(c, y);
                int i = v.Count;
                v.Add(p + new Vector3(-h, 0, -h)); v.Add(p + new Vector3(-h, 0, h)); v.Add(p + new Vector3(h, 0, h)); v.Add(p + new Vector3(h, 0, -h));
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
                for (int k = 0; k < 4; k++) col.Add(color);
                tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            overlayMesh.Clear();
            overlayMesh.indexFormat = v.Count > 60000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            overlayMesh.SetVertices(v); overlayMesh.SetUVs(0, uv); overlayMesh.SetColors(col); overlayMesh.SetTriangles(tri, 0);
            overlayMesh.RecalculateBounds();
        }

        void ClearCells() { ShowCells(new List<(Cell, Color)>()); aimFrom = null; }

        // Arc de visée affiché tant que la souris reste sur une cible.
        PawnView aimFrom, aimTo; bool aimOk, forcedHover;
        void LateUpdate()
        {
            if (fx == null) return;
            if (aimFrom != null && aimTo != null && aimFrom.unit.IsOnBoard && aimTo.unit.IsOnBoard)
                fx.AimArc(aimFrom.transform.position + Vector3.up * (aimFrom.Height * 0.8f), aimTo.BodyPosition, aimOk);
            else fx.HideAimArc();
        }

        // --- Vitesse -------------------------------------------------------------------

        void SetFast(bool on) { GameConfig.fast = on; ApplySpeed(); }

        void ApplySpeed()
        {
            float b = GameConfig.fast ? FastSpeed : 1f;
            // Le tour des autres (ordinateur, profs, neutres) se joue un peu plus vite que le sien.
            if (advancing) b *= OthersSpeed;
            Time.timeScale = skipping ? SkipSpeed : b;
        }

        /// Clic ou Espace pendant le tour des autres : on joue la suite en accéléré.
        void SkipOthers()
        {
            if (skipping || !advancing || over) return;
            skipping = true;
            ApplySpeed();
            hud.SetHint("Accéléré jusqu'à ton tour…");
        }

        // --- Entrées ------------------------------------------------------------------

        void Update()
        {
            if (hud == null) return;
            var mouse = Input.mousePosition;
            bool overUi = hud.Over(mouse) || savePanel != null;
            rig.pointerBlocked = overUi;
            rig.inputEnabled = savePanel == null;
            if (savePanel != null) { if (Input.GetKeyDown(KeyCode.Escape)) savePanel.Close(); return; }
            if (advancing && ((Input.GetMouseButtonDown(0) && !overUi) || Input.GetKeyDown(KeyCode.Space))) { SkipOthers(); return; }
            if (Input.GetMouseButtonDown(0) && !overUi && CanAct)
            {
                var c = MouseCell(mouse);
                if (c.HasValue) StartCoroutine(Click(c.Value));
            }
            else if (CanAct && !overUi && !forcedHover && (mouse != lastMouse || lastHoverCell == null))
            {
                var c = MouseCell(mouse);
                if (c.HasValue && c != lastHoverCell) { lastHoverCell = c; Hover(c.Value); }
            }
            lastMouse = mouse;
            if (overUi) Cursors.Apply(Cursors.Kind.Default);
            Keys();
            // Pendant les animations et le tour des autres, plus de viseur : on ne peut pas tirer.
            if (!CanAct) Cursors.Apply(Cursors.Kind.Default);
        }

        void Keys()
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) StartCoroutine(EndTurn());
            if (Input.GetKeyDown(KeyCode.M)) { GameConfig.MusicOn = !GameConfig.MusicOn; Sound.RefreshSettings(); hud.SetMusic(GameConfig.MusicOn); }
            if (Input.GetKeyDown(KeyCode.R) && CanAct) { watering = !watering; hud.SetWatering(watering); RefreshCursor(); }
            if (Input.GetKeyDown(KeyCode.P)) StartCoroutine(Project());
            if (Input.GetKeyDown(KeyCode.Tab)) SelectNext();
            if (Input.GetKeyDown(KeyCode.V)) { SetFast(!GameConfig.fast); hud.SetFast(GameConfig.fast); }
            if (Input.GetKeyDown(KeyCode.F1) || Input.GetKeyDown(KeyCode.H)) hud.ToggleHelp();
            if (Input.GetKeyDown(KeyCode.F5)) OpenSavePanel();
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (hud.HelpOpen) hud.ToggleHelp();
                else if (pushCart != null) { pushCart = null; RefreshAll(); hud.SetHint("Poussée annulée."); }
                else Select(null);
            }
        }

        bool CanAct => !busy && !over && humanTeams.Contains(state.currentTeam);

        /// Recalcule le viseur sous la souris (bascule tir / arrosage sans bouger la souris).
        void RefreshCursor()
        {
            if (!CanAct) return;
            var c = MouseCell(Input.mousePosition);
            if (c.HasValue) Hover(c.Value);
        }

        Cell? MouseCell(Vector3 screen)
        {
            // Un personnage sous le curseur passe avant le décor : on vise son corps, pas ses pieds.
            // Sauf pendant une poussée de chariot : on choisit une case de sol.
            if (pushCart == null)
            {
                var pc = PawnUnder(screen);
                if (pc.HasValue) return pc;
            }
            // On vise d'abord le dessus des tables, puis le sol.
            foreach (var h in new[] { BoardView.TableHeight, 0f })
            {
                if (!rig.GroundPoint(screen, h, out var p)) continue;
                var c = Grid.CellAt(p);
                if (h > 0f && !state.board.IsTable(c)) continue;
                if (state.board.InBounds(c)) return c;
            }
            return null;
        }

        /// Case du pion dont la silhouette (des pieds à la tête, projetée à l'écran) est sous le curseur.
        Cell? PawnUnder(Vector3 screen)
        {
            Cell? best = null;
            float bestDepth = float.PositiveInfinity;
            var cam = rig.cam;
            foreach (var p in pawns.Values)
            {
                if (!p.gameObject.activeInHierarchy || !p.unit.IsOnBoard) continue;
                var feet = cam.WorldToScreenPoint(p.transform.position);
                var head = cam.WorldToScreenPoint(p.HeadPosition);
                float halfW = Mathf.Max(10f, Mathf.Abs(head.y - feet.y) * 0.28f);
                if (screen.y > head.y + 4f || screen.y < feet.y - 6f || Mathf.Abs(screen.x - Mathf.Lerp(feet.x, head.x, 0.5f)) > halfW) continue;
                float depth = Vector3.Distance(cam.transform.position, p.transform.position);
                if (depth < bestDepth) { bestDepth = depth; best = p.unit.pos; }
            }
            return best;
        }

        /// Amène la caméra sur un point s'il est hors du centre de l'écran (actions de l'ordinateur).
        IEnumerator Focus(Vector3 world, bool force = false)
        {
            var screen = rig.cam.WorldToScreenPoint(world);
            // Zone centrale de l'écran, le bas étant pris par l'interface.
            var inner = new Rect(Screen.width * 0.14f, Screen.height * 0.30f, Screen.width * 0.72f, Screen.height * 0.56f);
            if (inner.Contains(new Vector2(screen.x, screen.y)) && !force) yield break;
            float a = rig.angle * Mathf.Deg2Rad;
            var toward = new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a));
            var goal = new Vector3(world.x, 0, world.z) + toward * rig.zoom * 0.1f;
            // On garde la cible dans le plateau pour ne pas montrer surtout du vide.
            goal.x = Mathf.Clamp(goal.x, 8f, state.board.width - 9f);
            goal.z = -Mathf.Clamp(-goal.z, 8f, state.board.height - 9f);
            var from = rig.target;
            for (float t = 0; t < 0.35f; t += Time.deltaTime)
            {
                rig.target = Vector3.Lerp(from, goal, View.Tween.SineInOut(t / 0.35f));
                rig.Apply();
                yield return null;
            }
            rig.target = goal;
            rig.Apply();
        }

        // --- Sélection et survol ----------------------------------------------------------

        bool IsMine(Unit u) => u != null && u.team == state.currentTeam && u.IsControllable && u.kind != Kind.Cart;

        Unit VisibleUnitAt(Cell c)
        {
            var u = state.UnitAt(c);
            if (u != null && pawns.TryGetValue(u.id, out var p) && !p.shown) return null;
            return u;
        }

        void Select(Unit u)
        {
            if (selected != null && pawns.TryGetValue(selected.id, out var old)) old.SetSelected(false);
            selected = u;
            pushCart = null;
            if (u != null) pawns[u.id].SetSelected(true);
            else Cursors.Apply(Cursors.Kind.Default);
            RefreshAll();
            lastHoverCell = null;
        }

        void Pick(Unit u)
        {
            if (u == null || !CanAct || !IsMine(u)) return;
            Select(u);
            StartCoroutine(Focus(pawns[u.id].transform.position));
        }

        void SelectFirst()
        {
            if (!humanTeams.Contains(state.currentTeam)) return;
            foreach (var u in state.units) if (IsMine(u)) { Select(u); return; }
            Select(null);
        }

        /// Tab : élève suivant qui peut encore agir.
        void SelectNext()
        {
            if (!CanAct) return;
            var mine = state.units.Where(IsMine).ToList();
            if (mine.Count == 0) return;
            int start = mine.IndexOf(selected);
            for (int i = 1; i <= mine.Count; i++)
            {
                var u = mine[((start + i) % mine.Count + mine.Count) % mine.Count];
                if (u.ap > 0 || !u.hasShot) { Pick(u); return; }
            }
        }

        void SetHovered(PawnView p, string text = "")
        {
            if (hovered != null && hovered != p) hovered.SetHover(false);
            hovered = p;
            if (p != null) p.SetHover(true, text);
        }

        string HoverText(Unit u) => $"{(u.kind == Kind.Student ? u.name : Who(u))}  {u.moral}";

        /// Survol d'une case : surbrillances, bulle d'aide, et viseur quand une cible est sous la souris.
        void Hover(Cell c)
        {
            wantCursor = Cursors.Kind.Default;
            HoverCell(c);
            Cursors.Apply(wantCursor);
        }

        static readonly Color White70 = new Color(1, 1, 1, 0.7f), Grey = new Color(0.5f, 0.5f, 0.5f, 0.6f), Violet = new Color(0.7f, 0.4f, 1f, 0.85f);

        void HoverCell(Cell c)
        {
            aimFrom = null;
            var target = VisibleUnitAt(c);
            if (target != null && target.kind != Kind.Cart) SetHovered(pawns[target.id], HoverText(target));
            else SetHovered(null);
            if (selected == null)
            {
                ClearCells();
                hud.SetHint(target == null || !IsMine(target) ? "Clique sur un de tes élèves" : "Clic : choisir " + target.name);
                return;
            }
            if (pushCart != null) { HoverPush(c); return; }
            if (target != null && IsMine(target) && target != selected)
            {
                ShowCells(new List<(Cell, Color)> { (c, White70) });
                hud.SetHint("Clic : choisir " + target.name);
                return;
            }
            if (target != null && target != selected && target.kind != Kind.Cart)
            {
                var reason = Combat.CannotShootReason(state, selected, target, watering);
                var traj = Trajectory.Cells(selected.pos, target.pos);
                var color = reason == "" ? new Color(1, 0.3f, 0.2f, 0.85f) : Grey;
                wantCursor = reason == "" ? (watering ? Cursors.Kind.Water : Cursors.Kind.Aim) : Cursors.Kind.Blocked;
                ShowCells(traj.Select(p => (p, color)).ToList());
                aimFrom = pawns[selected.id]; aimTo = pawns[target.id]; aimOk = reason == "";
                int dist = Board.Distance(selected.pos, target.pos);
                if (reason == "")
                {
                    string what = watering ? "Arroser" : "Lancer sur";
                    string need = watering ? $"à battre {dist + Combat.MinCx(state, true)}" : $"à battre {dist} + CX du projectile";
                    hud.SetHint($"{what} {Who(target)} : distance {dist}, {need} ({state.data.ApCost(watering ? "arrosage" : "tir")} PA). Chances : {ChanceWord(selected, dist)}");
                }
                else hud.SetHint(ReasonText(reason));
                if (ProjectionTargets().Contains(target))
                {
                    string who = target.kind == Kind.Student ? target.name : Capitalize(Who(target));
                    hud.SetHint(who + " : vous êtes assez nombreux autour. P ou PROJETER pour le jeter dans le plat du jour !");
                }
                return;
            }
            if (target != null && target.kind == Kind.Cart)
            {
                var why = CannotPushReason(target);
                if (why == "")
                {
                    hud.SetHint($"Clic : pousser ce chariot ({CartMax} cases max, {state.data.ApCost("pousser_chariot")} PA, pas de tir ensuite)");
                    ShowCells(new List<(Cell, Color)> { (c, new Color(1, 0.8f, 0.2f, 0.8f)) });
                }
                else
                {
                    hud.SetHint(why);
                    ShowCells(new List<(Cell, Color)> { (c, Grey) });
                }
                return;
            }
            if (Movement.CanClimb(state, selected, c))
            {
                ShowCells(new List<(Cell, Color)> { (c, Violet) });
                hud.SetHint("Monter sur la table : tout le tour, pas de tir");
                return;
            }
            if (Movement.CanDescend(state, selected, c))
            {
                ShowCells(new List<(Cell, Color)> { (c, Violet) });
                hud.SetHint("Descendre de la table : tout le tour");
                return;
            }
            var reach = Movement.Reachable(state, selected);
            var cells = new List<(Cell, Color)>();
            int shotCost = state.data.ApCost("tir");
            var threat = AutoPawns.ThreatCells(state, viewerTeam);
            foreach (var kv in reach)
            {
                if (kv.Key == selected.pos) continue;
                // Vert : il restera de quoi tirer ; jaune : déplacement seul ; rouge : à portée d'un prof ou du cuisinier.
                bool keepsShot = !selected.hasShot && selected.ap - kv.Value >= shotCost;
                var color = keepsShot ? new Color(0.25f, 0.95f, 0.4f, 0.46f) : new Color(1f, 0.85f, 0.2f, 0.44f);
                if (threat.Contains(kv.Key)) color = new Color(1f, 0.25f, 0.2f, 0.5f);
                cells.Add((kv.Key, color));
            }
            if (reach.ContainsKey(c) && c != selected.pos)
            {
                foreach (var p in Movement.PathTo(state, selected, c)) cells.Add((p, new Color(0.1f, 0.6f, 1f, 0.95f)));
                string warn = threat.Contains(c) ? "  Attention : à portée d'un prof ou du cuisinier !" : "";
                if (state.board.IsPuddle(c)) warn = $"  Flaque : {state.data.rules.O("points_action").I("flaque")} PA la case." + warn;
                hud.SetHint($"Aller ici : {reach[c]} PA (il en restera {selected.ap - reach[c]}).{warn}");
            }
            else hud.SetHint($"{selected.name} : {selected.ap} PA");
            ShowCells(cells);
        }

        static string Capitalize(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        // --- Actions du joueur ------------------------------------------------------------

        IEnumerator Click(Cell c)
        {
            var target = VisibleUnitAt(c);
            if (IsMine(target)) { Select(target); yield break; }
            if (selected == null) yield break;
            hud.ClearNote();
            List<Ev> events;
            if (pushCart != null)
            {
                if (c == pushCart.pos)
                {
                    // Nouveau clic sur le chariot : on renonce à le pousser.
                    pushCart = null;
                    RefreshAll();
                    hud.SetHint("Poussée annulée.");
                    yield break;
                }
                if (!CartTargets().Contains(c))
                {
                    // Case impossible : on reste en mode poussée et on explique.
                    hud.ShowNote($"Le chariot ne peut pas aller là : case libre à {CartMax} cases au plus (cases jaunes). Clic sur le chariot ou Échap pour annuler.", 4f);
                    yield break;
                }
                events = GameActions.PushCart(state, selected, pushCart, c);
                pushCart = null;
                if (events.Count > 0) pushedThisTurn[selected.id] = "Pas de tir après avoir poussé un chariot.";
                if (events.Count == 0) { RefreshAll(); yield break; }
            }
            else if (target != null && target.kind == Kind.Cart)
            {
                var why = CannotPushReason(target);
                if (why != "") { hud.ShowNote(why, 4f); yield break; }
                pushCart = target;
                ShowCells(CartTargets().Select(p => (p, new Color(1, 0.8f, 0.2f, 0.55f))).ToList());
                hud.ShowNote($"Choisis une case jaune où pousser le chariot ({CartMax} cases max). Clic sur le chariot ou Échap pour annuler.", 3f);
                yield break;
            }
            else if (target != null && target != selected)
            {
                var reason = Combat.CannotShootReason(state, selected, target, watering);
                if (reason != "") { hud.SetHint(ReasonText(reason)); yield break; }
                events = GameActions.Shoot(state, selected, target, watering);
            }
            else if (Movement.CanClimb(state, selected, c))
            {
                events = GameActions.Climb(state, selected, c);
                pushedThisTurn[selected.id] = "Monter sur une table prend tout le tour : pas de tir.";
            }
            else if (Movement.CanDescend(state, selected, c))
            {
                events = GameActions.Descend(state, selected, c);
                pushedThisTurn[selected.id] = "Descendre d'une table prend tout le tour : pas de tir.";
            }
            else events = GameActions.Move(state, selected, c);
            if (events.Count == 0) yield break;
            yield return Run(events);
        }

        /// Joue des événements puis rend la main (ou termine la partie).
        IEnumerator Run(List<Ev> events)
        {
            busy = true;
            ClearCells();
            hud.SetHint("");
            yield return Play(events);
            if (watering) { watering = false; hud.SetWatering(false); }
            if (CheckOver()) yield break;
            busy = false;
            RefreshAll();
            lastHoverCell = null;
            if (endQueued) { endQueued = false; StartCoroutine(EndTurn()); }
        }

        // --- Chariots -----------------------------------------------------------------------

        int CartMax => state.data.Rule("chariot_cases_max");

        /// Pourquoi l'élève choisi ne peut pas pousser ce chariot ("" s'il le peut).
        string CannotPushReason(Unit cart)
        {
            int cost = state.data.ApCost("pousser_chariot");
            if (!Board.Adjacent(selected.pos, cart.pos))
                return $"Chariot : va au contact (case voisine) pour le pousser de {CartMax} cases. {cost} PA, pas de tir ensuite.";
            if (selected.onTable) return "Descends de la table pour pousser le chariot.";
            if (selected.hasShot)
                return pushedThisTurn.TryGetValue(selected.id, out var w) ? w : $"{selected.name} a déjà tiré ce tour : on ne pousse pas un chariot après un tir.";
            if (selected.ap < cost) return $"Pousser un chariot coûte {cost} PA : il n'en reste que {selected.ap} à {selected.name}.";
            if (CartTargets(cart).Count == 0) return "Ce chariot est coincé : aucune case libre autour.";
            return "";
        }

        /// Cases où le chariot (par défaut celui en cours de poussée) peut aller.
        List<Cell> CartTargets(Unit cart = null)
        {
            cart ??= pushCart;
            return Movement.Reachable(state, cart, CartMax).Keys.Where(k => k != cart.pos).ToList();
        }

        void HoverPush(Cell c)
        {
            var targets = CartTargets();
            var cells = targets.Select(p => (p, new Color(1, 0.8f, 0.2f, 0.45f))).ToList();
            if (c == pushCart.pos)
            {
                cells.Add((c, new Color(1, 0.3f, 0.2f, 0.7f)));
                hud.SetHint("Clic sur le chariot : annuler la poussée");
            }
            else if (targets.Contains(c))
            {
                foreach (var p in Movement.PathTo(state, pushCart, c)) cells.Add((p, new Color(1, 0.65f, 0f, 0.95f)));
                hud.SetHint($"Pousser le chariot ici ({state.data.ApCost("pousser_chariot")} PA, pas de tir ce tour)");
            }
            else hud.SetHint($"Choisis une case jaune ({CartMax} cases max). Clic sur le chariot ou Échap : annuler.");
            ShowCells(cells);
        }

        // --- Projection ------------------------------------------------------------------------

        /// Victimes que la bande active peut projeter dans un bac ou un chariot.
        List<Unit> ProjectionTargets()
        {
            var o = new List<Unit>();
            foreach (var v in ProjectionCandidates())
            {
                var team = GameActions.ProjectionTeam(state, state.currentTeam, v);
                if (team.Count > 0 && SpecialActions.CannotProjectReason(state, team, v) == "") o.Add(v);
            }
            return o;
        }

        /// Ennemis visibles qu'on pourrait un jour projeter (pas les siens, pas les chariots, pas les élèves pris).
        List<Unit> ProjectionCandidates() => state.units.Where(v =>
            v.IsOnBoard && v.kind != Kind.Cart && v.team != state.currentTeam && v.status != Status.Captured
            && !(pawns.TryGetValue(v.id, out var p) && !p.shown)).ToList();

        string ProjectionRuleText()
        {
            var req = state.data.rules.O("projection_eleves_requis");
            return $"Projeter : {req.I("eleve")} élèves de ta bande au contact d'un élève ennemi ({req.I("prof")} pour un prof, {req.I("cuisinier")} pour le cuisinier), la victime à {state.data.Rule("distance_max_bac")} cases au plus d'un bac ou d'un chariot. {state.data.ApCost("projection")} PA chacun, puis 1D6 : de 1 à {state.data.RollThreshold("projection_max")}, dans le plat du jour !";
        }

        /// Explique ce qui manque pour la projection la plus proche d'être possible.
        string ProjectionHelp()
        {
            int maxDist = state.data.Rule("distance_max_bac");
            int cost = state.data.ApCost("projection");
            Unit best = null;
            int bestMissing = 1 << 20, bestHave = 0;
            foreach (var v in ProjectionCandidates())
            {
                if (state.DistanceToNearestContainer(v.pos) > maxDist) continue;
                int have = GameActions.ProjectionTeam(state, state.currentTeam, v).Count;
                int missing = SpecialActions.RequiredAttackers(state, v) - have;
                if (missing < bestMissing) { best = v; bestMissing = missing; bestHave = have; }
            }
            if (best != null && bestHave == 0)
                return $"Personne à projeter : aucun de tes élèves n'est au contact d'un ennemi proche d'un bac ou d'un chariot. Il faut s'y mettre à {state.data.rules.O("projection_eleves_requis").I("eleve")} autour de lui (plus pour un adulte).";
            if (best == null)
                return $"Personne à projeter : aucun ennemi en vue n'est à {maxDist} cases d'un bac ou d'un chariot. Astuce : pousse un chariot à côté de lui, puis entoure-le à plusieurs.";
            return $"Pour projeter {(best.kind != Kind.Student ? Who(best) : best.name)} (près d'un bac ou d'un chariot) : {bestHave} de tes élèves au contact avec {cost} PA, il en faut {SpecialActions.RequiredAttackers(state, best)}. Il en manque {bestMissing}.";
        }

        IEnumerator Project()
        {
            if (!CanAct) yield break;
            var targets = ProjectionTargets();
            if (targets.Count == 0)
            {
                hud.ShowNote(ProjectionHelp(), 8f);
                hud.LogLine(ProjectionRuleText());
                yield break;
            }
            hud.ClearNote();
            var victim = targets[0];
            if (selected != null) foreach (var v in targets) if (Board.Adjacent(selected.pos, v.pos)) victim = v;
            yield return Run(GameActions.Project(state, state.currentTeam, victim));
        }

        IEnumerator EndTurn()
        {
            if (!CanAct)
            {
                // Pendant l'animation d'une action du joueur, on garde l'appui pour la fin de l'animation.
                if (busy && !over && !advancing && humanTeams.Contains(state.currentTeam)) endQueued = true;
                yield break;
            }
            busy = true;
            Select(null);
            yield return Advance();
        }

        /// Termine le tour de la bande active puis enchaîne jusqu'au prochain joueur humain.
        IEnumerator Advance()
        {
            busy = true;
            advancing = true;
            ApplySpeed();
            endQueued = false;
            pushedThisTurn.Clear();
            SetHovered(null);
            hud.SetHint(opponents.Count > 0 ? "Clic ou Espace : accélérer" : "");
            while (true)
            {
                var events = TurnFlow.EndTeamTurn(state);
                yield return Play(events);
                if (CheckOver()) yield break;
                if (opponents.TryGetValue(state.currentTeam, out var bot))
                {
                    yield return AiTurn(bot);
                    if (CheckOver()) yield break;
                    continue;
                }
                break;
            }
            // Le tour des autres est fini : on rend la main à vitesse normale.
            EndSkip();
            if (humanTeams.Count > 1) yield return hud.ShowPassScreen(state.currentTeam);
            viewerTeam = humanTeams.Contains(state.currentTeam) ? state.currentTeam : viewerTeam;
            busy = false;
            Autosave();
            SelectFirst();
            if (selected != null) yield return Focus(pawns[selected.id].transform.position);
        }

        // --- Sauvegarde ----------------------------------------------------------------------

        JObj SaveEntry()
        {
            var st = new JObj();
            foreach (var kv in stats)
            {
                var o = new JObj();
                foreach (var s in kv.Value) o[s.Key] = s.Value;
                st[kv.Key.ToString()] = o;
            }
            var now = DateTime.Now;
            return new JObj
            {
                ["date"] = $"{now.Day:00}/{now.Month:00} à {now.Hour:00}h{now.Minute:00}",
                ["config"] = new JObj
                {
                    ["solo"] = GameConfig.solo, ["difficulty"] = GameConfig.difficulty, ["players"] = GameConfig.players, ["seed"] = seed.ToString(CultureInfo.InvariantCulture),
                    ["level"] = levelPath, ["campaign"] = year != null, ["service"] = service.Get("id", "") as string ?? "", ["level_name"] = level.name,
                },
                ["stats"] = st,
                ["unit_stats"] = UnitStatsJson(),
                ["state"] = SaveGame.ToJson(state),
            };
        }

        JObj UnitStatsJson()
        {
            var o = new JObj();
            foreach (var kv in unitStats) o[kv.Key.ToString()] = new JObj { ["touches"] = kv.Value.touches, ["satures"] = kv.Value.satures };
            return o;
        }

        /// Début de chaque tour du joueur : la reprise automatique suit la partie.
        void Autosave()
        {
            if (!over && humanTeams.Contains(state.currentTeam) && !hudAuto) SaveSlots.Write("auto", SaveEntry());
        }

        void OpenSavePanel()
        {
            if (!CanAct) { hud.SetHint("On sauvegarde pendant son tour, quand rien ne bouge."); return; }
            if (savePanel != null) { if (Input.GetKeyDown(KeyCode.Escape)) savePanel.Close(); return; }
            savePanel = SavePanel.Open(hud.root, true, key =>
            {
                bool ok = SaveSlots.Write(key, SaveEntry());
                savePanel = null;
                hud.SetHint(ok ? $"Partie sauvegardée : {SaveSlots.Title(key).ToLowerInvariant()}." : "La sauvegarde a échoué.");
                if (ok) hud.LogLine($"Partie sauvegardée ({SaveSlots.Title(key).ToLowerInvariant()}).");
            }, () => savePanel = null);
        }

        void EndSkip()
        {
            advancing = false;
            skipping = false;
            ApplySpeed();
            hud.SetHint("");
        }

        IEnumerator AiTurn(Opponent bot)
        {
            RefreshAll();
            for (int guard = 0; guard < 200; guard++)
            {
                var events = bot.PlayNext(state);
                if (events.Count == 0) break;
                yield return Play(events);
                if (state.GetOutcome().over) break;
                yield return Hud.Wait(0.12f);
            }
        }

        bool CheckOver()
        {
            var o = state.GetOutcome();
            if (!o.over) return false;
            over = true;
            busy = true;
            EndSkip();
            Select(null);
            StartCoroutine(ShowGameOver(o));
            return true;
        }

        IEnumerator ShowGameOver(Outcome o)
        {
            int winner = o.winner;
            string title = "PERSONNE NE GAGNE";
            var color = Bd.Hex("9a9a9a");
            bool won = false;
            if (winner >= 0)
            {
                if (GameConfig.solo)
                {
                    won = humanTeams.Contains(winner);
                    title = won ? "VICTOIRE !" : "COLLÉ JUSQU'À JUIN !";
                    color = won ? Bd.Hex("3fb950") : Bd.Red;
                }
                else
                {
                    won = true;
                    title = Bd.TeamName(winner).ToUpperInvariant() + " GAGNE !";
                    color = Bd.TeamColor(winner);
                }
            }
            string intro = "";
            switch (o.reason)
            {
                case "dernier": intro = $"La {Bd.TeamName(winner).ToLowerInvariant()} est la dernière dans la cantine."; break;
                case "sonnerie": intro = winner >= 0 ? "La sonnerie a retenti. La bande qui a le plus chahuté les autres l'emporte." : "La sonnerie a retenti sur une égalité parfaite."; break;
                case "personne": intro = "Plus un seul élève dans la cantine : les profs ont gagné."; break;
            }
            var teams = new List<int>();
            var rows = new List<List<string>>
            {
                new List<string> { "Chahut (moral fait perdre)" }, new List<string> { "Élèves encore à table" }, new List<string> { "Moral restant" },
                new List<string> { "Tirs réussis" }, new List<string> { "Adversaires saturés" }, new List<string> { "Emmenés par un prof" }, new List<string> { "Plongés dans le plat du jour" },
            };
            for (int t = 0; t < state.teamCount; t++)
            {
                var st = stats[t];
                teams.Add(t);
                rows[0].Add((state.chahut.TryGetValue(t, out var ch) ? ch : 0).ToString());
                rows[1].Add(state.StudentsLeft(t).Count.ToString());
                rows[2].Add(state.TeamMoral(t).ToString());
                rows[3].Add($"{st["touches"]} sur {st["tirs"]}");
                rows[4].Add(st["satures"].ToString());
                rows[5].Add(st["emmenes"].ToString());
                rows[6].Add(st["plonges"].ToString());
            }
            string comment = "";
            if (GameConfig.solo) comment = $"Difficulté « {GameSetup.Difficulties().O(GameConfig.difficulty).S("nom")} ». Appréciation : {Appreciation(won)}";
            if (year != null) comment = FinishService(won) + "  " + comment;
            Sound.Ambience(false);
            if (o.reason == "sonnerie")
            {
                Sound.Play("sonnerie");
                yield return hud.ShowBanner("DRIIIING !", Bd.Yellow, "Fin du service", 1.2f);
            }
            Sound.Play(won ? "victoire" : "defaite");
            StartCoroutine(EndReactions(winner));
            hud.ShowGameOver(title, color, intro, teams, rows, comment, year != null);
        }

        /// Fin de partie : les gagnants sautent de joie, les autres baissent la tête, en boucle sous le bilan.
        IEnumerator EndReactions(int winner)
        {
            while (this != null)
            {
                foreach (var p in pawns.Values)
                {
                    if (!p.unit.IsOnBoard || p.unit.kind != Kind.Student) continue;
                    if (winner >= 0 && p.unit.team == winner) { if (UnityEngine.Random.value < 0.6f) p.Cheer(1.2f); }
                    else p.Sulk(2.2f);
                }
                yield return new WaitForSecondsRealtime(1.6f);
            }
        }

        /// Fin d'un service de l'année : expérience de chaque élève de la bande, colles, mois suivant.
        string FinishService(bool won)
        {
            int team = humanTeams[0];
            var results = new Dictionary<string, Campaign.StudentResult>();
            foreach (var u in state.units)
                if (u.kind == Kind.Student && u.team == team && !u.rallied)
                {
                    var st = unitStats.TryGetValue(u.id, out var x) ? x : (0, 0);
                    results[u.name] = new Campaign.StudentResult { touches = st.Item1, satures = st.Item2, fin = Campaign.EndStatus(u) };
                }
            bool wasDone = year.progress.Get("termine", false) is bool b && b;
            var gains = year.FinishService(service.S("id"), results, won, state.chahut.TryGetValue(team, out var ch) ? ch : 0);
            CampaignStore.SaveYear(year);
            SaveSlots.Erase("auto"); // le service est fini : plus rien à reprendre
            GameConfig.lastWon = won;
            GameConfig.lastGains = gains;
            GameConfig.showBulletin = won && !wasDone && year.progress.Get("termine", false) is bool d && d;
            int total = 0, colles = 0;
            foreach (var g in gains.Values) { total += g.xp; if (g.colle) colles++; }
            string text = $"Année scolaire : {total} points d'expérience pour la bande";
            if (colles > 0) text += $", {colles} élève{(colles > 1 ? "s" : "")} collé{(colles > 1 ? "s" : "")} pour le prochain service";
            return text + ".";
        }

        string Appreciation(bool won)
        {
            var mine = stats[humanTeams[0]];
            if (won && mine["satures"] >= 3) return "« Élément perturbateur d'une redoutable efficacité. »";
            if (won) return "« A su rester à table plus longtemps que les autres. »";
            if (mine["touches"] >= 10) return "« Vise bien, mais se fait toujours prendre. »";
            return "« Peut mieux faire. Doit apprendre à courir. »";
        }

        // --- Mise en scène des événements ------------------------------------------------------

        IEnumerator Play(List<Ev> events)
        {
            int i = 0;
            while (i < events.Count)
            {
                var e = events[i];
                if (IsParallel(e))
                {
                    var group = new List<Ev>();
                    while (i < events.Count && IsParallel(events[i])) { group.Add(events[i]); i++; }
                    yield return PlayGroup(group);
                    continue;
                }
                yield return PlayOne(e);
                i++;
            }
            RefreshAll();
        }

        static bool IsParallel(Ev e) => (e.parallel ?? false) || (e.type == "exit" && e.reason == "fuite");

        /// Fuyards : tout le monde court en même temps.
        IEnumerator PlayGroup(List<Ev> group)
        {
            float longest = 0f;
            var byUnit = new Dictionary<int, List<Ev>>();
            foreach (var e in group)
            {
                int id = e.id.Value;
                if (!byUnit.ContainsKey(id)) byUnit[id] = new List<Ev>();
                byUnit[id].Add(e);
            }
            foreach (var kv in byUnit)
            {
                bool seen = false;
                float time = 0f;
                foreach (var e in kv.Value)
                {
                    if (e.type == "move")
                    {
                        time += StepTime * e.path.Count;
                        seen = seen || CellSeen(e.from.Value) || CellSeen(e.path[e.path.Count - 1]);
                    }
                    else
                    {
                        time += 0.25f;
                        seen = seen || CellSeen(e.cell.Value);
                    }
                }
                if (seen)
                {
                    longest = Mathf.Max(longest, time);
                    StartCoroutine(PlaySequence(kv.Value));
                }
                else pawns[kv.Key].Refresh();
            }
            if (longest > 0f) yield return Hud.Wait(longest + 0.05f);
        }

        IEnumerator PlaySequence(List<Ev> seq) { foreach (var e in seq) yield return PlayOne(e); }

        bool CellSeen(Cell c) => Visibility.CanSee(state, viewerTeam, c);

        IEnumerator PlayOne(Ev e)
        {
            CountExits(e);
            switch (e.type)
            {
                case "move": yield return PlayMove(e); break;
                case "shot": yield return PlayShot(e); break;
                case "climb": case "descend": yield return PlayClimb(e); break;
                case "push": yield return PlayPush(e); break;
                case "project": yield return PlayProject(e); break;
                case "exit": yield return PlayExit(e); break;
                case "spawn": yield return PlaySpawn(e); break;
                case "capture": yield return PlayCapture(e); break;
                case "plunge": yield return PlayPlunge(e); break;
                case "cook_wakes": yield return PlayCookWakes(e); break;
                case "neutrals_leave": PlayNeutralsLeave(e); break;
                case "turn": yield return PlayTurn(e); break;
            }
        }

        /// Pour le bulletin de fin : élèves emmenés par un prof ou plongés par le cuisinier.
        void CountExits(Ev e)
        {
            var victims = new List<int>();
            string key = "";
            if (e.type == "exit" && e.reason == "prof") { victims = e.captives ?? new List<int>(); key = "emmenes"; }
            else if (e.type == "plunge" && (e.success ?? false)) { victims = new List<int> { e.victimId.Value }; key = "plonges"; }
            foreach (var id in victims)
            {
                var v = state.GetUnit(id);
                if (v != null && v.kind == Kind.Student && stats.ContainsKey(v.team)) stats[v.team][key]++;
            }
        }

        IEnumerator Tween(Transform t, Vector3 to, float time, Func<float, float> ease = null)
        {
            var from = t.localPosition;
            for (float k = 0; k < time; k += Time.deltaTime)
            {
                float x = k / time;
                t.localPosition = Vector3.LerpUnclamped(from, to, ease != null ? ease(x) : x);
                yield return null;
            }
            t.localPosition = to;
        }

        IEnumerator Scale(Transform t, Vector3 to, float time, Func<float, float> ease = null)
        {
            var from = t.localScale;
            for (float k = 0; k < time; k += Time.deltaTime)
            {
                float x = k / time;
                t.localScale = Vector3.LerpUnclamped(from, to, ease != null ? ease(x) : x);
                yield return null;
            }
            t.localScale = to;
        }

        IEnumerator PlayMove(Ev e)
        {
            var pawn = pawns[e.id.Value];
            var path = e.path;
            var unit = pawn.unit;
            if (!(CellSeen(e.from.Value) || CellSeen(path[path.Count - 1])) && unit.team != viewerTeam) { pawn.Refresh(); yield break; }
            pawn.gameObject.SetActive(true);
            float height = unit.onTable ? BoardView.TableHeight : 0f;
            pawn.transform.localPosition = Grid.World(e.from.Value, height);
            if (!(e.parallel ?? false) && !humanTeams.Contains(unit.team)) yield return Focus(pawn.transform.position);
            var captives = e.captives ?? new List<int>();
            pawn.Walk(true);
            foreach (var cid in captives)
                if (pawns.TryGetValue(cid, out var cp)) { cp.gameObject.SetActive(true); StartCoroutine(FollowPath(cp, path)); }
            var prev = e.from.Value;
            int step = 0;
            foreach (var p in path)
            {
                pawn.SetFacing(new Vector2(p.x - prev.x, p.y - prev.y));
                yield return Tween(pawn.transform, Grid.World(p, height), StepTime);
                // Un petit nuage de poussière de temps en temps sous les semelles.
                if (++step % 3 == 0 && height == 0f) fx.Puff(pawn.transform.position, 0.32f);
                prev = p;
            }
            pawn.Walk(false);
            if (unit.status == Status.Saturated || unit.status == Status.Fleeing) fx.Puff(pawn.transform.position, 0.6f);
            RefreshFog();
        }

        IEnumerator FollowPath(PawnView cp, List<Cell> path)
        {
            foreach (var p in path) yield return Tween(cp.transform, Grid.World(p, 0f) + Grid.Dir(new Vector2(0.45f, 0.2f)), StepTime);
        }

        IEnumerator PlayClimb(Ev e)
        {
            var pawn = pawns[e.id.Value];
            bool up = e.type == "climb";
            var target = Grid.World(e.to.Value, up ? BoardView.TableHeight : 0f);
            pawn.LookAtCell(e.to.Value);
            yield return Tween(pawn.transform, target + new Vector3(0, 0.5f, 0), 0.16f, View.Tween.QuadOut);
            yield return Tween(pawn.transform, target, 0.12f, View.Tween.QuadIn);
            fx.Puff(target, 0.5f);
            if (e.forced ?? false)
            {
                fx.Bubble("Ouille !", pawn.HeadPosition, "cri", 0.9f);
                hud.LogLine(pawn.unit.name + " redescend de la table.");
            }
            else if (up)
            {
                fx.Bubble("Tous aux abris !", pawn.HeadPosition, "ovale", 1.0f);
                hud.LogLine(pawn.unit.name + " grimpe sur la table !");
            }
            RefreshFog();
        }

        IEnumerator PlayPush(Ev e)
        {
            var cart = pawns[e.cartId.Value];
            var pusher = pawns[e.id.Value];
            pusher.LookAtCell(e.from.Value);
            pusher.Hop(0.2f);
            if (e.path.Count > 0) cart.SetFacing(new Vector2(e.path[0].x - e.from.Value.x, e.path[0].y - e.from.Value.y));
            foreach (var p in e.path) yield return Tween(cart.transform, Grid.World(p), 0.14f);
            hud.LogLine($"{pusher.unit.name} pousse le {cart.unit.name}.");
        }

        IEnumerator PlayShot(Ev e)
        {
            aimFrom = null;
            var r = e.report;
            var shooter = state.GetUnit(e.id.Value);
            var pawn = pawns[shooter.id];
            var victim = r.victimId >= 0 ? state.GetUnit(r.victimId) : null;
            bool byHuman = humanTeams.Contains(shooter.team);
            bool seen = CellSeen(e.from.Value) || CellSeen(e.targetCell.Value);
            StatsShot(shooter, r, victim);
            if (!seen) { foreach (var p in pawns.Values) p.Refresh(); yield break; }
            pawn.gameObject.SetActive(true);
            if (!byHuman) yield return Focus(Vector3.Lerp(Grid.World(e.from.Value), Grid.World(e.targetCell.Value), 0.5f));
            var targetUnit = state.GetUnit(r.targetId);
            pawn.SetFacing(new Vector2(e.targetCell.Value.x - e.from.Value.x, e.targetCell.Value.y - e.from.Value.y));
            float pace = byHuman ? 1f : 0.7f;
            hud.dice.Clear();
            hud.dice.AddText($"{Who(shooter)} vise {Who(targetUnit)} à {r.distance} case{(r.distance > 1 ? "s" : "")}.", 22);
            var proj = state.data.projectiles.ObjOrEmpty(r.projectile ?? "");
            string key = proj.Get("image", r.projectile) as string ?? r.projectile;
            if (r.projectileRoll != null)
            {
                var pr = r.projectileRoll;
                yield return hud.dice.Roll("Projectile", pr, $"= {pr.total} : {r.projectileName} (CX {r.cx})", Color.white, 0.4f * pace);
            }
            else hud.dice.AddText("Arrosage au robinet (CX 0)", 22);
            var dex = r.dexRoll;
            yield return hud.dice.Roll("Dextérité", dex, $"= {dex.total}  contre  {r.distance} + {r.cx} = {r.threshold}", Bd.Red, 0.45f * pace);
            hud.dice.Stamp(r.hit ? "TOUCHÉ !" : "RATÉ…", r.hit ? Bd.Hex("2c9a3f") : Bd.Hex("8a8a8a"));
            yield return Hud.Wait(0.12f * pace);

            // Le projectile part en cloche.
            yield return pawn.ThrowAnim();
            Sound.Play(r.watering ? "robinet" : "lancer", -3f);
            var from = pawn.BodyPosition;
            var landing = e.victimCell.Value;
            var dest = Grid.World(landing, 0.1f);
            if (victim != null && pawns.ContainsKey(victim.id)) dest = pawns[victim.id].BodyPosition;
            else if (state.board.IsTable(landing)) dest.y = BoardView.TableHeight;
            yield return fx.ThrowProjectile(key, from, dest, Mathf.Clamp(0.4f + 0.05f * r.distance, 0.45f, 1f));
            var info = Effects.ImpactInfo(key);
            // Au-dessus de la tête de la victime, pour ne pas cacher son nom ni sa jauge.
            fx.Onomatopoeia(info.sound, dest + new Vector3(0, victim != null ? 2.3f : 0.9f, 0), victim != null ? 1.5f : 1.1f);
            Sound.Play("splat_sol");
            if (!state.board.IsTable(landing)) fx.FloorStain(info.stain, Grid.World(landing), info.color);
            rig.shake = victim != null ? 0.12f : 0.05f;
            var splashCol = PawnView.StainColor(info.stain, info.color);
            float splashFloor = state.board.IsTable(landing) ? BoardView.TableHeight + 0.02f : 0.02f;
            fx.Splash(dest, splashCol, dest - from, victim != null ? (r.damage >= 10 ? 24 : 16) : 10, splashFloor);
            // Le lanceur réagit : bras en l'air si la cible est touchée, dépit sinon.
            if (r.hit && victim != null && victim.team != shooter.team) pawn.Cheer();
            else if (!r.hit) pawn.Sulk();

            if (victim == null)
            {
                fx.FloatingText("RATÉ !", dest + new Vector3(0, 1f, 0), Bd.Hex("d8d8e0"), 72);
                hud.dice.AddText("La nourriture s'écrase par terre.", 22);
                hud.LogLine($"{Who(shooter)} rate {Who(targetUnit)}.");
                yield return Hud.Wait(0.35f * pace);
                yield break;
            }
            var vp = pawns[victim.id];
            vp.HitFlash();
            vp.Stagger(from);
            if (r.damage >= 10 || r.saturated) fx.Stars(vp.transform, vp.Height + 0.25f, 1.8f);
            vp.AddStain(info.stain, info.color, from);
            var dmg = r.damageRoll;
            string prefix = r.hit ? "Dégâts" : "Retombée sur " + Who(victim);
            if (dmg.faces.Count == 0) hud.dice.AddText($"{prefix} : {dmg.total} point de moral", 22);
            else yield return hud.dice.Roll(prefix, dmg, $"= {dmg.total} de moral", Bd.Yellow, 0.35f * pace);
            fx.FloatingText("-" + r.damage, vp.HeadPosition, r.damage < 10 ? Bd.Yellow : Bd.Red, r.damage < 10 ? 84 : 110);
            hud.LogLine($"{Who(shooter)} touche {Who(victim)} : [b]-{r.damage}[/b] ({r.projectileName})");
            vp.Refresh();
            if (r.saturated)
            {
                Sound.Play("beurk");
                fx.Bubble("BEURK !", vp.HeadPosition, "cri", 1.2f, Bd.Hex("3d8a1e"));
                hud.dice.AddText(Who(victim) + " est saturé et file vers la sortie !", 22, Bd.Red);
                hud.LogLine($"[b]{Who(victim)} est saturé ![/b]");
                // Toute la bande du lanceur fête ça.
                foreach (var mate in pawns.Values)
                    if (mate.unit != shooter && mate.unit.team == shooter.team && mate.unit.kind == Kind.Student && mate.unit.IsOnBoard && mate.shown
                        && Board.Distance(mate.unit.pos, shooter.pos) <= 8) mate.Cheer(1.1f);
            }
            switch (r.neutralReaction ?? NeutralReaction.None)
            {
                case NeutralReaction.Rallied:
                    vp.Cheer(1.4f);
                    fx.Bubble("Je suis avec vous !", vp.HeadPosition, "ovale", 1.3f);
                    hud.LogLine($"Un neutre rejoint la {Bd.TeamName(shooter.team).ToLowerInvariant()} !");
                    break;
                case NeutralReaction.Fleeing:
                    fx.Bubble("Au secours !", vp.HeadPosition, "ovale", 1.0f);
                    break;
                case NeutralReaction.Berserk:
                    vp.Cheer(1.0f); vp.Hop(0.5f, 0.3f);
                    fx.Bubble("#@%&§!!", vp.HeadPosition, "cri", 1.4f, Bd.Red);
                    Sound.Play("rires", -6f, 1.3f);
                    hud.LogLine("[b]Un neutre devient BERSERK ![/b]");
                    break;
            }
            yield return Hud.Wait((byHuman ? 0.55f : 0.4f) * pace);
            RefreshFog();
        }

        void StatsShot(Unit shooter, ShotReport r, Unit victim)
        {
            var us = unitStats.TryGetValue(shooter.id, out var x) ? x : (0, 0);
            if (r.hit && victim != null && victim.team != shooter.team) us.Item1++;
            if (victim != null && r.saturated && victim.team != shooter.team) us.Item2++;
            unitStats[shooter.id] = us;
            if (!stats.ContainsKey(shooter.team)) return;
            stats[shooter.team]["tirs"]++;
            if (r.hit) stats[shooter.team]["touches"]++;
            if (victim != null && r.saturated) stats[shooter.team]["satures"]++;
        }

        IEnumerator PlayExit(Ev e)
        {
            var pawn = pawns[e.id.Value];
            var captives = e.captives ?? new List<int>();
            if (!CellSeen(e.cell.Value))
            {
                pawn.Refresh();
                foreach (var cid in captives) pawns[cid].Refresh();
                yield break;
            }
            var names = new List<string>();
            foreach (var cid in captives)
            {
                names.Add(state.GetUnit(cid).name);
                StartCoroutine(Scale(pawns[cid].transform, Vector3.one * 0.01f, 0.25f));
            }
            yield return Scale(pawn.transform, Vector3.one * 0.01f, 0.25f, View.Tween.QuadIn);
            pawn.transform.localScale = Vector3.one;
            foreach (var cid in captives) { pawns[cid].transform.localScale = Vector3.one; pawns[cid].Refresh(); }
            pawn.Refresh();
            if (e.reason == "prof" && names.Count > 0)
            {
                fx.Bubble("Chez le directeur !", Grid.World(e.cell.Value, 2.2f), "cri", 1.2f);
                hud.LogLine($"[b]Un prof emmène {string.Join(", ", names)} chez le directeur.[/b]");
                yield return Hud.Wait(0.6f);
            }
            else if (pawn.unit.kind == Kind.Student) hud.LogLine(pawn.unit.name + " quitte la cantine.");
        }

        IEnumerator PlaySpawn(Ev e)
        {
            var u = state.GetUnit(e.id.Value);
            var pawn = AddPawn(u);
            RefreshFog();
            hud.dice.Clear();
            yield return hud.dice.Roll("Un prof arrive ! Porte", e.roll, "= porte " + e.door, Bd.Hex("6b6b6b"), 0.35f);
            hud.LogLine($"Un prof entre par la porte {e.door}.");
            if (!pawn.shown) yield break;
            yield return Focus(pawn.transform.position);
            Sound.Play("sifflet", -4f);
            pawn.transform.localScale = Vector3.one * 0.1f;
            StartCoroutine(Scale(pawn.transform, Vector3.one, 0.25f, View.Tween.BackOut));
            fx.Bubble(new[] { "SILENCE !", "ÇA SUFFIT !", "QUI A LANCÉ ÇA ?", "AU PIQUET !" }[u.id % 4], pawn.HeadPosition, "cri", 1.1f);
            yield return Hud.Wait(0.7f);
        }

        IEnumerator PlayCapture(Ev e)
        {
            var teacher = pawns[e.id.Value];
            var victim = pawns[e.victimId.Value];
            if (!CellSeen(e.cell.Value) && victim.unit.team != viewerTeam) { victim.Refresh(); yield break; }
            yield return Focus(teacher.transform.position);
            teacher.SetFacing(new Vector2(e.cell.Value.x - teacher.unit.pos.x, e.cell.Value.y - teacher.unit.pos.y));
            teacher.Hop(0.25f);
            teacher.Point(victim.HeadPosition, 1.4f);
            Sound.Play("sifflet", -6f, 1.15f);
            hud.dice.Clear();
            hud.dice.AddText($"Un prof tente d'attraper {Who(victim.unit)} (1 à {state.data.RollThreshold("capture_max")} : pris).", 22);
            yield return hud.dice.Roll("Capture", e.roll, "", Bd.Hex("6b6b6b"), 0.4f);
            if (e.success ?? false)
            {
                hud.dice.Stamp("ATTRAPÉ PAR L'OREILLE !", Bd.Red);
                fx.Bubble("Aïe aïe aïe !", victim.HeadPosition, "ovale", 1.1f);
                hud.LogLine($"[b]Un prof attrape {Who(victim.unit)} ![/b]");
                rig.shake = 0.1f;
            }
            else
            {
                hud.dice.Stamp("ESQUIVÉ !", Bd.Hex("2c9a3f"));
                fx.Bubble("Raté !", victim.HeadPosition, "ovale", 0.9f);
                victim.Hop(0.4f);
            }
            victim.Refresh();
            yield return Hud.Wait(0.75f);
        }

        IEnumerator PlayPlunge(Ev e)
        {
            var cook = pawns[e.id.Value];
            var victim = pawns[e.victimId.Value];
            if (!CellSeen(e.cell.Value) && victim.unit.team != viewerTeam) { victim.Refresh(); yield break; }
            yield return Focus(cook.transform.position);
            cook.SetFacing(new Vector2(e.cell.Value.x - cook.unit.pos.x, e.cell.Value.y - cook.unit.pos.y));
            hud.dice.Clear();
            hud.dice.AddText($"Le cuisinier empoigne {Who(victim.unit)} (1 à {state.data.RollThreshold("plongeon_max")} : plongeon).", 22);
            yield return hud.dice.Roll("Plongeon", e.roll, "", Color.white, 0.4f);
            if (e.success ?? false)
            {
                hud.dice.Stamp("DANS LE PLAT DU JOUR !", Bd.Red);
                Sound.Play("plongeon");
                yield return Dive(victim, 2.2f, e.cell.Value);
                hud.LogLine($"[b]Le cuisinier plonge {Who(victim.unit)} dans le plat du jour ![/b]");
                rig.shake = 0.15f;
            }
            else
            {
                hud.dice.Stamp("IL GLISSE DES MAINS !", Bd.Hex("2c9a3f"));
                victim.Hop(0.4f);
            }
            victim.Refresh();
            yield return Hud.Wait(0.75f);
        }

        /// La victime monte en l'air puis rapetisse dans le bac : « bloup ».
        IEnumerator Dive(PawnView victim, float height, Cell cell)
        {
            victim.gameObject.SetActive(true);
            var p = victim.transform.localPosition;
            yield return Tween(victim.transform, new Vector3(p.x, height, p.z), 0.2f, View.Tween.QuadOut);
            yield return Scale(victim.transform, Vector3.one * 0.05f, 0.25f);
            fx.Onomatopoeia("bloup", Grid.World(cell, 1.6f), 1.8f);
            victim.transform.localScale = Vector3.one;
        }

        IEnumerator PlayProject(Ev e)
        {
            var victim = pawns[e.victimId.Value];
            foreach (var id in e.ids) { pawns[id].LookAtCell(e.cell.Value); pawns[id].Hop(0.3f); }
            hud.dice.Clear();
            hud.dice.AddText($"Tous ensemble sur {Who(victim.unit)} (1 à {state.data.RollThreshold("projection_max")} : projeté).", 22);
            yield return hud.dice.Roll("Projection", e.roll, "", Bd.Yellow, 0.4f);
            if (e.success ?? false)
            {
                hud.dice.Stamp("ET HOP, DANS LE BAC !", Bd.Hex("2c9a3f"));
                Sound.Play("plongeon");
                yield return Dive(victim, 2.4f, e.cell.Value);
                hud.LogLine($"[b]{Capitalize(Who(victim.unit))} finit dans le bac ![/b]");
                rig.shake = 0.15f;
            }
            else hud.dice.Stamp("IL S'ACCROCHE !", Bd.Hex("8a8a8a"));
            victim.Refresh();
            yield return Hud.Wait(0.7f);
        }

        IEnumerator PlayCookWakes(Ev e)
        {
            var cook = pawns[e.id.Value];
            hud.LogLine("[b]Le cuisinier a vu quelqu'un entrer dans sa cuisine ![/b]");
            if (!cook.shown) yield break;
            yield return Focus(cook.transform.position);
            cook.Hop(0.5f);
            rig.shake = 0.15f;
            fx.Bubble("MA CUISINE !!!", cook.HeadPosition, "cri", 1.3f, Bd.Red);
            yield return Hud.Wait(0.9f);
        }

        void PlayNeutralsLeave(Ev e)
        {
            if (tablesStocked) { tablesStocked = false; boardView.SetTablesStocked(false); }
            hud.LogLine("Les neutres ont fini de manger : ils sortent.");
            foreach (var id in e.ids) pawns[id].Refresh();
        }

        IEnumerator PlayTurn(Ev e)
        {
            RefreshAll();
            int team = e.team.Value, turn = e.turn.Value;
            if (turn != lastTurnShown)
            {
                lastTurnShown = turn;
                if (!state.TablesHaveAmmo() && tablesStocked)
                {
                    tablesStocked = false;
                    boardView.SetTablesStocked(false);
                    Sound.Play("sonnerie", -4f);
                    yield return hud.ShowBanner("TABLES VIDES !", Bd.Red, "Munitions : bacs et chariots de la cuisine", 1.5f);
                }
                yield return hud.ShowBanner("TOUR " + turn, Bd.Yellow, Bd.TeamName(team), 0.7f);
            }
            else yield return hud.ShowBanner(Bd.TeamName(team).ToUpperInvariant(), Bd.TeamColor(team).Lighten(0.25f), "", 0.5f);
            hud.LogLine($"[b]— Tour {turn} : {Bd.TeamName(team)} —[/b]");
        }

        // --- Rafraîchissement -----------------------------------------------------------------

        PawnView AddPawn(Unit u)
        {
            var p = PawnView.Create(pawnRoot, u);
            // Au départ, chacun regarde sa table (ou la salle).
            var look = new Vector2(0, -1);
            bool atTable = false;
            foreach (var n in Board.Neighbors8(u.pos).OrderBy(n => Mathf.Abs(n.x - u.pos.x) + Mathf.Abs(n.y - u.pos.y)))
                if (state.board.IsTable(n)) { look = new Vector2(n.x - u.pos.x, n.y - u.pos.y); atTable = true; break; }
            p.canSit = u.kind == Kind.Neutral && atTable;
            if (u.kind == Kind.Teacher) look = new Vector2(state.board.width / 2f - u.pos.x, state.board.height / 2f - u.pos.y);
            p.SetFacing(look, true);
            p.FaceCamera(rig.angle);
            p.SetZoom(rig.zoom);
            pawns[u.id] = p;
            return p;
        }

        void RefreshAll()
        {
            RefreshFog();
            bool humanTurn = humanTeams.Contains(state.currentTeam) && !over;
            hud.SetStatus(state, humanTurn);
            hud.SetUnit(selected, selected != null ? state.MaxAp(selected) : state.data.ApPerTurn(), state, humanTurn || over ? "" : Bd.TeamName(state.currentTeam));
            var rosterUnits = state.units.Where(u => u.team == viewerTeam && u.kind != Kind.Cart && (u.kind == Kind.Student || u.IsOnBoard)).ToList();
            hud.SetRoster(rosterUnits, selected);
            bool canWater = CanAct && selected != null && state.IsNearTap(selected) && !selected.hasShot;
            hud.SetActions(canWater, CanAct && ProjectionTargets().Count > 0, humanTurn && !busy);
            if (!canWater && watering) { watering = false; hud.SetWatering(false); }
            ClearCells();
        }

        /// Brouillard de guerre : on ne montre que ce que voit la bande du joueur.
        void RefreshFog()
        {
            boardView.SetFog(Visibility.HiddenCells(state, viewerTeam));
            foreach (var p in pawns.Values)
            {
                p.shown = Visibility.UnitVisible(state, viewerTeam, p.unit);
                p.Refresh();
                if (p == hovered) p.SetHover(true, HoverText(p.unit));
            }
        }

        string Who(Unit u)
        {
            if (u == null) return "?";
            switch (u.kind)
            {
                case Kind.Neutral: return u.status == Status.Berserk ? "le berserk" : u.rallied ? "un neutre rallié" : "un neutre";
                case Kind.Teacher: return "le prof";
                case Kind.Cook: return "le cuisinier";
            }
            // Les deux bandes ont les mêmes six élèves : on précise la couleur.
            return u.team >= 0 ? $"{u.name} ({Bd.TeamNames[u.team % Bd.TeamNames.Length]})" : u.name;
        }

        /// Chance de toucher en mots (le joueur ne voit pas de pourcentage, seulement un ordre d'idée).
        string ChanceWord(Unit shooter, int dist)
        {
            double p = 0;
            foreach (var kv in odds.SumDistribution(2))
            {
                int cx = state.data.Projectile(kv.Key.ToString()).I("cx");
                if (watering) cx = Combat.MinCx(state, true);
                p += kv.Value * odds.ChanceAtLeast(shooter.dexD6, shooter.dexBonus, dist + cx);
            }
            if (p >= 0.85) return "presque sûr";
            if (p >= 0.55) return "bonnes";
            if (p >= 0.25) return "moyennes";
            return "faibles";
        }

        string ReasonText(string reason)
        {
            switch (reason)
            {
                case "deja_tire": return selected != null && pushedThisTurn.TryGetValue(selected.id, out var w) ? w : "Déjà tiré ce tour.";
                case "pas_assez_de_pa": return $"Pas assez de PA pour tirer ({state.data.ApCost("tir")}).";
                case "cible_saturee": return "Déjà saturé : il file vers la sortie.";
                case "hors_de_portee": return selected != null ? $"Hors de portée : {Combat.MaxRoll(selected)} au plus aux dés de {selected.name}." : "Hors de portée.";
                case "pas_de_munitions": return "Pas de munition : va au contact d'une table garnie, d'un bac ou d'un chariot.";
                case "mur": return "Un mur bloque la trajectoire.";
                case "trop_loin": return $"Trop loin pour arroser ({state.data.Projectile("robinet").I("portee_max")} cases max).";
                case "pas_de_robinet": return "Il faut être au contact d'un robinet pour arroser.";
                case "ne_tire_pas": return "Ce personnage ne tire pas.";
                case "cible_invalide": return "Cible impossible.";
                default: return reason;
            }
        }
    }
}
