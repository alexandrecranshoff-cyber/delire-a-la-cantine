// État complet d'une partie : plateau, pions, tour, dés. Portage de scripts/rules/game_state.gd.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Cantine
{
    public sealed class Outcome
    {
        public bool over; public int winner = -1; public string reason = "";
    }

    public sealed class GameState
    {
        public Board board; public GameData data; public DiceRoller dice;
        public List<Unit> units = new List<Unit>();
        public int turn = 1, currentTeam, teamCount = 2;
        /// Portes numérotées du niveau : "1".."6" -> cases. Sert à l'entrée des profs (1D6).
        public Dictionary<string, List<Cell>> doors = new Dictionary<string, List<Cell>>();
        public int teamTurnsDone, teachersSpawned;
        public bool cookAwake;
        /// Réglages de la partie qui remplacent ceux de regles_video.json (entiers, ou textes « difficulte », « service »).
        public Dictionary<string, object> options = new Dictionary<string, object>();
        public List<int> aiTeams = new List<int>();
        /// Points de chahut par bande : moral réellement enlevé aux élèves des autres bandes.
        public Dictionary<int, int> chahut = new Dictionary<int, int>();
        int nextId = 1;

        public GameState(Board b, GameData d, DiceRoller r) { board = b; data = d; dice = r; }

        public int NextUnitId { get => nextId; set => nextId = value; }

        public Unit AddUnit(Kind kind, string charKey, Cell pos, int team = Unit.NoTeam, string displayName = "")
        {
            var u = new Unit { id = nextId++, kind = kind, name = displayName != "" ? displayName : charKey, team = team, pos = pos };
            if (kind != Kind.Cart)
            {
                var c = data.Character(charKey);
                u.maxMoral = c.I("moral");
                u.moral = u.maxMoral;
                u.dexD6 = c.O("dexterite").I("d6");
                u.dexBonus = c.O("dexterite").I("bonus");
            }
            units.Add(u);
            return u;
        }

        public Unit AddStudent(string charKey, int team, Cell pos) => AddUnit(Kind.Student, charKey, pos, team);

        public Unit GetUnit(int id)
        {
            foreach (var u in units) if (u.id == id) return u;
            return null;
        }

        /// Pion qui occupe la case (l'élève capturé, placé sous le prof, ne compte pas).
        public Unit UnitAt(Cell c)
        {
            foreach (var u in units) if (u.IsOnBoard && u.status != Status.Captured && u.pos == c) return u;
            return null;
        }

        public bool IsOccupied(Cell c) => UnitAt(c) != null;
        public List<Unit> TeamUnits(int team) => units.Where(u => u.team == team && u.IsOnBoard).ToList();
        public bool TablesHaveAmmo() => turn <= Option("tours_munitions_tables");

        /// Cases où l'on prend des munitions : bacs (sauf vaisselle) et chariots.
        public bool IsAmmoContainerAt(Cell c)
        {
            if (board.TerrainAt(c) == Terrain.Tub) return true;
            var u = UnitAt(c);
            return u != null && u.kind == Kind.Cart;
        }

        /// Bacs et chariots dans lesquels on peut plonger quelqu'un.
        public List<Cell> ContainerCells()
        {
            var o = board.CellsOf(Terrain.Tub);
            o.AddRange(board.CellsOf(Terrain.DishTub));
            foreach (var u in units) if (u.kind == Kind.Cart && u.IsOnBoard) o.Add(u.pos);
            return o;
        }

        public int DistanceToNearestContainer(Cell c)
        {
            int best = 1 << 30;
            foreach (var k in ContainerCells()) best = Math.Min(best, Board.Distance(c, k));
            return best;
        }

        public bool AtAmmoSource(Unit u)
        {
            if (u.onTable) return TablesHaveAmmo();
            foreach (var n in Board.Neighbors8(u.pos))
            {
                if (TablesHaveAmmo() && board.IsTable(n)) return true;
                if (IsAmmoContainerAt(n)) return true;
            }
            return false;
        }

        public bool IsNearTap(Unit u) => Board.Neighbors8(u.pos).Any(n => board.IsTap(n));

        public void RefreshLoaded(Unit u) { if (AtAmmoSource(u)) u.loaded = true; }

        /// Début du tour d'une bande : PA rendus, compteur de tours sur table.
        public void StartTeamTurn(int team)
        {
            currentTeam = team;
            foreach (var u in units)
            {
                if (u.team != team || !u.IsOnBoard) continue;
                u.ap = MaxAp(u);
                u.hasShot = false;
                if (u.onTable) u.turnsOnTable++;
                RefreshLoaded(u);
            }
        }

        /// 12 PA pour un élève (plus ses PA gagnés en campagne), 7 pour un neutre rallié.
        public int MaxAp(Unit u) => u.kind == Kind.Student ? data.ApPerTurn() + u.apBonus : data.Rule("pa_neutre_rallie");

        public bool MustLeaveTable(Unit u) => u.onTable && u.turnsOnTable >= data.Rule("tours_max_sur_table");

        public void ScoreHit(int shooterTeam, Unit victim, int moralLost)
        {
            if (shooterTeam == Unit.NoTeam || victim.kind != Kind.Student || victim.rallied || victim.team == shooterTeam) return;
            chahut[shooterTeam] = (chahut.TryGetValue(shooterTeam, out var v) ? v : 0) + moralLost;
        }

        public bool ApplyDamage(Unit u, int amount)
        {
            u.moral = Math.Max(0, u.moral - amount);
            if (u.moral > 0) return false;
            u.status = Status.Saturated;
            ReleaseCaptives(u);
            return true;
        }

        public void ReleaseCaptives(Unit captor)
        {
            foreach (var cid in captor.captiveIds)
            {
                var v = GetUnit(cid);
                if (v == null) continue;
                v.status = Status.Active;
                v.captorId = -1;
                v.pos = FreeCellNear(captor.pos);
            }
            captor.captiveIds.Clear();
        }

        public Cell FreeCellNear(Cell c)
        {
            foreach (var n in Board.Neighbors8(c)) if (board.IsGround(n) && !IsOccupied(n)) return n;
            return c;
        }

        public void RemoveFromBoard(Unit u) { u.status = Status.Out; ReleaseCaptives(u); }

        /// Sortie par une porte : un prof emmène ses prisonniers avec lui.
        public void ExitBoard(Unit u)
        {
            foreach (var cid in u.captiveIds)
            {
                var v = GetUnit(cid);
                if (v != null) { v.status = Status.Out; v.captorId = -1; }
            }
            u.captiveIds.Clear();
            u.status = Status.Out;
        }

        public int Option(string key) => options.TryGetValue(key, out var v) ? Json.ToInt(v) : data.Rule(key);
        public int MaxTurns() => Option("tours_max");

        /// Élèves d'une bande encore dans la cantine (actifs ou tenus par un prof), neutres ralliés exclus.
        public List<Unit> StudentsLeft(int team) =>
            units.Where(u => u.kind == Kind.Student && u.team == team && !u.rallied && (u.status == Status.Active || u.status == Status.Captured)).ToList();

        public int TeamMoral(int team) => StudentsLeft(team).Sum(u => u.moral);

        public Outcome GetOutcome()
        {
            var alive = TeamsAlive();
            if (alive.Count == 0) return new Outcome { over = true, winner = -1, reason = "personne" };
            if (alive.Count == 1) return new Outcome { over = true, winner = alive[0], reason = "dernier" };
            if (turn > MaxTurns())
            {
                int best = -1; var bestKey = new[] { -1, -1, -1 }; bool tie = false;
                foreach (var t in alive)
                {
                    var key = new[] { chahut.TryGetValue(t, out var c) ? c : 0, TeamMoral(t), StudentsLeft(t).Count };
                    int cmp = Compare(key, bestKey);
                    if (cmp > 0) { bestKey = key; best = t; tie = false; }
                    else if (cmp == 0) tie = true;
                }
                return new Outcome { over = true, winner = tie ? -1 : best, reason = "sonnerie" };
            }
            return new Outcome();
        }

        static int Compare(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
            return 0;
        }

        /// Bandes qui ont encore un élève « à elles » sur le terrain (neutres ralliés exclus).
        public List<int> TeamsAlive()
        {
            var o = new List<int>();
            foreach (var u in units)
            {
                if (u.kind != Kind.Student || u.rallied || u.team == Unit.NoTeam) continue;
                if ((u.status == Status.Active || u.status == Status.Captured) && !o.Contains(u.team)) o.Add(u.team);
            }
            return o;
        }

        public int Winner() { var a = TeamsAlive(); return a.Count == 1 ? a[0] : -1; }
    }
}
