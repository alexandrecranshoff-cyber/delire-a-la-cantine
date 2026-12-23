// Événements, actions d'un pion contrôlé, enchaînement des tours, mise en place, pions automatiques.
// Portage de game_actions.gd, turn_flow.gd, game_setup.gd et ai/auto_pawns.gd.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Cantine
{
    /// Événement à afficher. Seuls les champs utiles à son type sont remplis (null : absent).
    public sealed class Ev
    {
        public string type;
        public int? id, team, turn, cartId, victimId, by;
        public Cell? from, to, cell, targetCell, victimCell;
        public List<Cell> path;
        public List<int> ids, captives;
        public bool? parallel, forced, success;
        public string door, reason;
        public Roll roll;
        public ShotReport report;
    }

    /// Actions d'un pion contrôlé (joueur ou IA) : la règle appliquée, et les événements à afficher.
    public static class GameActions
    {
        public static List<Ev> Move(GameState s, Unit u, Cell dest)
        {
            var from = u.pos;
            var path = Movement.Move(s, u, dest);
            if (path.Count == 0) return new List<Ev>();
            var ev = new List<Ev> { new Ev { type = "move", id = u.id, from = from, path = path } };
            CheckKitchen(s, u, ev);
            return ev;
        }

        public static List<Ev> Shoot(GameState s, Unit shooter, Unit target, bool watering = false)
        {
            var from = shooter.pos;
            var targetCell = target.pos;
            var rep = Combat.ResolveShot(s, shooter, target, watering);
            if (!rep.ok) return new List<Ev>();
            var victim = rep.victimId >= 0 ? s.GetUnit(rep.victimId) : null;
            return new List<Ev> { new Ev { type = "shot", report = rep, id = shooter.id, from = from, targetCell = targetCell,
                victimCell = victim != null ? victim.pos : (rep.landingCell ?? targetCell) } };
        }

        public static List<Ev> Climb(GameState s, Unit u, Cell c)
        {
            var from = u.pos;
            if (!Movement.Climb(s, u, c)) return new List<Ev>();
            return new List<Ev> { new Ev { type = "climb", id = u.id, from = from, to = c } };
        }

        public static List<Ev> Descend(GameState s, Unit u, Cell c)
        {
            var from = u.pos;
            if (!Movement.Descend(s, u, c)) return new List<Ev>();
            var ev = new List<Ev> { new Ev { type = "descend", id = u.id, from = from, to = c } };
            CheckKitchen(s, u, ev);
            return ev;
        }

        public static List<Ev> PushCart(GameState s, Unit pusher, Unit cart, Cell dest)
        {
            var from = cart.pos;
            var path = Movement.PathTo(s, cart, dest);
            if (!Movement.PushCart(s, pusher, cart, dest)) return new List<Ev>();
            return new List<Ev> { new Ev { type = "push", id = pusher.id, cartId = cart.id, from = from, path = path } };
        }

        public static List<Unit> ProjectionTeam(GameState s, int team, Unit victim)
        {
            int cost = s.data.ApCost("projection");
            return s.units.Where(u => u.team == team && u.IsControllable && u.kind != Kind.Cart && u.ap >= cost && Board.Adjacent(u.pos, victim.pos)).ToList();
        }

        public static List<Ev> Project(GameState s, int team, Unit victim)
        {
            var attackers = ProjectionTeam(s, team, victim);
            var cell = victim.pos;
            var r = SpecialActions.AttemptProjection(s, attackers, victim);
            if (!r.ok) return new List<Ev>();
            return new List<Ev> { new Ev { type = "project", ids = attackers.Select(a => a.id).ToList(), victimId = victim.id, cell = cell, roll = r.roll, success = r.success } };
        }

        /// Un élève qui franchit le seuil de la cuisine réveille le cuisinier (livret).
        static void CheckKitchen(GameState s, Unit u, List<Ev> ev)
        {
            if (s.cookAwake || u.team == Unit.NoTeam || !s.board.IsKitchen(u.pos)) return;
            foreach (var c in s.units)
                if (c.kind == Kind.Cook && c.status == Status.Active)
                {
                    s.cookAwake = true;
                    ev.Add(new Ev { type = "cook_wakes", id = c.id, by = u.id });
                    return;
                }
        }
    }

    /// Enchaînement des tours : bande active, puis pions automatiques, puis bande suivante.
    public static class TurnFlow
    {
        public static void StartGame(GameState s)
        {
            s.turn = 1;
            s.StartTeamTurn(FirstPlayingTeam(s, 0));
        }

        public static List<Ev> EndTeamTurn(GameState s)
        {
            s.teamTurnsDone++;
            int next = s.currentTeam;
            for (int i = 0; i < s.teamCount; i++) { next = (next + 1) % s.teamCount; if (s.StudentsLeft(next).Count > 0) break; }
            // Adaptation vidéo : profs et cuisinier n'agissent qu'en fin de manche (livret : après chaque joueur).
            bool adults = next <= s.currentTeam || (s.data.rules.ContainsKey("adultes_par_manche") ? s.data.Rule("adultes_par_manche") : 0) == 0;
            var events = AutoPawns.Run(s, adults);
            if (s.GetOutcome().over) return events;
            if (s.StudentsLeft(next).Count == 0)
                for (int i = 0; i < s.teamCount; i++) { next = (next + 1) % s.teamCount; if (s.StudentsLeft(next).Count > 0) break; }
            if (next <= s.currentTeam) s.turn++;
            if (s.GetOutcome().over) return events;
            s.StartTeamTurn(next);
            events.Add(new Ev { type = "turn", team = next, turn = s.turn });
            return events;
        }

        static int FirstPlayingTeam(GameState s, int from)
        {
            for (int i = 0; i < s.teamCount; i++) { int t = (from + i) % s.teamCount; if (s.StudentsLeft(t).Count > 0) return t; }
            return from;
        }
    }

    /// Prépare une partie : niveau, nombre de bandes, bandes de l'ordinateur, difficulté.
    public static class GameSetup
    {
        public static JObj Difficulties() => GameData.ReadJson("difficulte.json");

        public static int RoundHalfAway(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

        public static GameState NewGame(Level level, GameData data, long seed, int players, IEnumerable<int> aiTeams = null, string difficulty = "")
        {
            data.ApplyMenu(level.Menu());
            var s = level.BuildState(data, new DiceRoller(seed), players);
            foreach (var kv in level.Options()) s.options[kv.Key] = Json.ToInt(kv.Value);
            if (aiTeams != null) foreach (var t in aiTeams) s.aiTeams.Add(t);
            if (difficulty != "")
            {
                var d = Difficulties().O(difficulty);
                s.options["prof_periode"] = d.I("prof_periode");
                s.options["difficulte"] = difficulty;
                foreach (var u in s.units)
                {
                    if (u.kind != Kind.Student) continue;
                    int pct = s.aiTeams.Contains(u.team) ? d.I("moral_ia_pct") : d.I("moral_joueur_pct");
                    u.maxMoral = RoundHalfAway(u.maxMoral * pct / 100.0);
                    u.moral = u.maxMoral;
                }
            }
            TurnFlow.StartGame(s);
            return s;
        }
    }

    /// Pions automatiques du livret, joués à la fin du tour de chaque bande.
    public static class AutoPawns
    {
        public static List<Ev> Run(GameState s, bool adults = true)
        {
            var ev = new List<Ev>();
            LeaveTables(s, ev);
            NeutralsLeave(s, ev);
            Runaways(s, ev);
            Berserks(s, ev);
            if (adults) Teachers(s, ev);
            SpawnTeacher(s, ev);
            if (adults) Cook(s, ev);
            return ev;
        }

        public static int Speed(GameState s, Unit u) => s.data.movement.I(u.KindKey);
        static Dictionary<Cell, int> DoorField(GameState s) => Pathing.Field(s.board, s.board.Doors());

        static void LeaveTables(GameState s, List<Ev> ev)
        {
            foreach (var u in s.units)
            {
                if (!(u.IsOnBoard && u.onTable && (s.MustLeaveTable(u) || u.status != Status.Active))) continue;
                var from = u.pos;
                var spot = FreeGroundNear(s, u.pos);
                if (spot == u.pos) continue;
                u.pos = spot; u.onTable = false; u.turnsOnTable = 0;
                ev.Add(new Ev { type = "descend", id = u.id, from = from, to = spot, forced = true });
            }
        }

        static Cell FreeGroundNear(GameState s, Cell c)
        {
            for (int r = 1; r < 4; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        var n = c + new Cell(dx, dy);
                        if (s.board.IsGround(n) && !s.IsOccupied(n)) return n;
                    }
            return c;
        }

        static void NeutralsLeave(GameState s, List<Ev> ev)
        {
            if (s.TablesHaveAmmo()) return;
            var ids = new List<int>();
            foreach (var u in s.units)
                if (u.kind == Kind.Neutral && u.status == Status.Active && !u.rallied && u.IsOnBoard) { u.status = Status.Fleeing; ids.Add(u.id); }
            if (ids.Count > 0) ev.Add(new Ev { type = "neutrals_leave", ids = ids });
        }

        static void Runaways(GameState s, List<Ev> ev)
        {
            var moves = new List<Ev>();
            var runners = s.units.Where(u => u.IsOnBoard && u.kind != Kind.Cart && (u.status == Status.Saturated || u.status == Status.Fleeing)).ToList();
            if (runners.Count == 0) return;
            var field = DoorField(s);
            GodotSort.Sort(runners, (a, b) => Pathing.Get(field, a.pos) < Pathing.Get(field, b.pos));
            foreach (var u in runners)
            {
                var from = u.pos;
                var path = Pathing.Advance(s, u, field, Speed(s, u), true);
                if (path.Count > 0) moves.Add(new Ev { type = "move", id = u.id, from = from, path = path, parallel = true });
                if (s.board.IsDoor(u.pos))
                {
                    s.ExitBoard(u);
                    moves.Add(new Ev { type = "exit", id = u.id, cell = u.pos, captives = new List<int>(), reason = "fuite" });
                }
            }
            ev.AddRange(moves);
        }

        static void Berserks(GameState s, List<Ev> ev)
        {
            foreach (var u in s.units.ToList())
            {
                if (u.status != Status.Berserk || !u.IsOnBoard) continue;
                var target = NearestTarget(s, u);
                if (target == null) continue;
                u.loaded = true; u.hasShot = false; u.ap = s.data.ApCost("tir");
                ev.AddRange(GameActions.Shoot(s, u, target));
                if (u.status == Status.Berserk && target.IsOnBoard && Board.Distance(u.pos, target.pos) > 3)
                {
                    var from = u.pos;
                    var path = Pathing.Advance(s, u, Pathing.Field(s.board, Pathing.GroundAround(s.board, target.pos)), Speed(s, u));
                    if (path.Count > 0) ev.Add(new Ev { type = "move", id = u.id, from = from, path = path });
                }
            }
        }

        static Unit NearestTarget(GameState s, Unit shooter)
        {
            Unit best = null; int bestD = Pathing.Far;
            foreach (var t in s.units)
            {
                if (t == shooter || t.kind == Kind.Cart || !t.IsOnBoard || t.status == Status.Captured) continue;
                int d = Board.Distance(shooter.pos, t.pos);
                if (d < bestD && !Trajectory.BlockedByWall(s.board, shooter.pos, t.pos)) { best = t; bestD = d; }
            }
            return best;
        }

        /// Élèves qu'un prof peut attraper : actifs et non neutres (les neutres ralliés comptent).
        static List<Unit> Catchable(GameState s) => s.units.Where(u => u.team != Unit.NoTeam && u.status == Status.Active && u.IsPerson).ToList();

        static void Teachers(GameState s, List<Ev> ev)
        {
            Dictionary<Cell, int> doorField = null;
            foreach (var t in s.units.ToList())
            {
                if (t.kind != Kind.Teacher || t.status != Status.Active) continue;
                if (t.captiveIds.Count > 0)
                {
                    // Il emmène sa victime à vitesse maximale vers la sortie la plus proche.
                    if (doorField == null || doorField.Count == 0) doorField = DoorField(s);
                    var from = t.pos;
                    var path = Pathing.Advance(s, t, doorField, Speed(s, t), true);
                    DragCaptives(s, t);
                    if (path.Count > 0) ev.Add(new Ev { type = "move", id = t.id, from = from, path = path, captives = t.captiveIds.ToList() });
                    if (s.board.IsDoor(t.pos))
                    {
                        var captives = t.captiveIds.ToList();
                        s.ExitBoard(t);
                        ev.Add(new Ev { type = "exit", id = t.id, cell = t.pos, captives = captives, reason = "prof" });
                    }
                    continue;
                }
                var prey = NearestPrey(s, t);
                if (prey == null) continue;
                if (!Board.Adjacent(t.pos, prey.pos))
                {
                    var from = t.pos;
                    var path = Pathing.Advance(s, t, Pathing.Field(s.board, Pathing.GroundAround(s.board, prey.pos)), Speed(s, t));
                    if (path.Count > 0) ev.Add(new Ev { type = "move", id = t.id, from = from, path = path });
                }
                var grab = AdjacentPrey(s, t, prey);
                if (grab != null)
                {
                    var cell = grab.pos;
                    var r = SpecialActions.AttemptCapture(s, t, grab);
                    if (r.ok) ev.Add(new Ev { type = "capture", id = t.id, victimId = grab.id, cell = cell, roll = r.roll, success = r.success });
                }
            }
        }

        /// Cases où un élève peut être saisi à la prochaine action des adultes (cases rouges).
        /// `team` >= 0 : seuls les adultes que cette bande voit comptent (brouillard).
        public static HashSet<Cell> ThreatCells(GameState s, int team = -1)
        {
            var o = new HashSet<Cell>();
            foreach (var t in s.units)
            {
                if (t.status != Status.Active || !t.IsOnBoard) continue;
                bool cook = t.kind == Kind.Cook;
                if (!(cook && s.cookAwake) && !(t.kind == Kind.Teacher && t.captiveIds.Count == 0)) continue;
                if (team >= 0 && !Visibility.UnitVisible(s, team, t)) continue;
                var field = Pathing.Field(s.board, new[] { t.pos }, cook);
                int speed = Speed(s, t);
                foreach (var kv in field)
                {
                    if (kv.Value > speed) continue;
                    foreach (var n in Board.Neighbors8(kv.Key))
                        if (s.board.IsGround(n) && (!cook || s.board.IsKitchen(n))) o.Add(n);
                }
            }
            return o;
        }

        static void DragCaptives(GameState s, Unit teacher)
        {
            foreach (var cid in teacher.captiveIds) { var v = s.GetUnit(cid); if (v != null) v.pos = teacher.pos; }
        }

        static Unit NearestPrey(GameState s, Unit teacher)
        {
            var field = Pathing.Field(s.board, new[] { teacher.pos });
            Unit best = null; int bestD = Pathing.Far;
            foreach (var u in Catchable(s))
            {
                int d = Pathing.Far;
                foreach (var n in Pathing.GroundAround(s.board, u.pos)) d = Math.Min(d, Pathing.Get(field, n));
                if (u.pos == teacher.pos) d = 0;
                if (d < bestD) { bestD = d; best = u; }
            }
            return best;
        }

        static Unit AdjacentPrey(GameState s, Unit teacher, Unit preferred)
        {
            if (preferred.status == Status.Active && Board.Adjacent(teacher.pos, preferred.pos)) return preferred;
            foreach (var u in Catchable(s)) if (Board.Adjacent(teacher.pos, u.pos)) return u;
            return null;
        }

        /// Un prof entre par une porte tirée au dé (1D6), tous les `prof_periode` tours de bande.
        static void SpawnTeacher(GameState s, List<Ev> ev)
        {
            if (s.doors.Count == 0 || s.teachersSpawned >= s.data.staffing.I("profs")) return;
            if (s.teamTurnsDone % Math.Max(1, s.Option("prof_periode")) != 0) return;
            var roll = s.dice.RollDice(1, 0, "porte_prof");
            string key = roll.total.ToString();
            if (!s.doors.TryGetValue(key, out var cells)) return;
            foreach (var c in cells)
            {
                if (s.IsOccupied(c)) continue;
                s.teachersSpawned++;
                var t = s.AddUnit(Kind.Teacher, "prof", c, Unit.NoTeam, "Prof");
                ev.Add(new Ev { type = "spawn", id = t.id, cell = c, door = key, roll = roll });
                return;
            }
        }

        static void Cook(GameState s, List<Ev> ev)
        {
            Unit cook = null;
            foreach (var u in s.units) if (u.kind == Kind.Cook && u.status == Status.Active) cook = u;
            if (cook == null) return;
            var inKitchen = new List<Unit>(); var all = new List<Unit>();
            foreach (var u in s.units)
            {
                if (u.team != Unit.NoTeam && u.status == Status.Active && u.IsPerson)
                {
                    all.Add(u);
                    if (s.board.IsKitchen(u.pos)) inKitchen.Add(u);
                }
            }
            if (!s.cookAwake)
            {
                if (inKitchen.Count == 0) return;
                s.cookAwake = true;
                ev.Add(new Ev { type = "cook_wakes", id = cook.id, by = inKitchen[0].id });
            }
            Unit target = null;
            if (inKitchen.Count > 0)
            {
                var field = Pathing.Field(s.board, new[] { cook.pos }, true);
                int bestD = Pathing.Far;
                foreach (var u in inKitchen)
                {
                    int d = Pathing.Far;
                    foreach (var n in Pathing.GroundAround(s.board, u.pos)) d = Math.Min(d, Pathing.Get(field, n));
                    if (d < bestD) { bestD = d; target = u; }
                }
                if (target != null && !Board.Adjacent(cook.pos, target.pos))
                {
                    var from = cook.pos;
                    var goal = Pathing.Field(s.board, Pathing.GroundAround(s.board, target.pos), true);
                    var path = Pathing.Advance(s, cook, goal, Speed(s, cook), false, true);
                    if (path.Count > 0) ev.Add(new Ev { type = "move", id = cook.id, from = from, path = path });
                }
                if (target != null && Board.Adjacent(cook.pos, target.pos))
                {
                    var cell = target.pos;
                    var r = SpecialActions.AttemptPlunge(s, cook, target);
                    if (r.ok)
                    {
                        ev.Add(new Ev { type = "plunge", id = cook.id, victimId = target.id, cell = cell, roll = r.roll, success = r.success });
                        return;
                    }
                }
            }
            // Sinon il tire comme un élève, s'il a des projectiles sous la main.
            s.RefreshLoaded(cook);
            if (!cook.loaded) return;
            var prey = target;
            if (prey == null || Trajectory.BlockedByWall(s.board, cook.pos, prey.pos))
            {
                prey = null;
                int best = Pathing.Far;
                foreach (var u in all)
                {
                    int d = Board.Distance(cook.pos, u.pos);
                    if (d < best && !Trajectory.BlockedByWall(s.board, cook.pos, u.pos)) { best = d; prey = u; }
                }
            }
            if (prey == null) return;
            cook.hasShot = false;
            cook.ap = s.data.ApCost("tir");
            ev.AddRange(GameActions.Shoot(s, cook, prey));
        }
    }
}
