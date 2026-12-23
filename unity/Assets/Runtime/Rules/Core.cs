// Briques de base du moteur de règles : case, données chiffrées, dés, pion, plateau.
// Portage fidèle de scripts/rules/ (Godot) : aucun lien avec Unity, testable hors moteur.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Cantine
{
    /// Case du plateau (Vector2i de Godot). x vers la droite, y vers le bas.
    public readonly struct Cell : IEquatable<Cell>
    {
        public readonly int x, y;
        public Cell(int x, int y) { this.x = x; this.y = y; }
        public static Cell operator +(Cell a, Cell b) => new Cell(a.x + b.x, a.y + b.y);
        public static Cell operator -(Cell a, Cell b) => new Cell(a.x - b.x, a.y - b.y);
        public static bool operator ==(Cell a, Cell b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(Cell a, Cell b) => !(a == b);
        public bool Equals(Cell o) => x == o.x && y == o.y;
        public override bool Equals(object o) => o is Cell c && Equals(c);
        public override int GetHashCode() => x * 7919 + y;
        public override string ToString() => "[" + x + "," + y + "]";
    }

    /// Valeurs chiffrées lues dans data/*.json. Aucun chiffre de règle n'est écrit en dur ailleurs.
    public sealed class GameData
    {
        /// Lecture d'un fichier de data/ par son nom relatif (« personnages.json », « niveaux/niveau_1.json »).
        public static Func<string, string> Reader;

        public JObj characters = new JObj();
        public JObj movement, staffing, projectiles, rules;
        public List<string> studentNames = new List<string>();

        public static JObj ReadJson(string path) => Json.ParseObj(Reader(path));

        public static GameData LoadDefault()
        {
            var d = new GameData();
            var perso = ReadJson("personnages.json");
            foreach (var kv in perso.O("eleves")) { d.characters[kv.Key] = kv.Value; d.studentNames.Add(kv.Key); }
            foreach (var kv in perso.O("autres")) d.characters[kv.Key] = kv.Value;
            d.movement = perso.O("deplacement");
            d.staffing = perso.O("effectifs");
            d.projectiles = ReadJson("projectiles.json");
            d.projectiles.Remove("_note");
            d.rules = ReadJson("regles_video.json");
            return d;
        }

        public JObj Character(string key) => characters.O(key);
        public int ApCost(string action) => rules.O("points_action").I(action);
        public int ApPerTurn() => rules.O("points_action").I("par_tour");
        public int RollThreshold(string key) => rules.O("jets").I(key);
        public JObj Projectile(string key) => projectiles.O(key);
        public int Rule(string key) => rules.I(key);

        /// Menu du jour d'un niveau : remplace des lignes de la table des projectiles (même clé 2D6).
        public void ApplyMenu(JObj dishes)
        {
            foreach (var kv in dishes)
            {
                if (kv.Key.StartsWith("_")) continue;
                projectiles[kv.Key] = kv.Value;
            }
        }
    }

    /// Un jet de dés, gardé pour l'affichage.
    public sealed class Roll
    {
        public string label; public List<int> faces = new List<int>(); public int bonus, total;
    }

    /// Générateur de dés à graine : tout tirage aléatoire du jeu passe par ici.
    public sealed class DiceRoller
    {
        public readonly List<Roll> history = new List<Roll>();
        readonly GodotRng rng;
        readonly Queue<int> forced = new Queue<int>();
        /// Appelé à chaque face tirée (enregistrement des témoins, affichage).
        public Action<int> onFace;

        public DiceRoller(long seed = 0) { rng = new GodotRng(unchecked((ulong)seed)); }
        public long RngSeed => unchecked((long)rng.Seed);
        public long RngState => unchecked((long)rng.State);

        public void Restore(long seed, long state)
        {
            rng.SetSeed(unchecked((ulong)seed));
            rng.State = unchecked((ulong)state);
            forced.Clear();
        }

        public void Force(IEnumerable<int> values) { foreach (var v in values) forced.Enqueue(v); }

        public int D6()
        {
            int f = forced.Count > 0 ? forced.Dequeue() : rng.RandiRange(1, 6);
            onFace?.Invoke(f);
            return f;
        }

        public Roll RollDice(int count, int bonus = 0, string label = "")
        {
            var r = new Roll { label = label, bonus = bonus, total = bonus };
            for (int i = 0; i < count; i++) { int f = D6(); r.faces.Add(f); r.total += f; }
            history.Add(r);
            return r;
        }

        /// Dégâts selon la table des projectiles : {"d6": n}, {"demi": n} ou {"fixe": n}.
        /// « Demi-dé » : 1-2 = 1, 3-4 = 2, 5-6 = 3.
        public Roll RollDamage(JObj spec, string label = "degats")
        {
            if (spec.ContainsKey("fixe"))
            {
                var f = new Roll { label = label, bonus = spec.I("fixe"), total = spec.I("fixe") };
                history.Add(f);
                return f;
            }
            if (spec.ContainsKey("demi"))
            {
                var r = RollDice(spec.I("demi"), 0, label);
                int t = 0;
                foreach (var f in r.faces) t += (int)Math.Ceiling(f / 2.0);
                r.total = t;
                return r;
            }
            return RollDice(spec.ContainsKey("d6") ? spec.I("d6") : 0, 0, label);
        }
    }

    public enum Kind { Student, Teacher, Cook, Neutral, Cart }

    public enum Status
    {
        Active,     // en jeu, contrôlé normalement
        Saturated,  // moral à 0 : file vers la sortie
        Captured,   // tenu par un prof (sous son pion)
        Fleeing,    // neutre en fuite
        Berserk,    // neutre devenu fou furieux
        Out,        // hors du terrain
    }

    /// Un pion : élève, prof, cuisinier, neutre ou chariot. Pure donnée.
    public sealed class Unit
    {
        public const int NoTeam = -1;
        public int id;
        public Kind kind = Kind.Student;
        public string name = "";
        public int team = NoTeam;
        public Cell pos;
        public Status status = Status.Active;
        public int moral, maxMoral, dexD6, dexBonus;
        public int ap, apBonus;
        public bool hasShot, onTable;
        public int turnsOnTable;
        public bool loaded, rallied;
        public int captorId = -1;
        public List<int> captiveIds = new List<int>();

        public bool IsOnBoard => status != Status.Out;
        public bool IsControllable => status == Status.Active && team != NoTeam;
        public bool IsPerson => kind == Kind.Student || kind == Kind.Neutral;

        public string KindKey
        {
            get
            {
                switch (kind)
                {
                    case Kind.Student: return "eleve";
                    case Kind.Teacher: return "prof";
                    case Kind.Cook: return "cuisinier";
                    case Kind.Neutral: return "neutre";
                    default: return "chariot";
                }
            }
        }
    }

    public enum Terrain { Floor, Kitchen, Wall, Table, Door, Tap, Tub, DishTub, Puddle }

    /// Grille du plateau : terrain seulement (les pions sont dans GameState).
    public sealed class Board
    {
        public static readonly Dictionary<char, Terrain> Symbols = new Dictionary<char, Terrain>
        {
            ['.'] = Terrain.Floor, [','] = Terrain.Kitchen, ['#'] = Terrain.Wall, ['T'] = Terrain.Table, ['D'] = Terrain.Door,
            ['R'] = Terrain.Tap, ['B'] = Terrain.Tub, ['V'] = Terrain.DishTub, ['~'] = Terrain.Puddle,
        };

        /// Les 8 directions dans l'ordre de rotation vers la gauche (haut, haut-gauche, gauche…).
        public static readonly Cell[] Directions =
        {
            new Cell(0, -1), new Cell(-1, -1), new Cell(-1, 0), new Cell(-1, 1),
            new Cell(0, 1), new Cell(1, 1), new Cell(1, 0), new Cell(1, -1),
        };

        public int width, height;
        Terrain[] cells;
        int[] wallSums;

        public static Board FromAscii(IList<string> rows)
        {
            var b = new Board { height = rows.Count };
            foreach (var r in rows) b.width = Math.Max(b.width, r.Length);
            b.cells = Enumerable.Repeat(Terrain.Wall, b.width * b.height).ToArray();
            for (int y = 0; y < b.height; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    if (!Symbols.TryGetValue(rows[y][x], out var t)) throw new FormatException("Symbole de plan inconnu : " + rows[y][x]);
                    b.cells[y * b.width + x] = t;
                }
            return b;
        }

        public bool InBounds(Cell c) => c.x >= 0 && c.y >= 0 && c.x < width && c.y < height;
        public Terrain TerrainAt(Cell c) => InBounds(c) ? cells[c.y * width + c.x] : Terrain.Wall;

        public bool IsGround(Cell c)
        {
            var t = TerrainAt(c);
            return t == Terrain.Floor || t == Terrain.Kitchen || t == Terrain.Door || t == Terrain.Puddle;
        }

        public bool IsPuddle(Cell c) => TerrainAt(c) == Terrain.Puddle;
        public bool IsTable(Cell c) => TerrainAt(c) == Terrain.Table;
        public bool IsDoor(Cell c) => TerrainAt(c) == Terrain.Door;
        public bool IsKitchen(Cell c) => TerrainAt(c) == Terrain.Kitchen;
        public bool IsTap(Cell c) => TerrainAt(c) == Terrain.Tap;
        public bool IsTub(Cell c) { var t = TerrainAt(c); return t == Terrain.Tub || t == Terrain.DishTub; }
        /// Seuls les murs arrêtent un projectile (livret).
        public bool BlocksShot(Cell c) => TerrainAt(c) == Terrain.Wall;
        public bool IsObstacle(Cell c) => !IsGround(c);

        /// Nombre de murs dans le rectangle englobant deux cases (sommes cumulées).
        public int WallsInRect(Cell a, Cell b)
        {
            if (wallSums == null) BuildWallSums();
            int x0 = Clamp(Math.Min(a.x, b.x), 0, width - 1);
            int x1 = Clamp(Math.Max(a.x, b.x), 0, width - 1) + 1;
            int y0 = Clamp(Math.Min(a.y, b.y), 0, height - 1);
            int y1 = Clamp(Math.Max(a.y, b.y), 0, height - 1) + 1;
            int w = width + 1;
            return wallSums[y1 * w + x1] - wallSums[y0 * w + x1] - wallSums[y1 * w + x0] + wallSums[y0 * w + x0];
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        void BuildWallSums()
        {
            int w = width + 1;
            wallSums = new int[w * (height + 1)];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int wall = cells[y * width + x] == Terrain.Wall ? 1 : 0;
                    wallSums[(y + 1) * w + x + 1] = wall + wallSums[y * w + x + 1] + wallSums[(y + 1) * w + x] - wallSums[y * w + x];
                }
        }

        public List<Cell> CellsOf(Terrain kind)
        {
            var o = new List<Cell>();
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (cells[y * width + x] == kind) o.Add(new Cell(x, y));
            return o;
        }

        public List<Cell> Doors() => CellsOf(Terrain.Door);

        public static Cell[] Neighbors8(Cell c)
        {
            var o = new Cell[8];
            for (int i = 0; i < 8; i++) o[i] = c + Directions[i];
            return o;
        }

        /// Distance du livret : nombre de cases en se déplaçant dans les 8 directions.
        public static int Distance(Cell a, Cell b) => Math.Max(Math.Abs(a.x - b.x), Math.Abs(a.y - b.y));
        public static bool Adjacent(Cell a, Cell b) => a != b && Distance(a, b) == 1;
    }

    /// Niveau lu dans data/niveaux/*.json et mise en place d'une partie (livret, « mise en place »).
    public sealed class Level
    {
        public const int StudentsPerTable = 3;
        public string name = "", file = "";
        public JObj raw;

        public static Level LoadFile(string path)
        {
            var lv = new Level { raw = GameData.ReadJson(path), file = path };
            lv.name = lv.raw.S("nom");
            return lv;
        }

        public JObj Menu() => raw.ObjOrEmpty("menu").ObjOrEmpty("plats");
        public string MenuName() => raw.ObjOrEmpty("menu").Get("nom", "") as string ?? "";
        public string Decor(string part, string fallback) => raw.ObjOrEmpty("decor").Get(part, fallback) as string ?? fallback;
        public bool KitchenMess() => raw.Get("cuisine_en_desordre", false) is bool b && b;
        public JObj Options() => raw.ObjOrEmpty("options");
        public Board MakeBoard() => Board.FromAscii(raw.A("plan").Select(o => (string)o).ToList());

        public static Cell ToCell(object v) { var a = (List<object>)v; return new Cell(Json.ToInt(a[0]), Json.ToInt(a[1])); }

        public List<Cell> Seats(string table) => raw.O("places").A(table).Select(ToCell).ToList();
        public List<Cell> DoorCells(string door) => raw.O("portes").A(door).Select(ToCell).ToList();
        public List<object> TablesFor(int players) => raw.O("repartition").A(players.ToString());

        /// Crée la partie : élèves autour de leurs tables (3 par table), neutres sur les cases N,
        /// les élèves des tables libres deviennent des neutres, cuisinier et chariots à leur place.
        public GameState BuildState(GameData data, DiceRoller dice, int players)
        {
            var state = new GameState(MakeBoard(), data, dice);
            var names = data.studentNames;
            var assignment = TablesFor(players);
            var used = new List<string>();
            for (int team = 0; team < assignment.Count; team++)
            {
                int i = 0;
                foreach (var t in (List<object>)assignment[team])
                {
                    string key = Json.ToInt(t).ToString();
                    used.Add(key);
                    var places = Seats(key);
                    for (int k = 0; k < StudentsPerTable; k++) { state.AddStudent(names[i % names.Count], team, places[k]); i++; }
                }
            }
            foreach (var key in raw.O("places").Keys)
            {
                if (used.Contains(key)) continue;
                var places = Seats(key);
                for (int k = 0; k < StudentsPerTable; k++) state.AddUnit(Kind.Neutral, "neutre", places[k]);
            }
            foreach (var v in raw.A("places_neutres")) state.AddUnit(Kind.Neutral, "neutre", ToCell(v));
            state.AddUnit(Kind.Cook, "cuisinier", ToCell(raw["cuisinier"]));
            foreach (var kv in raw.O("chariots")) state.AddUnit(Kind.Cart, "chariot", ToCell(kv.Value), Unit.NoTeam, kv.Key);
            foreach (var u in state.units) u.loaded = u.kind == Kind.Student;
            state.teamCount = assignment.Count;
            foreach (var key in raw.O("portes").Keys) state.doors[key] = DoorCells(key);
            return state;
        }
    }

    /// Tri de Godot (introsort, non stable) : même ordre final que sort_custom à comparateur égal.
    public static class GodotSort
    {
        const int Threshold = 16;

        public static void Sort<T>(List<T> list, Func<T, T, bool> less)
        {
            var a = list.ToArray();
            if (a.Length > 0) { Introsort(a, 0, a.Length, Bitlog(a.Length) * 2, less); FinalInsertion(a, 0, a.Length, less); }
            for (int i = 0; i < a.Length; i++) list[i] = a[i];
        }

        static int Bitlog(int n) { int k = 0; while (n != 1) { n >>= 1; k++; } return k; }

        static T Median<T>(T a, T b, T c, Func<T, T, bool> less)
        {
            if (less(a, b)) { if (less(b, c)) return b; if (less(a, c)) return c; return a; }
            if (less(a, c)) return a;
            if (less(b, c)) return c;
            return b;
        }

        static void Introsort<T>(T[] a, int first, int last, int depth, Func<T, T, bool> less)
        {
            while (last - first > Threshold)
            {
                if (depth == 0) { PartialSort(a, first, last, last, less); return; }
                depth--;
                int cut = Partition(a, first, last, Median(a[first], a[first + (last - first) / 2], a[last - 1], less), less);
                Introsort(a, cut, last, depth, less);
                last = cut;
            }
        }

        static int Partition<T>(T[] a, int first, int last, T pivot, Func<T, T, bool> less)
        {
            while (true)
            {
                while (less(a[first], pivot)) first++;
                last--;
                while (less(pivot, a[last])) last--;
                if (!(first < last)) return first;
                (a[first], a[last]) = (a[last], a[first]);
                first++;
            }
        }

        static void PushHeap<T>(T[] a, int first, int hole, int top, T value, Func<T, T, bool> less)
        {
            int parent = (hole - 1) / 2;
            while (hole > top && less(a[first + parent], value)) { a[first + hole] = a[first + parent]; hole = parent; parent = (hole - 1) / 2; }
            a[first + hole] = value;
        }

        static void AdjustHeap<T>(T[] a, int first, int hole, int len, T value, Func<T, T, bool> less)
        {
            int top = hole, second = 2 * hole + 2;
            while (second < len)
            {
                if (less(a[first + second], a[first + second - 1])) second--;
                a[first + hole] = a[first + second];
                hole = second;
                second = 2 * (second + 1);
            }
            if (second == len) { a[first + hole] = a[first + second - 1]; hole = second - 1; }
            PushHeap(a, first, hole, top, value, less);
        }

        static void PopHeap<T>(T[] a, int first, int last, int result, T value, Func<T, T, bool> less)
        {
            a[result] = a[first];
            AdjustHeap(a, first, 0, last - first, value, less);
        }

        static void PartialSort<T>(T[] a, int first, int last, int middle, Func<T, T, bool> less)
        {
            int len = middle - first;
            if (len >= 2)
                for (int parent = (len - 2) / 2; ; parent--) { AdjustHeap(a, first, parent, len, a[first + parent], less); if (parent == 0) break; }
            for (int i = middle; i < last; i++)
                if (less(a[i], a[first])) PopHeap(a, first, middle, i, a[i], less);
            while (middle - first > 1) { PopHeap(a, first, middle - 1, middle - 1, a[middle - 1], less); middle--; }
        }

        static void UnguardedLinearInsert<T>(T[] a, int last, T value, Func<T, T, bool> less)
        {
            int next = last - 1;
            while (less(value, a[next])) { a[last] = a[next]; last = next; next--; }
            a[last] = value;
        }

        static void LinearInsert<T>(T[] a, int first, int last, Func<T, T, bool> less)
        {
            T val = a[last];
            if (less(val, a[first])) { for (int i = last; i > first; i--) a[i] = a[i - 1]; a[first] = val; }
            else UnguardedLinearInsert(a, last, val, less);
        }

        static void InsertionSort<T>(T[] a, int first, int last, Func<T, T, bool> less)
        {
            if (first == last) return;
            for (int i = first + 1; i != last; i++) LinearInsert(a, first, i, less);
        }

        static void FinalInsertion<T>(T[] a, int first, int last, Func<T, T, bool> less)
        {
            if (last - first > Threshold)
            {
                InsertionSort(a, first, first + Threshold, less);
                for (int i = first + Threshold; i != last; i++) UnguardedLinearInsert(a, i, a[i], less);
            }
            else InsertionSort(a, first, last, less);
        }
    }
}
