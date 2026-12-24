using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Cantine.View
{
    /// Décor du niveau (portage de board_view.gd) : carrelage en damier, murs décorés (hauts au fond, abaissés
    /// côté caméra), tables garnies de plateaux-repas, comptoir du self, portes battantes numérotées, bacs et
    /// lavabos. Une case = 1 m. Tout est construit à partir du plan et du niveau : aucune position de jeu
    /// n'est écrite en dur ici. Le hasard du décor reprend le générateur de Godot avec la même graine (1984) :
    /// les plateaux, marmites et manteaux tombent aux mêmes places que dans la version Godot.
    public sealed class BoardView : MonoBehaviour
    {
        public const float TableHeight = 0.75f;
        public const float WallHeight = 2.6f;   // murs du fond, avec leur décor
        public const float WallLow = 0.45f;     // murs entre la caméra et la salle : on voit par-dessus
        public const float CounterHeight = 1.05f;
        public const float DoorHeight = 2.1f;
        static readonly Dictionary<string, Vector2> Sides = new Dictionary<string, Vector2>
        {
            ["N"] = new Vector2(0, -1), ["S"] = new Vector2(0, 1), ["W"] = new Vector2(-1, 0), ["E"] = new Vector2(1, 0),
        };

        Board board;
        Level level;
        readonly Dictionary<string, (Transform tall, Transform low)> sides = new Dictionary<string, (Transform, Transform)>();
        readonly Dictionary<string, bool> lowered = new Dictionary<string, bool>();
        readonly List<(Text3D plate, string side)> doorPlates = new List<(Text3D, string)>();
        readonly List<List<GameObject>> tableSets = new List<List<GameObject>>();
        GodotRng rng;
        MeshKit.Batch batch;

        float Randf() => (float)rng.Randf();
        float Range(float a, float b) => Randf() * (b - a) + a;

        /// Repère de Godot (x, hauteur, y du plateau) -> monde Unity.
        static Vector3 G(float x, float h, float y) => new Vector3(x, h, -y);
        static Vector3 G(Vector3 v) => new Vector3(v.x, v.y, -v.z);
        static Quaternion Face(Vector3 boardDir) => Quaternion.LookRotation(G(boardDir), Vector3.up);
        static Quaternion Yaw(float rad) => Quaternion.Euler(0, -rad * Mathf.Rad2Deg, 0);

        public void Build(Board b, Level l)
        {
            board = b; level = l;
            rng = new GodotRng(1984);
            batch = new MeshKit.Batch();
            foreach (var key in Sides.Keys)
            {
                var tall = new GameObject("mur " + key).transform; tall.SetParent(transform, false);
                var low = new GameObject("muret " + key).transform; low.SetParent(transform, false);
                sides[key] = (tall, low);
                lowered[key] = false;
            }
            BuildBackdrop();
            BuildFloor();
            BuildWalls();
            BuildWallDecor();
            BuildTables();
            BuildDoors();
            BuildFixtures();
            BuildExtras();
            BuildFog();
            batch.Build("decor");
            FaceCamera(45f);
        }

        Texture2D Tex(string name) => Art.Texture("Textures", name);

        // --- Sol --------------------------------------------------------------------

        void BuildBackdrop()
        {
            var mat = new Material(Shader.Find("Cantine/Backdrop"));
            var c = G(board.width / 2f - 0.5f, 0, board.height / 2f - 0.5f);
            mat.SetVector("_Center", c);
            mat.SetVector("_HalfSize", new Vector4(board.width / 2f + 0.5f, board.height / 2f + 0.5f, 0, 0));
            MeshKit.Place(MeshKit.PlaneXZ, mat, transform, c + new Vector3(0, -0.06f, 0), Quaternion.identity, new Vector3(board.width + 120, 1, board.height + 120), false, "fond");
        }

        bool NearKitchen(Cell c) => Board.Neighbors8(c).Any(n => board.IsKitchen(n));
        bool NearRoom(Cell c) => Board.Neighbors8(c).Any(n => board.TerrainAt(n) == Terrain.Floor || board.IsPuddle(n));

        void BuildFloor()
        {
            // La texture couvre 8 × 8 cases ; le décalage aligne les joints sur les bords des cases.
            var room = Mats.Tiled(Tex(level.Decor("sol_salle", "sol_salle.png")), Vector3.one * 0.125f, new Vector3(0.0625f, 0, 0.0625f));
            var kitchen = Mats.Tiled(Tex(level.Decor("sol_cuisine", "sol_cuisine.png")), Vector3.one * 0.125f, new Vector3(0.0625f, 0, 0.0625f));
            for (int y = 0; y < board.height; y++)
                for (int x = 0; x < board.width; x++)
                {
                    var c = new Cell(x, y);
                    var t = board.TerrainAt(c);
                    if (t == Terrain.Wall) continue;
                    bool k = t == Terrain.Kitchen || t == Terrain.Tub || t == Terrain.DishTub || (t == Terrain.Door && NearKitchen(c));
                    batch.Add(MeshKit.PlaneXZ, k ? kitchen : room, transform, MeshKit.At(Grid.World(c), Vector3.one), false);
                }
            BuildPuddles();
            // Socle sombre sous le plateau, comme l'épaisseur d'un plateau de jeu.
            MeshKit.Place(MeshKit.Cube, Mats.Flat(Bd.Hex("2a2136")), transform, G((board.width - 1) / 2f, -0.26f, (board.height - 1) / 2f),
                Quaternion.identity, new Vector3(board.width + 0.6f, 0.5f, board.height + 0.6f), false, "socle");
        }

        /// Flaques (niveau 3) : nappe d'eau bleutée case par case, bordée d'un trait d'encre, avec quelques reflets.
        void BuildPuddles()
        {
            var cells = board.CellsOf(Terrain.Puddle);
            if (cells.Count == 0) return;
            var water = Mats.Transparent(new Color(0.5f, 0.76f, 0.92f, 0.62f));
            var edgeMat = Mats.Flat(new Color(0.16f, 0.3f, 0.42f), true);
            var glintMat = Mats.Flat(new Color(0.95f, 0.99f, 1f), true);
            foreach (var c in cells)
            {
                batch.Add(MeshKit.PlaneXZ, water, transform, MeshKit.At(Grid.World(c, 0.016f), Vector3.one), false);
                foreach (var d in new[] { new Cell(1, 0), new Cell(-1, 0), new Cell(0, 1), new Cell(0, -1) })
                {
                    if (board.IsPuddle(c + d)) continue;
                    var mid = Grid.World(c, 0.02f) + G(d.x, 0, d.y) * 0.48f;
                    var size = d.y != 0 ? new Vector3(1f, 0.01f, 0.06f) : new Vector3(0.06f, 0.01f, 1f);
                    batch.Add(MeshKit.Cube, edgeMat, transform, MeshKit.At(mid, size), false);
                }
                if (Randf() < 0.45f)
                {
                    float rot = Range(-0.4f, 0.4f), sx = Range(0.25f, 0.4f);
                    var off = new Vector3(Range(-0.2f, 0.2f), 0, Range(-0.25f, 0.25f));
                    batch.Add(MeshKit.PlaneXZ, glintMat, transform, MeshKit.TRS(Grid.World(c, 0.022f) + G(off), Yaw(rot), new Vector3(sx, 1, 0.07f)), false);
                }
            }
        }

        // --- Murs -------------------------------------------------------------------

        List<string> SidesOf(Cell c)
        {
            var o = new List<string>();
            if (c.y == 0) o.Add("N");
            if (c.y == board.height - 1) o.Add("S");
            if (c.x == 0) o.Add("W");
            if (c.x == board.width - 1) o.Add("E");
            return o;
        }

        /// Vers l'intérieur de la salle, dans le repère du plateau (x, 0, y).
        static Vector3 Inward(string side) { var n = Sides[side]; return new Vector3(-n.x, 0, -n.y); }

        void BuildWalls()
        {
            // La texture de mur fait 2 m de large et toute la hauteur du mur : un mur abaissé n'en montre que le bas.
            var scale = new Vector3(0.5f, 1f / WallHeight, 0.5f);
            var mats = new Dictionary<bool, Material>
            {
                [false] = Mats.Tiled(Tex(level.Decor("mur_salle", "mur_salle.png")), scale),
                [true] = Mats.Tiled(Tex(level.Decor("mur_cuisine", "mur_cuisine.png")), scale),
            };
            var ink = Mats.Flat(Bd.Ink, true);
            var top = Mats.Flat(Bd.Hex("8a6a2c"), true);
            var walls = Sides.Keys.ToDictionary(k => k, k => new Dictionary<bool, List<Cell>> { [false] = new List<Cell>(), [true] = new List<Cell>() });
            var lintels = Sides.Keys.ToDictionary(k => k, k => new Dictionary<bool, List<Cell>> { [false] = new List<Cell>(), [true] = new List<Cell>() });
            var counters = new List<Vector3>();
            for (int y = 0; y < board.height; y++)
                for (int x = 0; x < board.width; x++)
                {
                    var c = new Cell(x, y);
                    var t = board.TerrainAt(c);
                    var ss = SidesOf(c);
                    if (ss.Count == 0) { if (t == Terrain.Wall) counters.Add(Grid.World(c)); continue; }
                    bool kitchen = NearKitchen(c) && !NearRoom(c);
                    foreach (var side in ss)
                        switch (t)
                        {
                            case Terrain.Wall: walls[side][kitchen].Add(c); break;
                            case Terrain.Tap: BuildTapWall(c, side, mats[false], ink, top); break;
                            case Terrain.Door: case Terrain.Tub: case Terrain.DishTub: lintels[side][kitchen].Add(c); break;
                        }
                }
            var shade = Mats.Transparent(Color.white, Mats.Linear(new Color(0.06f, 0.04f, 0.12f, 0.36f), new Color(0.06f, 0.04f, 0.12f, 0f)));
            foreach (var side in Sides.Keys)
            {
                var (tall, low) = sides[side];
                var capsTall = new List<Vector3>(); var capsLow = new List<Vector3>();
                foreach (var kitchen in new[] { false, true })
                {
                    foreach (var c in walls[side][kitchen])
                    {
                        batch.Add(MeshKit.Cube, mats[kitchen], tall, MeshKit.At(Grid.World(c, WallHeight / 2f), new Vector3(1, WallHeight, 1)));
                        batch.Add(MeshKit.Cube, mats[kitchen], low, MeshKit.At(Grid.World(c, WallLow / 2f), new Vector3(1, WallLow, 1)), false);
                        capsTall.Add(Grid.World(c, WallHeight + 0.02f)); capsLow.Add(Grid.World(c, WallLow + 0.02f));
                    }
                    // Au-dessus des portes et des bacs, le mur continue : linteau.
                    float bottom = DoorHeight + 0.12f;
                    foreach (var c in lintels[side][kitchen])
                    {
                        batch.Add(MeshKit.Cube, mats[kitchen], tall, MeshKit.At(Grid.World(c, (bottom + WallHeight) / 2f), new Vector3(1, WallHeight - bottom, 1)));
                        capsTall.Add(Grid.World(c, WallHeight + 0.02f));
                    }
                }
                // Ombre dessinée au pied du mur haut : elle détache le mur du carrelage.
                var inward = Inward(side);
                foreach (var kitchen in new[] { false, true })
                    foreach (var c in walls[side][kitchen])
                    {
                        var inner = c + new Cell((int)inward.x, (int)inward.z);
                        if (board.InBounds(inner) && SidesOf(inner).Count > 0) continue; // coin
                        // Le dégradé part du mur (v = 0) vers la salle.
                        batch.Add(MeshKit.PlaneXZ, shade, tall, MeshKit.TRS(Grid.World(c, 0.014f) + G(inward) * 0.95f, Face(-inward), new Vector3(1f, 1, 0.9f)), false);
                    }
                // Dessus des murs : trait d'encre épais, comme une coupe de BD.
                foreach (var (caps, parent) in new[] { (capsTall, tall), (capsLow, low) })
                    foreach (var p in caps)
                    {
                        batch.Add(MeshKit.Cube, ink, parent, MeshKit.At(p, new Vector3(1.05f, 0.05f, 1.05f)), false);
                        batch.Add(MeshKit.Cube, top, parent, MeshKit.At(p + new Vector3(0, 0.03f, 0), new Vector3(1f, 0.03f, 1f)), false);
                    }
            }
            // Cloison entre la salle et la cuisine : le comptoir du self, garni de vaisselle propre.
            var vc = Mats.VertexColor;
            foreach (var p in counters) batch.Add(Props.Counter(CounterHeight), vc, transform, MeshKit.At(p, Vector3.one));
            var deco = new[] { Props.Gastro(Bd.Hex("a5c94f")), Props.Plates(), Props.Gastro(Bd.Hex("e08a3a")), Props.TrayStack(),
                Props.Gastro(Bd.Hex("f2e2b0")), Props.Pitcher(), Props.Gastro(Bd.Hex("c9452f")), Props.Basket() };
            for (int i = 0; i < counters.Count; i++)
            {
                if (i % 6 == 5) continue; // un vide de temps en temps
                batch.Add(deco[i % deco.Length], vc, transform, MeshKit.TRS(counters[i] + new Vector3(0, CounterHeight + 0.06f, 0), Yaw(Range(-0.15f, 0.15f)), Vector3.one));
            }
            BuildKitchenClutter(walls);
        }

        /// Cuisine : taches de graisse au sol et marmites posées sur les murets abaissés.
        void BuildKitchenClutter(Dictionary<string, Dictionary<bool, List<Cell>>> walls)
        {
            var grease = Mats.Transparent(Color.white, Mats.Radial(new Color(0.32f, 0.24f, 0.1f, 0.42f), new Color(0.32f, 0.24f, 0.1f, 0f)));
            foreach (var c in board.CellsOf(Terrain.Kitchen))
                if (Randf() < 0.22f)
                {
                    float s = Range(0.7f, 1.6f); float rot = Randf() * Mathf.PI * 2f; float sz = s * Range(0.6f, 1f);
                    var off = new Vector3(Range(-0.3f, 0.3f), 0, Range(-0.3f, 0.3f));
                    batch.Add(MeshKit.PlaneXZ, grease, transform, MeshKit.TRS(Grid.World(c, 0.012f) + G(off), Yaw(rot), new Vector3(s, 1, sz)), false);
                }
            bool mess = level.KitchenMess();
            if (mess) BuildKitchenSlop();
            var pots = new List<Mesh> { Props.Stockpot(Props.Inox), Props.Stockpot(Bd.Hex("b9482f")), Props.Plates(), Props.Stockpot(Props.InoxDark) };
            if (mess) pots.AddRange(new[] { Props.Basket(), Props.TrayStack(), Props.GiftBox(Bd.Hex("c0392b")), Props.Stockpot(Bd.Hex("4f8a3a")), Props.GiftBox(Bd.Hex("2f7fe6")) });
            int every = mess ? 2 : 3, k = 0;
            foreach (var side in Sides.Keys)
                foreach (var c in walls[side][true])
                {
                    k++;
                    if (k % every != 0) continue;
                    float rot = Range(0, Mathf.PI * 2f);
                    var pos = Grid.World(c, WallLow + 0.05f);
                    var q = Yaw(rot);
                    if (mess && Randf() < 0.3f) { q = q * Quaternion.Euler(90, 0, 0); pos.y += 0.12f; } // marmite renversée
                    MeshKit.Place(pots[(k / every) % pots.Count], Mats.VertexColor, sides[side].low, pos, q, Vector3.one);
                }
        }

        /// Cuisine chaotique : flaques de soupe verte et de sauce au sol (simple décor).
        void BuildKitchenSlop()
        {
            foreach (var (col, chance) in new[] { (new Color(0.45f, 0.62f, 0.16f, 0.55f), 0.16f), (new Color(0.72f, 0.3f, 0.12f, 0.5f), 0.08f) })
            {
                var mat = Mats.Transparent(Color.white, Mats.Radial(col, col.WithAlpha(0f), 0.85f, col, 64));
                foreach (var c in board.CellsOf(Terrain.Kitchen))
                    if (Randf() < chance)
                    {
                        float s = Range(0.6f, 1.3f); float rot = Randf() * Mathf.PI * 2f; float sz = s * Range(0.5f, 0.9f);
                        var off = new Vector3(Range(-0.25f, 0.25f), 0, Range(-0.25f, 0.25f));
                        batch.Add(MeshKit.PlaneXZ, mat, transform, MeshKit.TRS(Grid.World(c, 0.013f) + G(off), Yaw(rot), new Vector3(s, 1, sz)), false);
                    }
            }
        }

        /// Case de robinet : le mur y est plus mince, le lavabo tient dans la niche.
        void BuildTapWall(Cell c, string side, Material mat, Material ink, Material top)
        {
            var inward = Inward(side);
            var across = new Vector3(Mathf.Abs(inward.z), 0, Mathf.Abs(inward.x));
            var sizeXZ = across + new Vector3(Mathf.Abs(inward.x), 0, Mathf.Abs(inward.z)) * 0.36f;
            foreach (var (h, parent) in new[] { (WallHeight, sides[side].tall), (WallLow, sides[side].low) })
            {
                var pos = Grid.World(c) - G(inward) * 0.32f;
                batch.Add(MeshKit.Cube, mat, parent, MeshKit.At(pos + new Vector3(0, h / 2f, 0), sizeXZ + new Vector3(0, h, 0)));
                batch.Add(MeshKit.Cube, ink, parent, MeshKit.At(pos + new Vector3(0, h + 0.02f, 0), sizeXZ + new Vector3(0.05f, 0.05f, 0.05f)), false);
                batch.Add(MeshKit.Cube, top, parent, MeshKit.At(pos + new Vector3(0, h + 0.05f, 0), sizeXZ + new Vector3(0, 0.03f, 0)), false);
            }
        }

        // --- Décor des murs -------------------------------------------------------------

        /// Point du mur `side`, sur sa face intérieure : `along` suit le mur (x ou y du plan).
        Vector3 WallPoint(string side, float along, float height, float outward = 0.02f)
        {
            Vector3 b;
            switch (side)
            {
                case "N": b = new Vector3(along, height, 0); break;
                case "S": b = new Vector3(along, height, board.height - 1); break;
                case "W": b = new Vector3(0, height, along); break;
                default: b = new Vector3(board.width - 1, height, along); break;
            }
            return G(b + Inward(side) * (0.5f + outward));
        }

        Quaternion WallRot(string side) => Face(Inward(side));

        bool WallFree(string side, float from, float to)
        {
            for (int i = Mathf.FloorToInt(from + 0.5f); i <= Mathf.FloorToInt(to + 0.5f); i++)
            {
                var c = new Cell(i, 0);
                if (side == "S") c = new Cell(i, board.height - 1);
                else if (side == "W") c = new Cell(0, i);
                else if (side == "E") c = new Cell(board.width - 1, i);
                if (!board.InBounds(c) || board.TerrainAt(c) != Terrain.Wall) return false;
            }
            return true;
        }

        /// Dessin plat accroché au mur (fenêtre, manteau, affiche…). Faux si la place manque.
        bool WallSprite(string side, string name, float along, float centerY, float height, float outward = 0.02f)
        {
            var tex = Art.Texture("Decor", name);
            if (tex == null) return false;
            float width = height * tex.width / (float)tex.height;
            if (!WallFree(side, along - width / 2f, along + width / 2f)) return false;
            MeshKit.Place(MeshKit.QuadXY, Mats.Sprite(tex), sides[side].tall, WallPoint(side, along, centerY, outward), WallRot(side), new Vector3(width, height, 1), false, name);
            return true;
        }

        static Material sunMat;

        /// Tache de soleil tiède au sol, devant une fenêtre, légèrement de biais.
        void SunPatch(string side, int xCell, float along)
        {
            sunMat ??= Mats.Transparent(Color.white, Mats.Radial(new Color(1f, 0.93f, 0.7f, 0.26f), new Color(1f, 0.9f, 0.65f, 0f), 0.55f, new Color(1f, 0.92f, 0.68f, 0.2f), 64));
            var inward = G(Inward(side));
            var pos = Grid.World(xCell, along, 0.016f) + inward * 2.1f + new Vector3(0, 0, -0.5f);
            MeshKit.Place(MeshKit.PlaneXZ, sunMat, transform, pos, Quaternion.Euler(0, 18f, 0), new Vector3(Mathf.Abs(inward.x) > 0.5f ? 2.8f : 1.6f, 1, Mathf.Abs(inward.x) > 0.5f ? 1.7f : 2.8f), false, "soleil");
        }

        void BuildWallDecor()
        {
            int w = board.width, h = board.height;
            int split = h;
            for (int y = 0; y < h; y++) if (board.IsKitchen(new Cell(1, y))) { split = y; break; }
            // Mur du fond : les portemanteaux, garnis, et l'horloge.
            int coat = 0;
            float mid = (w - 1) / 2f;
            var vc = Mats.VertexColor;
            foreach (var dir in new[] { -1f, 1f })
            {
                float length = 9f;
                float center = mid + dir * (length / 2f + 1.5f);
                if (!WallFree("N", center - length / 2f, center + length / 2f)) continue;
                int pegs = 8;
                MeshKit.Place(Props.CoatRail(length, pegs), vc, sides["N"].tall, WallPoint("N", center, 1.66f, 0.03f), WallRot("N"), Vector3.one);
                for (int i = 0; i < pegs; i++)
                {
                    if (Mod(i + (int)dir, 4) == 2) continue; // quelques patères restent vides
                    float x = center - length / 2f + length * (i + 0.5f) / pegs;
                    string name = "manteau_" + (coat % 10);
                    coat += 3;
                    bool small = name == "manteau_6" || name == "manteau_7";
                    float ch = small ? 0.78f : Range(0.86f, 0.98f);
                    WallSprite("N", name, x, 1.7f - ch / 2f, ch, 0.09f);
                }
            }
            WallSprite("N", "horloge", mid, 2.08f, 0.62f);
            WallSprite("N", "panneau_liege", mid, 1.2f, 0.8f);
            foreach (var side in new[] { "W", "E" })
            {
                int xCell = side == "W" ? 0 : w - 1;
                int windows = 0;
                foreach (var z in new[] { 3.5f, 8.5f, 17.5f, 21f })
                    if (z < split - 2 && WallSprite(side, "fenetre", z, 1.62f, 1.5f))
                    {
                        SunPatch(side, xCell, z);
                        if (windows % 2 == 1) WallSprite(side, "radiateur", z, 0.45f, 0.62f, 0.06f);
                        windows++;
                    }
                for (int y = 0; y < h; y++)
                    if (board.TerrainAt(new Cell(xCell, y)) == Terrain.Tap) WallSprite(side, "affiche_mains", y - 1.6f, 1.55f, 0.78f);
                if (side == "E") { WallSprite(side, "menu", split - 5.8f, 1.55f, 0.95f); WallSprite(side, "photo_classe", 1.3f, 1.6f, 0.6f); }
                else WallSprite(side, "extincteur", split - 5.6f, 0.95f, 0.72f, 0.05f);
                // Cuisine : des étagères de casseroles, une sur deux plus haute, sans boucher les portes.
                int k = 0;
                for (int kz = split + 1; kz < h - 1; kz += 3)
                {
                    if (WallFree(side, kz - 0.8f, kz + 0.8f))
                        MeshKit.Place(Props.Shelf(1.8f), vc, sides[side].tall, WallPoint(side, kz, k % 2 == 0 ? 1.5f : 1.95f, 0f), WallRot(side), Vector3.one);
                    if (kz + 1.5f < h - 1 && WallFree(side, kz + 0.9f, kz + 2.1f))
                        MeshKit.Place(Props.UtensilRail(1.1f), vc, sides[side].tall, WallPoint(side, kz + 1.5f, k % 2 == 0 ? 1.95f : 1.55f, 0f), WallRot(side), Vector3.one);
                    k++;
                }
            }
            foreach (var x in new[] { 5f, 10f, w - 11f, w - 6f })
                if (WallFree("S", x - 1.5f, x + 1.5f))
                {
                    MeshKit.Place(Props.Shelf(3f), vc, sides["S"].tall, WallPoint("S", x, 1.5f, 0f), WallRot("S"), Vector3.one);
                    MeshKit.Place(Props.Shelf(3f), vc, sides["S"].tall, WallPoint("S", x, 2.05f, 0f), WallRot("S"), Vector3.one);
                }
            foreach (var x in new[] { 7.5f, w - 8.5f, mid })
                if (WallFree("S", x - 0.7f, x + 0.7f))
                    MeshKit.Place(Props.UtensilRail(1.3f), vc, sides["S"].tall, WallPoint("S", x, 1.8f, 0f), WallRot("S"), Vector3.one);
        }

        static int Mod(int a, int m) => ((a % m) + m) % m;

        // --- Tables -------------------------------------------------------------------

        void BuildTables()
        {
            var topMat = Mats.Textured(Tex(level.Decor("table", "table.png")));
            var edgeMat = Mats.Flat(Bd.Hex("d9718d"));
            var ink = Mats.Flat(Bd.Ink, true);
            var legMat = Mats.Tiled(Tex("inox.png"), Vector3.one);
            var trays = new[] { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
            var pitchers = new List<Matrix4x4>(); var baskets = new List<Matrix4x4>();
            int index = 0;
            foreach (var kv in level.raw.O("tables"))
            {
                var cells = ((List<object>)kv.Value).Select(Level.ToCell).ToList();
                int x0 = cells.Min(c => c.x), x1 = cells.Max(c => c.x), y0 = cells.Min(c => c.y), y1 = cells.Max(c => c.y);
                float w = x1 - x0 + 1, d = y1 - y0 + 1;
                var center = new Vector3((x0 + x1) / 2f, 0, (y0 + y1) / 2f); // repère du plateau
                var cw = G(center);
                MeshKit.Place(MeshKit.Cube, edgeMat, transform, cw + new Vector3(0, TableHeight - 0.05f, 0), Quaternion.identity, new Vector3(w - 0.08f, 0.1f, d - 0.08f), true, "table");
                MeshKit.Place(MeshKit.Cube, ink, transform, cw + new Vector3(0, TableHeight - 0.11f, 0), Quaternion.identity, new Vector3(w - 0.02f, 0.04f, d - 0.02f), false, "filet");
                // Dessus texturé, la texture dans le sens de la longueur.
                var topRot = d > w ? Quaternion.Euler(0, 90, 0) : Quaternion.identity;
                var topSize = d > w ? new Vector3(d - 0.08f, 1, w - 0.08f) : new Vector3(w - 0.08f, 1, d - 0.08f);
                MeshKit.Place(MeshKit.PlaneXZ, topMat, transform, cw + new Vector3(0, TableHeight + 0.002f, 0), topRot, topSize, false, "dessus");
                foreach (var lx in new[] { x0 - 0.3f, (x0 + x1) / 2f, x1 + 0.3f })
                    foreach (var lz in new[] { y0 - 0.3f, y1 + 0.3f })
                        batch.Add(MeshKit.Cube, legMat, transform, MeshKit.At(G(lx, (TableHeight - 0.1f) / 2f, lz), new Vector3(0.09f, TableHeight - 0.1f, 0.09f)));
                // Couverts : un plateau-repas devant chaque place des deux grands côtés, pichets et corbeilles au milieu.
                bool alongX = w >= d;
                int length = (int)(alongX ? w : d);
                float half = (alongX ? d : w) / 2f;
                float surface = TableHeight + 0.004f;
                for (int i = 0; i < length; i++)
                    foreach (var s in new[] { -1f, 1f })
                    {
                        float off = s * (half - 0.4f);
                        var pos = alongX ? new Vector3(x0 + i, surface, center.z + off) : new Vector3(center.x + off, surface, y0 + i);
                        // +Z du plateau-repas vers le convive.
                        var toward = alongX ? new Vector3(0, 0, s) : new Vector3(s, 0, 0);
                        float jitter = Range(-0.07f, 0.07f);
                        pos += new Vector3(Range(-0.04f, 0.04f), 0, Range(-0.03f, 0.03f));
                        trays[(i * 2 + index + (s > 0 ? 1 : 0)) % 3].Add(Matrix4x4.TRS(G(pos), Face(toward) * Yaw(jitter), Vector3.one));
                    }
                int n = 0;
                for (float t = 1.5f; t < length - 1f; t += 1.75f)
                {
                    var pos = alongX ? new Vector3(x0 - 0.5f + t, surface, center.z) : new Vector3(center.x, surface, y0 - 0.5f + t);
                    var m = Matrix4x4.TRS(G(pos), Yaw(Range(0, Mathf.PI * 2f)), Vector3.one);
                    (n % 2 == 0 ? pitchers : baskets).Add(m);
                    n++;
                }
                index++;
            }
            // Ordre mélangé : les plateaux qui restent après le tour 4 se répartissent sur toutes les tables.
            var vc = Mats.VertexColor;
            for (int v = 0; v < 3; v++) { Shuffle(trays[v]); tableSets.Add(PlaceAll(Props.Tray(v), trays[v])); }
            Shuffle(pitchers);
            tableSets.Add(PlaceAll(Props.Pitcher(), pitchers));
            tableSets.Add(PlaceAll(Props.Basket(), baskets));
        }

        List<GameObject> PlaceAll(Mesh mesh, List<Matrix4x4> ms)
        {
            var parent = new GameObject("couverts " + mesh.name).transform;
            parent.SetParent(transform, false);
            return ms.Select(m => MeshKit.Place(mesh, Mats.VertexColor, parent, m.GetColumn(3), m.rotation, Vector3.one, true)).ToList();
        }

        void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.RandiRange(0, i);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        /// Les tables se vident à la fin du tour 4 (livret) : il reste quelques plateaux abandonnés.
        public void SetTablesStocked(bool stocked)
        {
            foreach (var set in tableSets)
            {
                int keep = stocked ? set.Count : (int)(set.Count * 0.35f);
                for (int i = 0; i < set.Count; i++) set[i].SetActive(i < keep);
            }
        }

        // --- Portes -------------------------------------------------------------------

        void BuildDoors()
        {
            var doorMat = Mats.Textured(Tex("porte.png"), true);
            var frameMat = Mats.Flat(Bd.Hex("3f6b45"));
            var ink = Mats.Flat(Bd.Ink, true);
            foreach (var kv in level.raw.O("portes"))
            {
                var cells = level.DoorCells(kv.Key);
                var mid = Vector3.zero;
                foreach (var c in cells) mid += new Vector3(c.x, 0, c.y);
                mid /= cells.Count;
                var ss = SidesOf(cells[0]);
                var side = ss.Count > 0 ? ss[0] : "N";
                var inward = Inward(side);
                float width = cells.Count;
                foreach (var tall in new[] { true, false })
                {
                    var holder = new GameObject("porte " + kv.Key).transform;
                    holder.SetParent(tall ? sides[side].tall : sides[side].low, false);
                    holder.localPosition = G(mid - inward * 0.42f);
                    holder.localRotation = Face(inward);
                    if (!tall)
                    {
                        // Mur abaissé : il reste le seuil et les deux montants coupés.
                        MeshKit.Place(MeshKit.Cube, frameMat, holder, new Vector3(0, 0.02f, 0.1f), Quaternion.identity, new Vector3(width, 0.04f, 0.3f), false);
                        foreach (var sx in new[] { -1f, 1f })
                            MeshKit.Place(MeshKit.Cube, frameMat, holder, new Vector3(sx * (width / 2f + 0.01f), (WallLow + 0.12f) / 2f, 0), Quaternion.identity, new Vector3(0.14f, WallLow + 0.12f, 0.2f));
                        continue;
                    }
                    MeshKit.Place(MeshKit.Cube, frameMat, holder, new Vector3(0, (DoorHeight + 0.1f) / 2f, 0), Quaternion.identity, new Vector3(width + 0.16f, DoorHeight + 0.1f, 0.16f));
                    MeshKit.Place(MeshKit.Cube, ink, holder, new Vector3(0, (DoorHeight + 0.2f) / 2f, -0.02f), Quaternion.identity, new Vector3(width + 0.26f, DoorHeight + 0.2f, 0.1f), false);
                    foreach (var face in new[] { 1f, -1f })
                        MeshKit.Place(MeshKit.QuadXY, doorMat, holder, new Vector3(0, DoorHeight / 2f, 0.085f * face), face < 0 ? Quaternion.Euler(0, 180, 0) : Quaternion.identity, new Vector3(width, DoorHeight, 1), false, "battant");
                }
                // Numéro de la porte : les profs entrent par la porte tirée au dé.
                var plate = Text3D.Create(transform, kv.Key, G(mid - inward * 0.3f), Bd.Yellow, 0.6f);
                doorPlates.Add((plate, side));
            }
        }

        // --- Bacs, lavabos --------------------------------------------------------------

        /// Détails ajoutés dans la version Unity : poubelles et plantes dans les coins de la salle, restes
        /// tombés au pied des tables. Tirage à part, pour ne pas décaler le décor repris de la version Godot.
        void BuildExtras()
        {
            var rng = new System.Random(board.width * 131 + board.height * 17 + 5);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var vc = Mats.VertexColor;
            bool Blocked(Cell c) => !board.InBounds(c) || board.TerrainAt(c) == Terrain.Wall;
            int corner = 0;
            bool xmas = level.Decor("fete", "") == "noel";
            if (xmas) BuildGarlands();
            foreach (var c in board.CellsOf(Terrain.Floor))
            {
                if (NearKitchen(c)) continue;
                int dx = Blocked(new Cell(c.x - 1, c.y)) ? -1 : Blocked(new Cell(c.x + 1, c.y)) ? 1 : 0;
                int dy = Blocked(new Cell(c.x, c.y - 1)) ? -1 : Blocked(new Cell(c.x, c.y + 1)) ? 1 : 0;
                if (dx == 0 || dy == 0) continue;
                if (xmas && corner < 2)
                {
                    // Repas de Noël : un sapin et ses cadeaux dans les deux premiers coins de la salle.
                    var at = Grid.World(c.x + dx * 0.1f, c.y + dy * 0.1f);
                    MeshKit.Place(Props.XmasTree(), vc, transform, at, Quaternion.Euler(0, R(0, 360), 0), Vector3.one * 1.35f, true, "sapin");
                    for (int i = 0; i < 3; i++)
                    {
                        float a = R(0, Mathf.PI * 2f);
                        MeshKit.Place(Props.Present(i), vc, transform, at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * R(0.5f, 0.7f), Quaternion.Euler(0, R(0, 90), 0), Vector3.one, true, "cadeau");
                    }
                    corner++;
                    continue;
                }
                var mesh = corner % 2 == 0 ? Props.Plant() : Props.Bin();
                MeshKit.Place(mesh, vc, transform, Grid.World(c.x + dx * 0.22f, c.y + dy * 0.22f), Quaternion.Euler(0, R(0, 360), 0), Vector3.one, true, corner % 2 == 0 ? "plante" : "poubelle");
                corner++;
            }
            foreach (var c in board.CellsOf(Terrain.Floor))
            {
                if (NearKitchen(c) || !Board.Neighbors8(c).Any(n => board.IsTable(n)) || rng.NextDouble() > 0.1) continue;
                var off = new Vector3(R(-0.35f, 0.35f), 0, R(-0.35f, 0.35f));
                batch.Add(Props.Debris(rng.Next(4)), vc, transform, MeshKit.TRS(Grid.World(c) + off, Quaternion.Euler(0, R(0, 360), 0), Vector3.one), false);
            }
        }

        /// Guirlandes en festons en haut des grands murs de la salle (pas dans la cuisine).
        void BuildGarlands()
        {
            int w = board.width, h = board.height, split = h;
            for (int y = 0; y < h; y++) if (board.IsKitchen(new Cell(1, y))) { split = y; break; }
            var vc = Mats.VertexColor;
            const float piece = 4.8f;
            for (float x = 0.5f + piece / 2f; x + piece / 2f <= w - 0.5f; x += piece)
                MeshKit.Place(Props.Garland(piece), vc, sides["N"].tall, WallPoint("N", x, 2.5f, 0.08f), WallRot("N"), Vector3.one, false, "guirlande");
            foreach (var side in new[] { "W", "E" })
                for (float z = 0.5f + piece / 2f; z + piece / 2f <= split - 1.5f; z += piece)
                    MeshKit.Place(Props.Garland(piece), vc, sides[side].tall, WallPoint(side, z, 2.5f, 0.08f), WallRot(side), Vector3.one, false, "guirlande");
        }

        /// Points d'où monte la vapeur (bacs du plat du jour) : la vue y lance un effet.
        public readonly List<Vector3> steamPoints = new List<Vector3>();

        void BuildFixtures()
        {
            var vc = Mats.VertexColor;
            foreach (var c in board.CellsOf(Terrain.Tap))
            {
                var ss = SidesOf(c);
                var side = ss.Count > 0 ? ss[0] : "W";
                var inward = Inward(side);
                var rot = Face(inward);
                MeshKit.Place(Props.Sink(), vc, transform, Grid.World(c), rot, Vector3.one);
                // Le panneau de faïence suit le mur : haut au fond, coupé côté caméra pour ne pas cacher la vasque.
                MeshKit.Place(Props.SinkPanel(1.7f), vc, sides[side].tall, Grid.World(c), rot, Vector3.one);
                MeshKit.Place(Props.SinkPanel(WallLow + 0.1f), vc, sides[side].low, Grid.World(c), rot, Vector3.one);
                Text3D.Create(transform, "ROBINET", Grid.World(c) + G(inward) * 0.3f + new Vector3(0, 2.2f, 0), Bd.Hex("8fdcff"), 0.34f);
            }
            var names = new Dictionary<string, string> { ["bac_puree"] = "BAC À PURÉE", ["bac_tripes"] = "BAC À TRIPES", ["bac_vaisselle"] = "VAISSELLE" };
            var colors = new Dictionary<string, Color> { ["bac_puree"] = Bd.Hex("a5c94f"), ["bac_tripes"] = Bd.Hex("cf7a33"), ["bac_vaisselle"] = Bd.Hex("9fd0e6") };
            foreach (var kv in level.raw.O("bacs"))
            {
                var cells = ((List<object>)kv.Value).Select(Level.ToCell).ToList();
                var mid = Vector3.zero;
                foreach (var c in cells) mid += new Vector3(c.x, 0, c.y);
                mid /= cells.Count;
                var mw = G(mid);
                MeshKit.Place(MeshKit.Cube, Mats.Tiled(Tex("inox.png"), Vector3.one), transform, mw + new Vector3(0, 0.45f, 0), Quaternion.identity, new Vector3(cells.Count, 0.9f, 1f), true, "bac");
                MeshKit.Place(MeshKit.Cube, Mats.Flat(Bd.Ink, true), transform, mw + new Vector3(0, 0.93f, 0), Quaternion.identity, new Vector3(cells.Count + 0.06f, 0.06f, 1.06f), false);
                var col = colors.TryGetValue(kv.Key, out var cc) ? cc : Color.white;
                MeshKit.Place(MeshKit.Cube, Mats.Flat(col, true), transform, mw + new Vector3(0, 0.96f, 0), Quaternion.identity, new Vector3(cells.Count - 0.24f, 0.05f, 0.76f), false);
                if (kv.Key == "bac_vaisselle")
                    for (int i = 0; i < 3; i++) MeshKit.Place(Props.Plates(), vc, transform, mw + G(-0.5f + i * 0.5f, 0.98f, 0.05f * (i % 2)), Quaternion.identity, Vector3.one);
                else
                {
                    MeshKit.Place(Props.TubFood(col, Range), vc, transform, mw + new Vector3(0, 0.98f, 0), Quaternion.identity, Vector3.one);
                    steamPoints.Add(mw + new Vector3(0, 1.05f, 0)); // le plat du jour fume
                }
                Text3D.Create(transform, names.TryGetValue(kv.Key, out var nm) ? nm : kv.Key, mw + new Vector3(0, 1.6f, 0), Color.white, 0.34f);
            }
        }

        /// Les murs situés entre la caméra et la salle s'abaissent pour laisser voir le jeu.
        public void FaceCamera(float angleDeg)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            var toward = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
            foreach (var key in Sides.Keys)
            {
                bool low = Vector2.Dot(toward, Sides[key]) > 0.17f;
                lowered[key] = low;
                sides[key].tall.gameObject.SetActive(!low);
                sides[key].low.gameObject.SetActive(low);
            }
            foreach (var (plate, side) in doorPlates)
            {
                var p = plate.transform.localPosition;
                p.y = lowered[side] ? 1f : DoorHeight + 0.5f;
                plate.transform.localPosition = p;
            }
        }

        // --- Brouillard -------------------------------------------------------------------
        // Deux voiles (sol et dessus des tables) lisent la même carte de visibilité, un texel par case :
        // les bords sont adoucis par le filtrage au lieu de carrés durs.

        Texture2D fogTex;
        Color32[] fogPx;

        void BuildFog()
        {
            fogTex = new Texture2D(board.width, board.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            fogPx = new Color32[board.width * board.height];
            fogTex.SetPixels32(fogPx); fogTex.Apply();
            for (int layer = 0; layer < 2; layer++)
            {
                var mat = new Material(Shader.Find("Cantine/Fog"));
                mat.SetTexture("_HiddenMap", fogTex);
                mat.SetFloat("_Channel", layer);
                mat.renderQueue = 3000 + layer;
                float h = layer == 0 ? 0.035f : TableHeight + 0.3f;
                MeshKit.Place(MeshKit.PlaneXZ, mat, transform, G(board.width / 2f - 0.5f, h, board.height / 2f - 0.5f), Quaternion.identity, new Vector3(board.width, 1, board.height), false, "brouillard");
            }
        }

        /// Voile les cases que la bande ne voit pas.
        public void SetFog(IEnumerable<Cell> hidden)
        {
            for (int i = 0; i < fogPx.Length; i++) fogPx[i] = new Color32(0, 0, 0, 255);
            foreach (var c in hidden)
            {
                if (!board.InBounds(c)) continue;
                fogPx[c.y * board.width + c.x] = board.IsTable(c) ? new Color32(0, 255, 0, 255) : new Color32(255, 0, 0, 255);
            }
            fogTex.SetPixels32(fogPx); fogTex.Apply();
        }
    }
}
