// Déplacements, chemins, trajectoires, vue, probabilités, tirs et actions spéciales.
// Portage de movement.gd, pathing.gd, trajectory.gd, visibility.gd, odds.gd, combat.gd, special_actions.gd.
// L'ordre des parcours de dictionnaires est celui de Godot (ordre d'insertion) : il décide des choix de l'IA.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Cantine
{
    public static class Movement
    {
        static bool CanStand(GameState s, Unit u, Cell c, bool onTable)
        {
            if (onTable) { if (!s.board.IsTable(c)) return false; }
            else if (!s.board.IsGround(c)) return false;
            var other = s.UnitAt(c);
            return other == null || other == u;
        }

        /// Pas élémentaire d'une case à une case voisine.
        public static bool CanStep(GameState s, Unit u, Cell from, Cell to)
        {
            if (!Board.Adjacent(from, to)) return false;
            if (!CanStand(s, u, to, u.onTable)) return false;
            var d = to - from;
            if (d.x != 0 && d.y != 0 && !u.onTable)
            {
                // On ne se faufile pas en diagonale entre deux obstacles (tables, murs, bacs).
                if (s.board.IsObstacle(new Cell(to.x, from.y)) && s.board.IsObstacle(new Cell(from.x, to.y))) return false;
            }
            return true;
        }

        /// 1 PA, ou plus sur une flaque. Les chariots et les élèves debout sur une table ne sont pas ralentis.
        public static int StepCost(GameState s, Unit u, Cell to)
        {
            int b = s.data.ApCost("deplacement");
            if (u.kind != Kind.Cart && !u.onTable && s.board.IsPuddle(to))
            {
                var pa = s.data.rules.O("points_action");
                return pa.ContainsKey("flaque") ? pa.I("flaque") : b;
            }
            return b;
        }

        /// Recherche du moindre coût (Dijkstra par paliers). costs garde l'ordre de découverte.
        static void Search(GameState s, Unit u, int budget, Cell? dest, out Dictionary<Cell, int> costs, out Dictionary<Cell, Cell> came)
        {
            costs = new Dictionary<Cell, int> { [u.pos] = 0 };
            came = new Dictionary<Cell, Cell> { [u.pos] = u.pos };
            var buckets = new Dictionary<int, List<Cell>> { [0] = new List<Cell> { u.pos } };
            int k = 0, top = 0;
            while (k <= top && k <= budget)
            {
                if (buckets.TryGetValue(k, out var list))
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var c = list[i];
                        if (costs[c] != k) continue;
                        if (dest.HasValue && c == dest.Value) return;
                        foreach (var n in Board.Neighbors8(c))
                        {
                            if (!CanStep(s, u, c, n)) continue;
                            int nc = k + (u.kind == Kind.Cart ? 1 : StepCost(s, u, n));
                            if (nc > budget || (costs.TryGetValue(n, out var old) && old <= nc)) continue;
                            costs[n] = nc;
                            came[n] = c;
                            if (!buckets.TryGetValue(nc, out var bl)) { bl = new List<Cell>(); buckets[nc] = bl; }
                            bl.Add(n);
                            top = Math.Max(top, nc);
                        }
                    }
                    buckets.Remove(k);
                }
                k++;
            }
        }

        /// Cases atteignables avec `budget` PA (par défaut les PA du pion) : case -> coût.
        public static Dictionary<Cell, int> Reachable(GameState s, Unit u, int budget = -1)
        {
            if (budget < 0) budget = u.ap;
            Search(s, u, budget, null, out var costs, out _);
            return costs;
        }

        /// Chemin le moins coûteux (cases après le départ, arrivée comprise). Vide si inaccessible.
        public static List<Cell> PathTo(GameState s, Unit u, Cell dest, int budget = 1 << 20)
        {
            var path = new List<Cell>();
            if (dest == u.pos) return path;
            Search(s, u, budget, dest, out _, out var came);
            if (!came.ContainsKey(dest)) return path;
            var cur = dest;
            while (cur != u.pos) { path.Insert(0, cur); cur = came[cur]; }
            return path;
        }

        public static int PathCost(GameState s, Unit u, List<Cell> path) => path.Sum(c => StepCost(s, u, c));

        public static List<Cell> Move(GameState s, Unit u, Cell dest)
        {
            var path = PathTo(s, u, dest);
            int cost = PathCost(s, u, path);
            if (path.Count == 0 || cost > u.ap) return new List<Cell>();
            u.ap -= cost;
            u.pos = dest;
            s.RefreshLoaded(u);
            return path;
        }

        /// Monter sur une table : depuis une case au contact, avec tous ses PA. Pas de tir ce tour.
        public static bool CanClimb(GameState s, Unit u, Cell t) =>
            !u.onTable && u.ap == s.MaxAp(u) && Board.Adjacent(u.pos, t) && s.board.IsTable(t) && !s.IsOccupied(t);

        public static bool Climb(GameState s, Unit u, Cell t)
        {
            if (!CanClimb(s, u, t)) return false;
            u.ap = 0; u.hasShot = true;
            u.pos = t; u.onTable = true; u.turnsOnTable = 0;
            s.RefreshLoaded(u);
            return true;
        }

        public static bool CanDescend(GameState s, Unit u, Cell f) =>
            u.onTable && u.ap == s.MaxAp(u) && Board.Adjacent(u.pos, f) && s.board.IsGround(f) && !s.IsOccupied(f);

        public static bool Descend(GameState s, Unit u, Cell f)
        {
            if (!CanDescend(s, u, f)) return false;
            u.ap = 0; u.hasShot = true;
            u.pos = f; u.onTable = false; u.turnsOnTable = 0;
            s.RefreshLoaded(u);
            return true;
        }

        /// Pousser un chariot au contact, de 3 cases au plus. Pas de tir pour le pousseur ce tour.
        public static bool PushCart(GameState s, Unit pusher, Unit cart, Cell dest)
        {
            int cost = s.data.ApCost("pousser_chariot");
            if (cart.kind != Kind.Cart || pusher.hasShot || pusher.ap < cost) return false;
            if (!Board.Adjacent(pusher.pos, cart.pos)) return false;
            var path = PathTo(s, cart, dest);
            if (path.Count == 0 || path.Count > s.data.Rule("chariot_cases_max")) return false;
            cart.pos = dest;
            pusher.ap -= cost;
            pusher.hasShot = true;
            return true;
        }
    }

    public static class Pathing
    {
        public const int Far = 1 << 20;

        /// Distance au sol (en pas, 8 directions) depuis un ensemble de cases, en ignorant les pions.
        public static Dictionary<Cell, int> Field(Board b, IEnumerable<Cell> sources, bool onlyKitchen = false)
        {
            var dist = new Dictionary<Cell, int>();
            var frontier = new List<Cell>();
            foreach (var s in sources)
                if (b.IsGround(s) && !dist.ContainsKey(s)) { dist[s] = 0; frontier.Add(s); }
            while (frontier.Count > 0)
            {
                var next = new List<Cell>();
                foreach (var c in frontier)
                {
                    int d = dist[c] + 1;
                    foreach (var n in Board.Neighbors8(c))
                    {
                        if (dist.ContainsKey(n) || !b.IsGround(n)) continue;
                        if (onlyKitchen && !b.IsKitchen(n)) continue;
                        var st = n - c;
                        if (st.x != 0 && st.y != 0 && b.IsObstacle(new Cell(n.x, c.y)) && b.IsObstacle(new Cell(c.x, n.y))) continue;
                        dist[n] = d;
                        next.Add(n);
                    }
                }
                frontier = next;
            }
            return dist;
        }

        public static List<Cell> GroundAround(Board b, Cell c) => Board.Neighbors8(c).Where(b.IsGround).ToList();

        public static int Get(Dictionary<Cell, int> f, Cell c, int fallback = Far) => f.TryGetValue(c, out var v) ? v : fallback;

        /// Fait avancer le pion d'au plus `steps` cases vers le but décrit par `goal` (nul sur les cases visées).
        public static List<Cell> Advance(GameState s, Unit u, Dictionary<Cell, int> goal, int steps, bool stopOnDoor = false, bool onlyKitchen = false)
        {
            var came = new Dictionary<Cell, Cell> { [u.pos] = u.pos };
            var frontier = new List<Cell> { u.pos };
            var best = u.pos;
            int bestValue = Get(goal, u.pos);
            int depth = 0;
            while (frontier.Count > 0 && depth < steps && bestValue > 0)
            {
                depth++;
                var next = new List<Cell>();
                foreach (var c in frontier)
                {
                    if (stopOnDoor && s.board.IsDoor(c) && c != u.pos) continue;
                    foreach (var n in Board.Neighbors8(c))
                    {
                        if (came.ContainsKey(n) || !Movement.CanStep(s, u, c, n)) continue;
                        if (onlyKitchen && !s.board.IsKitchen(n)) continue;
                        came[n] = c;
                        next.Add(n);
                        int v = Get(goal, n);
                        if (v < bestValue) { bestValue = v; best = n; }
                    }
                }
                frontier = next;
            }
            var path = new List<Cell>();
            var cur = best;
            while (cur != u.pos) { path.Insert(0, cur); cur = came[cur]; }
            if (path.Count > 0) u.pos = best;
            return path;
        }
    }

    public static class Trajectory
    {
        /// Cases parcourues après le tireur, cible comprise (livret, figure 2).
        public static List<Cell> Cells(Cell from, Cell to)
        {
            var o = new List<Cell>();
            var cur = from;
            while (cur != to) { cur += new Cell(Math.Sign(to.x - cur.x), Math.Sign(to.y - cur.y)); o.Add(cur); }
            return o;
        }

        /// La droite entre les centres des deux cases traverse-t-elle un mur ? Calcul en simple précision,
        /// comme Vector2 chez Godot, pour trancher les cas limites de la même façon.
        public static bool BlockedByWall(Board b, Cell from, Cell to)
        {
            if (b.WallsInRect(from, to) == 0) return false;
            float ax = from.x, ay = from.y, bx = to.x, by = to.y;
            float dist = MathF.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
            int samples = Math.Max(1, (int)Math.Ceiling((double)dist * 8.0));
            for (int i = 1; i < samples; i++)
            {
                float w = (float)((double)i / samples);
                float px = ax + (bx - ax) * w, py = ay + (by - ay) * w;
                var c = new Cell((int)MathF.Round(px, MidpointRounding.AwayFromZero), (int)MathF.Round(py, MidpointRounding.AwayFromZero));
                if (c != from && c != to && b.BlocksShot(c)) return true;
            }
            return false;
        }

        /// Case de chute d'un tir raté (« a » de la figure 1) : la dernière case avant la cible.
        public static Cell LandingCell(Cell from, Cell to)
        {
            var p = Cells(from, to);
            return p.Count >= 2 ? p[p.Count - 2] : from;
        }

        /// a (case de chute), b (juste avant a sur la trajectoire), puis 1 à 6 autour de a (figure 1).
        public static List<Cell> MissCandidates(Cell from, Cell to)
        {
            var a = LandingCell(from, to);
            var forward = to - a;
            int i = Array.IndexOf(Board.Directions, forward);
            var o = new List<Cell> { a };
            if (i < 0) return o;
            foreach (var k in new[] { 4, 3, 5, 2, 6, 1, 7 }) o.Add(a + Board.Directions[(i + k) % 8]);
            return o;
        }
    }

    /// Ligne de vue et brouillard de guerre : une bande voit ce que voient ses élèves. Seuls les murs cachent.
    public static class Visibility
    {
        public static List<Unit> Watchers(GameState s, int team) =>
            s.units.Where(u => u.team == team && u.IsOnBoard && u.kind != Kind.Cart).ToList();

        public static bool CanSee(GameState s, int team, Cell c) =>
            Watchers(s, team).Any(w => !Trajectory.BlockedByWall(s.board, w.pos, c));

        public static bool UnitVisible(GameState s, int team, Unit u) => u.team == team || CanSee(s, team, u.pos);

        public static HashSet<Cell> HiddenCells(GameState s, int team)
        {
            var o = new HashSet<Cell>();
            var ws = Watchers(s, team);
            for (int y = 0; y < s.board.height; y++)
                for (int x = 0; x < s.board.width; x++)
                {
                    var c = new Cell(x, y);
                    if (s.board.TerrainAt(c) == Terrain.Wall) continue;
                    if (!ws.Any(w => !Trajectory.BlockedByWall(s.board, w.pos, c))) o.Add(c);
                }
            return o;
        }
    }

    /// Probabilités des jets du livret, calculées à partir des données. Sert à l'IA ; le joueur n'en voit rien.
    public sealed class Odds
    {
        readonly GameData data;
        readonly Dictionary<int, Dictionary<int, double>> sumCache = new Dictionary<int, Dictionary<int, double>>();
        readonly Dictionary<(int, int, int), double> expectedCache = new Dictionary<(int, int, int), double>();

        public Odds(GameData d) { data = d; }

        public Dictionary<int, double> SumDistribution(int count)
        {
            if (sumCache.TryGetValue(count, out var c)) return c;
            var dist = new Dictionary<int, double> { [0] = 1.0 };
            for (int i = 0; i < count; i++)
            {
                var next = new Dictionary<int, double>();
                foreach (var kv in dist)
                    for (int face = 1; face <= 6; face++)
                        next[kv.Key + face] = (next.TryGetValue(kv.Key + face, out var v) ? v : 0.0) + kv.Value / 6.0;
                dist = next;
            }
            sumCache[count] = dist;
            return dist;
        }

        public double ChanceAtLeast(int d6, int bonus, int threshold)
        {
            double p = 0.0;
            foreach (var kv in SumDistribution(d6)) if (kv.Key + bonus >= threshold) p += kv.Value;
            return p;
        }

        public static double MeanDamage(JObj spec)
        {
            if (spec.ContainsKey("fixe")) return spec.D("fixe");
            if (spec.ContainsKey("demi")) return 2.0 * spec.D("demi");
            return 3.5 * (spec.ContainsKey("d6") ? spec.D("d6") : 0.0);
        }

        public double ExpectedDamage(int d6, int bonus, int distance)
        {
            var key = (d6, bonus, distance);
            if (expectedCache.TryGetValue(key, out var e)) return e;
            double total = 0.0;
            foreach (var kv in SumDistribution(2))
            {
                var proj = data.Projectile(kv.Key.ToString());
                total += kv.Value * ChanceAtLeast(d6, bonus, distance + proj.I("cx")) * MeanDamage(proj.O("degats"));
            }
            expectedCache[key] = total;
            return total;
        }

        public double HitChance(int d6, int bonus, int distance)
        {
            double total = 0.0;
            foreach (var kv in SumDistribution(2))
                total += kv.Value * ChanceAtLeast(d6, bonus, distance + data.Projectile(kv.Key.ToString()).I("cx"));
            return total;
        }
    }

    public enum NeutralReaction { None, Rallied, Fleeing, Berserk }

    /// Compte rendu d'un tir, pour l'affichage (dés, seuil, victime).
    public sealed class ShotReport
    {
        public bool ok; public string reason = "";
        public bool watering; public int shooterId, targetId;
        public Roll projectileRoll; public string projectile, projectileName;
        public int distance, cx, threshold; public List<Cell> trajectory;
        public Roll dexRoll; public bool hit; public Cell? landingCell;
        public int victimId = -1; public Roll damageRoll; public int damage; public bool saturated;
        public NeutralReaction? neutralReaction;
    }

    public static class Combat
    {
        /// Raison du refus (texte vide si le tir est possible).
        public static string CannotShootReason(GameState s, Unit shooter, Unit target, bool watering = false)
        {
            int cost = s.data.ApCost(watering ? "arrosage" : "tir");
            if (shooter.status != Status.Active && shooter.status != Status.Berserk) return "tireur_hors_jeu";
            if (shooter.dexD6 == 0 && shooter.dexBonus == 0) return "ne_tire_pas";
            if (shooter.hasShot) return "deja_tire";
            if (shooter.ap < cost) return "pas_assez_de_pa";
            if (target == shooter || !target.IsOnBoard || target.kind == Kind.Cart) return "cible_invalide";
            if (target.status == Status.Captured) return "cible_invalide";
            if (target.status == Status.Saturated) return "cible_saturee";
            if (watering)
            {
                if (!s.IsNearTap(shooter)) return "pas_de_robinet";
                if (Board.Distance(shooter.pos, target.pos) > s.data.Projectile("robinet").I("portee_max")) return "trop_loin";
            }
            else if (!(shooter.loaded || s.AtAmmoSource(shooter))) return "pas_de_munitions";
            if (Trajectory.BlockedByWall(s.board, shooter.pos, target.pos)) return "mur";
            if (MaxRoll(shooter) < Board.Distance(shooter.pos, target.pos) + MinCx(s, watering)) return "hors_de_portee";
            return "";
        }

        public static int MaxRoll(Unit shooter) => shooter.dexD6 * 6 + shooter.dexBonus;

        public static int MinCx(GameState s, bool watering)
        {
            if (watering) return s.data.Projectile("robinet").I("cx");
            int best = 1 << 30;
            for (int r = 2; r <= 12; r++) best = Math.Min(best, s.data.Projectile(r.ToString()).I("cx"));
            return best;
        }

        public static ShotReport ResolveShot(GameState s, Unit shooter, Unit target, bool watering = false)
        {
            string reason = CannotShootReason(s, shooter, target, watering);
            if (reason != "") return new ShotReport { ok = false, reason = reason };
            var rep = new ShotReport { ok = true, watering = watering, shooterId = shooter.id, targetId = target.id };
            string key = "robinet";
            if (!watering)
            {
                var pick = s.dice.RollDice(2, 0, "projectile");
                rep.projectileRoll = pick;
                key = pick.total.ToString();
            }
            var proj = s.data.Projectile(key);
            int distance = Board.Distance(shooter.pos, target.pos);
            rep.projectile = key;
            rep.projectileName = proj.S("nom");
            rep.distance = distance;
            rep.cx = proj.I("cx");
            rep.threshold = distance + rep.cx;
            rep.trajectory = Trajectory.Cells(shooter.pos, target.pos);
            var dex = s.dice.RollDice(shooter.dexD6, shooter.dexBonus, "dexterite");
            rep.dexRoll = dex;
            rep.hit = dex.total >= rep.threshold;
            PayShot(s, shooter, watering);
            var victim = target;
            if (!rep.hit)
            {
                victim = MissVictim(s, shooter, target);
                rep.landingCell = Trajectory.LandingCell(shooter.pos, target.pos);
            }
            if (victim == null) { rep.victimId = -1; return rep; }
            rep.victimId = victim.id;
            var dmg = s.dice.RollDamage(proj.O("degats"));
            rep.damageRoll = dmg;
            rep.damage = dmg.total;
            int before = victim.moral;
            rep.saturated = s.ApplyDamage(victim, dmg.total);
            s.ScoreHit(shooter.team, victim, before - victim.moral);
            rep.neutralReaction = NeutralReaction.None;
            if (victim.kind == Kind.Neutral && !rep.saturated && victim.status == Status.Active)
                rep.neutralReaction = NeutralHit(s, victim, shooter);
            return rep;
        }

        static void PayShot(GameState s, Unit shooter, bool watering)
        {
            shooter.ap -= s.data.ApCost(watering ? "arrosage" : "tir");
            shooter.hasShot = true;
            if (!watering && !s.AtAmmoSource(shooter)) shooter.loaded = false;
        }

        /// Premier pion touché par la retombée, dans l'ordre de la figure 1 (ni la cible, ni le tireur).
        static Unit MissVictim(GameState s, Unit shooter, Unit target)
        {
            foreach (var c in Trajectory.MissCandidates(shooter.pos, target.pos))
            {
                var u = s.UnitAt(c);
                if (u != null && u != target && u != shooter && u.kind != Kind.Cart) return u;
            }
            return null;
        }

        /// Neutre touché : 1 il rejoint le camp du tireur, 2 à 5 il fuit, 6 il devient berserk.
        public static NeutralReaction NeutralHit(GameState s, Unit neutral, Unit shooter)
        {
            int r = s.dice.RollDice(1, 0, "neutre_touche").total;
            if (r <= s.data.RollThreshold("neutre_rallie_max") && shooter.team != Unit.NoTeam)
            {
                neutral.team = shooter.team; neutral.rallied = true;
                return NeutralReaction.Rallied;
            }
            if (r >= s.data.RollThreshold("neutre_berserk_min"))
            {
                neutral.status = Status.Berserk; neutral.loaded = true;
                return NeutralReaction.Berserk;
            }
            neutral.status = Status.Fleeing;
            return NeutralReaction.Fleeing;
        }
    }

    public sealed class SpecialResult { public bool ok; public string reason = ""; public Roll roll; public bool success; }

    /// Captures par les profs, plongeon du cuisinier, projection dans un bac ou un chariot.
    public static class SpecialActions
    {
        public static SpecialResult AttemptCapture(GameState s, Unit teacher, Unit student)
        {
            if (!CanBeGrabbed(teacher, student)) return new SpecialResult { reason = "impossible" };
            var r = s.dice.RollDice(1, 0, "capture");
            bool ok = r.total <= s.data.RollThreshold("capture_max");
            if (ok) Capture(teacher, student);
            return new SpecialResult { ok = true, roll = r, success = ok };
        }

        public static SpecialResult AttemptDoubleCapture(GameState s, Unit teacher, Unit a, Unit b)
        {
            if (a == b || !CanBeGrabbed(teacher, a) || !CanBeGrabbed(teacher, b)) return new SpecialResult { reason = "impossible" };
            var r = s.dice.RollDice(1, 0, "double_capture");
            bool ok = r.total <= s.data.RollThreshold("double_capture_max");
            if (ok) { Capture(teacher, a); Capture(teacher, b); }
            return new SpecialResult { ok = true, roll = r, success = ok };
        }

        static bool CanBeGrabbed(Unit teacher, Unit student) =>
            teacher.kind == Kind.Teacher && teacher.status == Status.Active && student.IsPerson
            && student.team != Unit.NoTeam && student.status == Status.Active && Board.Adjacent(teacher.pos, student.pos);

        static void Capture(Unit teacher, Unit student)
        {
            student.status = Status.Captured;
            student.captorId = teacher.id;
            student.pos = teacher.pos;
            student.onTable = false;
            teacher.captiveIds.Add(student.id);
        }

        /// Plongeon par le cuisinier : au contact de l'élève et à une ou deux cases d'un bac ou d'un chariot.
        public static SpecialResult AttemptPlunge(GameState s, Unit cook, Unit student)
        {
            int maxDist = s.data.Rule("distance_max_bac");
            if (cook.kind != Kind.Cook || cook.status != Status.Active || !Board.Adjacent(cook.pos, student.pos)
                || student.status != Status.Active || s.DistanceToNearestContainer(cook.pos) > maxDist)
                return new SpecialResult { reason = "impossible" };
            var r = s.dice.RollDice(1, 0, "plongeon");
            bool ok = r.total <= s.data.RollThreshold("plongeon_max");
            if (ok) s.RemoveFromBoard(student);
            return new SpecialResult { ok = true, roll = r, success = ok };
        }

        public static int RequiredAttackers(GameState s, Unit victim)
        {
            var req = s.data.rules.O("projection_eleves_requis");
            return req.ContainsKey(victim.KindKey) ? req.I(victim.KindKey) : 1 << 20;
        }

        public static string CannotProjectReason(GameState s, List<Unit> attackers, Unit victim)
        {
            if (attackers.Count == 0) return "pas_d_attaquants";
            int team = attackers[0].team;
            int cost = s.data.ApCost("projection");
            foreach (var a in attackers)
            {
                if (a.team != team || a.status != Status.Active || a.kind == Kind.Cart) return "attaquant_invalide";
                if (!Board.Adjacent(a.pos, victim.pos)) return "pas_au_contact";
                if (a.ap < cost) return "pas_assez_de_pa";
            }
            if (victim.team == team && victim.team != Unit.NoTeam) return "meme_camp";
            if (attackers.Count < RequiredAttackers(s, victim)) return "pas_assez_nombreux";
            if (s.DistanceToNearestContainer(victim.pos) > s.data.Rule("distance_max_bac")) return "trop_loin_du_bac";
            return "";
        }

        public static SpecialResult AttemptProjection(GameState s, List<Unit> attackers, Unit victim)
        {
            string reason = CannotProjectReason(s, attackers, victim);
            if (reason != "") return new SpecialResult { reason = reason };
            foreach (var a in attackers) a.ap -= s.data.ApCost("projection");
            var r = s.dice.RollDice(1, 0, "projection");
            bool ok = r.total <= s.data.RollThreshold("projection_max");
            if (ok) s.RemoveFromBoard(victim);
            return new SpecialResult { ok = true, roll = r, success = ok };
        }
    }
}
