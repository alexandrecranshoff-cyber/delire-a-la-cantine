// Adversaire joué par l'ordinateur. Portage de ai/opponent.gd : mêmes actions qu'un joueur, une à la fois,
// et un hasard de décision séparé des dés (il ne change pas les jets, seulement les choix).
using System;
using System.Collections.Generic;
using System.Linq;

namespace Cantine
{
    public sealed class Opponent
    {
        public readonly int team;
        readonly JObj profile;
        readonly GodotRng rng;
        Odds odds;
        readonly HashSet<int> done = new HashSet<int>();
        Dictionary<Cell, int> ammoField = new Dictionary<Cell, int>();
        int turnKey = -1;

        public Opponent(int team, JObj profile, long seed = 0)
        {
            this.team = team;
            this.profile = profile;
            rng = new GodotRng(unchecked((ulong)seed));
        }

        double W(string key) => profile.TryGetValue(key, out var v) ? Json.ToDouble(v) : 0.0;

        /// Joue une action de la bande. Renvoie ses événements ; liste vide quand la bande a fini.
        public List<Ev> PlayNext(GameState s)
        {
            if (odds == null) odds = new Odds(s.data);
            int key = s.teamTurnsDone;
            if (key != turnKey) { turnKey = key; done.Clear(); }
            ammoField = BuildAmmoField(s);
            for (int guard = 0; guard < 64; guard++)
            {
                var unit = NextUnit(s);
                if (unit == null) return new List<Ev>();
                var ev = Act(s, unit);
                if (ev.Count > 0) return ev;
            }
            return new List<Ev>();
        }

        Unit NextUnit(GameState s)
        {
            Unit best = null;
            foreach (var u in s.units)
            {
                if (u.team != team || !u.IsControllable || u.kind == Kind.Cart || done.Contains(u.id)) continue;
                // Ceux qui peuvent encore tirer d'abord.
                if (best == null || (!u.hasShot && best.hasShot)) best = u;
            }
            return best;
        }

        List<Ev> Act(GameState s, Unit u)
        {
            if (u.onTable)
            {
                done.Add(u.id);
                if (u.ap == s.MaxAp(u))
                    foreach (var n in Board.Neighbors8(u.pos))
                        if (Movement.CanDescend(s, u, n)) return GameActions.Descend(s, u, n);
                return new List<Ev>();
            }
            if (rng.Randf() < W("distraction") && !u.hasShot)
            {
                // L'étourdi oublie de viser : il traîne un peu et laisse passer son tour.
                done.Add(u.id);
                return Wander(s, u);
            }
            int shotCost = s.data.ApCost("tir");
            if (!u.hasShot && u.ap >= shotCost && (u.dexD6 > 0 || u.dexBonus > 0))
            {
                var plan = BestShot(s, u, u.ap - shotCost);
                if (plan.HasValue)
                {
                    if (plan.Value.cell != u.pos) return GameActions.Move(s, u, plan.Value.cell);
                    var ev = GameActions.Shoot(s, u, plan.Value.target);
                    if (ev.Count > 0) return ev;
                }
            }
            // Sans munition mais au contact d'un robinet : on arrose.
            if (!u.hasShot && u.ap >= s.data.ApCost("arrosage") && s.IsNearTap(u))
            {
                var wet = WaterTarget(s, u);
                if (wet != null)
                {
                    var ev = GameActions.Shoot(s, u, wet, true);
                    if (ev.Count > 0) return ev;
                }
            }
            done.Add(u.id);
            return Reposition(s, u);
        }

        Unit WaterTarget(GameState s, Unit u)
        {
            Unit best = null; double bestScore = 0.0;
            foreach (var (unit, weight) in Targets(s))
            {
                if (Combat.CannotShootReason(s, u, unit, true) != "") continue;
                double score = weight / (double)Math.Max(1, Board.Distance(u.pos, unit.pos));
                if (score > bestScore) { bestScore = score; best = unit; }
            }
            return best;
        }

        (Cell cell, Unit target)? BestShot(GameState s, Unit u, int budget)
        {
            var reach = Movement.Reachable(s, u, budget);
            var targets = Targets(s);
            (Cell, Unit)? best = null;
            double bestScore = W("tir_minimum");
            foreach (var kv in reach)
            {
                var cell = kv.Key;
                if (!(u.loaded || SourceAt(cell))) continue;
                double cellBonus = PositionValue(s, u, cell, true) * 0.25 - (double)kv.Value * 0.05;
                foreach (var (unit, weight) in targets)
                {
                    if (cell == unit.pos) continue;
                    int d = Board.Distance(cell, unit.pos);
                    if (d > 14 || Trajectory.BlockedByWall(s.board, cell, unit.pos)) continue;
                    double ev = odds.ExpectedDamage(u.dexD6, u.dexBonus, d);
                    double score = ev * weight;
                    if (ev * 1.5 >= (double)unit.moral) score += 4.0 * weight * W("concentration");
                    score += cellBonus + rng.Randf() * W("bruit");
                    if (score > bestScore) { bestScore = score; best = (cell, unit); }
                }
            }
            return best;
        }

        List<(Unit unit, double weight)> Targets(GameState s)
        {
            var o = new List<(Unit, double)>();
            var mine = s.TeamUnits(team);
            foreach (var t in s.units)
            {
                if (!t.IsOnBoard || t.kind == Kind.Cart || t.team == team || t.status == Status.Captured) continue;
                double weight = 0.0;
                switch (t.kind)
                {
                    case Kind.Student:
                        if (t.status == Status.Active)
                            weight = 1.0 + W("concentration") * (1.0 - (double)t.moral / Math.Max(1.0, (double)t.maxMoral)) * 0.6;
                        break;
                    case Kind.Neutral:
                        if (t.status == Status.Berserk) weight = 0.5;
                        else if (t.rallied && t.status == Status.Active) weight = 0.7;
                        else if (t.status == Status.Active) weight = W("poids_neutre");
                        break;
                    case Kind.Teacher:
                        if (t.status == Status.Active)
                        {
                            bool holdsMine = false;
                            foreach (var cid in t.captiveIds) { var v = s.GetUnit(cid); holdsMine = holdsMine || (v != null && v.team == team); }
                            if (holdsMine) weight = 2.5 * W("poids_prof");
                            else if (t.captiveIds.Count == 0)
                            {
                                int near = Pathing.Far;
                                foreach (var m in mine) near = Math.Min(near, Board.Distance(m.pos, t.pos));
                                weight = W("poids_prof") * (near <= 6 ? 1.2 : 0.3);
                            }
                        }
                        break;
                    case Kind.Cook:
                        if (t.status == Status.Active && s.cookAwake) weight = 0.4 * W("prudence_cuisine");
                        break;
                }
                if (weight > 0.0) o.Add((t, weight));
            }
            return o;
        }

        bool SourceAt(Cell c) => Pathing.Get(ammoField, c, 1) == 0;

        Dictionary<Cell, int> BuildAmmoField(GameState s)
        {
            var sources = new List<Cell>();
            int tablesTurns = s.data.Rule("tours_munitions_tables");
            // Les tables se vident à la fin du tour 4 : inutile d'y retourner au dernier moment.
            bool tablesOk = s.turn < tablesTurns || (s.turn == tablesTurns && W("poids_munitions") < 1.0);
            if (s.TablesHaveAmmo() && tablesOk)
                foreach (var c in s.board.CellsOf(Terrain.Table)) sources.AddRange(Pathing.GroundAround(s.board, c));
            foreach (var c in s.board.CellsOf(Terrain.Tub)) sources.AddRange(Pathing.GroundAround(s.board, c));
            foreach (var u in s.units) if (u.kind == Kind.Cart && u.IsOnBoard) sources.AddRange(Pathing.GroundAround(s.board, u.pos));
            return Pathing.Field(s.board, sources);
        }

        /// Intérêt d'une case pour y finir (ou y tirer) : munitions, profs, cuisinier.
        double PositionValue(GameState s, Unit u, Cell cell, bool shooting)
        {
            double value = 0.0;
            int ammoD = Pathing.Get(ammoField, cell, 40);
            if (ammoD == 0) value += 3.0 * W("poids_munitions");
            else if (!shooting) value -= (double)ammoD * 0.5 * W("poids_munitions") * (!u.loaded || u.hasShot ? 1.0 : 0.4);
            foreach (var t in s.units)
            {
                if (!t.IsOnBoard || t.status != Status.Active) continue;
                if (t.kind == Kind.Teacher && t.captiveIds.Count == 0)
                {
                    int d = Board.Distance(cell, t.pos);
                    if (d <= 6) value -= (double)(7 - d) * 1.5 * W("poids_prof");
                }
                else if (t.kind == Kind.Cook)
                {
                    int d = Board.Distance(cell, t.pos);
                    if (s.cookAwake && d <= 5 && s.board.IsKitchen(cell)) value -= (double)(6 - d) * 1.2 * W("prudence_cuisine");
                    else if (!s.cookAwake && s.board.IsKitchen(cell) && s.TablesHaveAmmo()) value -= 4.0 * W("prudence_cuisine");
                }
            }
            return value;
        }

        List<Ev> Reposition(GameState s, Unit u)
        {
            if (u.ap <= 0) return new List<Ev>();
            var reach = Movement.Reachable(s, u);
            var best = u.pos;
            double bestScore = PositionValue(s, u, u.pos, false) + Approach(s, u, u.pos);
            foreach (var kv in reach)
            {
                if (kv.Key == u.pos) continue;
                double score = PositionValue(s, u, kv.Key, false) + Approach(s, u, kv.Key) - (double)kv.Value * 0.03 + rng.Randf() * W("bruit") * 0.3;
                if (score > bestScore + 0.2) { bestScore = score; best = kv.Key; }
            }
            if (best == u.pos) return new List<Ev>();
            return GameActions.Move(s, u, best);
        }

        double Approach(GameState s, Unit u, Cell cell)
        {
            int near = Pathing.Far;
            foreach (var t in s.units)
                if (t.kind == Kind.Student && t.team != team && t.team != Unit.NoTeam && t.status == Status.Active)
                    near = Math.Min(near, Board.Distance(cell, t.pos));
            if (near == Pathing.Far) return 0.0;
            return -Math.Abs((double)near - 6.0) * 0.25;
        }

        List<Ev> Wander(GameState s, Unit u)
        {
            var reach = Movement.Reachable(s, u, Math.Min(u.ap, 4));
            var cells = reach.Keys.ToList();
            if (cells.Count <= 1) return new List<Ev>();
            var dest = cells[rng.RandiRange(0, cells.Count - 1)];
            if (dest == u.pos) return new List<Ev>();
            return GameActions.Move(s, u, dest);
        }
    }
}
