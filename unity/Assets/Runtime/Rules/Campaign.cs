// Année scolaire (campagne solo) et sauvegarde d'une partie. Portage de campaign.gd et save_game.gd.
// La progression est un objet JSON, écrit tel quel par l'interface (même format que la version Godot).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Cantine
{
    public sealed class Campaign
    {
        public const int Version = 1;
        public static readonly string[] Upgrades = { "moral", "adresse", "pa" };
        public JObj data;
        /// {"version", "difficulte", "service", "gagnes", "termine", "eleves": nom -> {...}, "historique": [...]}
        public JObj progress;

        public static JObj LoadData() => GameData.ReadJson("campagne.json");

        public static Campaign NewYear(string difficulty, IEnumerable<string> names)
        {
            var c = new Campaign { data = LoadData() };
            var students = new JObj();
            foreach (var n in names)
                students[n] = new JObj { ["xp"] = 0, ["moral"] = 0, ["adresse"] = 0, ["pa"] = 0, ["colle"] = false, ["touches"] = 0, ["satures"] = 0, ["services"] = 0 };
            c.progress = new JObj { ["version"] = Version, ["difficulte"] = difficulty, ["service"] = 0, ["gagnes"] = new List<object>(), ["termine"] = false,
                ["eleves"] = students, ["historique"] = new List<object>() };
            return c;
        }

        public static Campaign FromProgress(JObj p)
        {
            if (p == null || !p.ContainsKey("version") || Json.ToInt(p["version"]) != Version || !p.ContainsKey("eleves")) return null;
            return new Campaign { data = LoadData(), progress = p };
        }

        public List<object> Services() => data.A("services");
        public static bool IsPlayable(JObj service) => (service.Get("niveau", "") as string ?? "") != "";
        public int ServiceIndex() => progress.I("service");
        public JObj CurrentService() => (JObj)Services()[Math.Min(ServiceIndex(), Services().Count - 1)];
        public JObj ServiceById(string id) => Services().Cast<JObj>().FirstOrDefault(s => s.S("id") == id) ?? new JObj();
        public static string LevelPath(JObj service) => $"niveaux/{service.S("niveau")}.json";
        public string Difficulty() => progress.S("difficulte");
        public bool IsWon(string id) => progress.A("gagnes").Any(g => (string)g == id);
        public JObj Student(string name) => progress.O("eleves").O(name);

        public int UpgradeCost(string kind) => data.O("ameliorations").O(kind).I("cout");
        public int UpgradeMax(string kind) => data.O("ameliorations").O(kind).I("max");
        public bool CanUpgrade(string name, string kind) { var e = Student(name); return e.I(kind) < UpgradeMax(kind) && e.I("xp") >= UpgradeCost(kind); }

        public bool Upgrade(string name, string kind)
        {
            if (!CanUpgrade(name, kind)) return false;
            var e = Student(name);
            e["xp"] = e.I("xp") - UpgradeCost(kind);
            e[kind] = e.I(kind) + 1;
            return true;
        }

        /// Fiche de l'élève après ses améliorations.
        public (int moral, int dexD6, int dexBonus, int apBonus) Sheet(string name, JObj b)
        {
            var e = Student(name);
            var up = data.O("ameliorations");
            int d6 = b.O("dexterite").I("d6"), bonus = b.O("dexterite").I("bonus"), adresse = e.I("adresse");
            if (adresse >= 1) bonus += 1;
            if (adresse >= 2) d6 += 1;
            return (b.I("moral") + e.I("moral") * up.O("moral").I("gain"), d6, bonus, e.I("pa") * up.O("pa").I("gain"));
        }

        /// Applique le service à une partie fraîchement créée : fiches améliorées et élèves collés de la bande, pression du mois.
        public void PrepareState(GameState s, int team, JObj service)
        {
            int collePct = data.O("colle").I("moral_pct");
            var pressure = service.ObjOrEmpty("pression");
            int iaPct = pressure.ContainsKey("moral_ia_pct") ? pressure.I("moral_ia_pct") : 0;
            var diffs = GameSetup.Difficulties();
            string diffKey = s.options.TryGetValue("difficulte", out var dk) ? (string)dk : Difficulty();
            int playerPct = diffs.ContainsKey(diffKey) ? diffs.O(diffKey).I("moral_joueur_pct") : 100;
            foreach (var u in s.units)
            {
                if (u.kind != Kind.Student) continue;
                if (u.team == team && progress.O("eleves").ContainsKey(u.name))
                {
                    var sh = Sheet(u.name, s.data.Character(u.name));
                    u.maxMoral = GameSetup.RoundHalfAway(sh.moral * playerPct / 100.0);
                    u.dexD6 = sh.dexD6; u.dexBonus = sh.dexBonus; u.apBonus = sh.apBonus;
                    u.moral = u.maxMoral;
                    if (Student(u.name)["colle"] is bool b && b) u.moral = Math.Max(1, GameSetup.RoundHalfAway(u.maxMoral * collePct / 100.0));
                    if (s.currentTeam == team) u.ap = s.MaxAp(u);
                }
                else if (u.team != team && u.team != Unit.NoTeam && iaPct != 0)
                {
                    int baseMoral = s.data.Character(u.name).I("moral");
                    u.maxMoral += GameSetup.RoundHalfAway(baseMoral * iaPct / 100.0);
                    u.moral = u.maxMoral;
                }
            }
            int periode = s.Option("prof_periode") - (pressure.ContainsKey("prof_periode_moins") ? pressure.I("prof_periode_moins") : 0);
            s.options["prof_periode"] = Math.Max(1, periode);
            if (pressure.ContainsKey("tours_munitions_tables")) s.options["tours_munitions_tables"] = pressure.I("tours_munitions_tables");
            s.options["service"] = service.S("id");
        }

        public sealed class StudentResult { public int touches, satures; public string fin = "a_table"; }

        /// Enregistre la fin du service ; renvoie les points gagnés par élève : nom -> (xp, collé).
        public Dictionary<string, (int xp, bool colle)> FinishService(string serviceId, Dictionary<string, StudentResult> results, bool won, int chahut = 0)
        {
            var xp = data.O("experience");
            var o = new Dictionary<string, (int, bool)>();
            foreach (var kv in progress.O("eleves"))
            {
                var e = (JObj)kv.Value;
                var r = results.TryGetValue(kv.Key, out var rr) ? rr : new StudentResult();
                int gain = r.touches * xp.I("touche") + r.satures * xp.I("sature");
                if (r.fin == "a_table") gain += xp.I("reste_a_table");
                if (won) gain += xp.I("victoire");
                e["xp"] = e.I("xp") + gain;
                e["touches"] = e.I("touches") + r.touches;
                e["satures"] = e.I("satures") + r.satures;
                e["services"] = e.I("services") + 1;
                e["colle"] = r.fin == "colle";
                o[kv.Key] = (gain, r.fin == "colle");
            }
            progress.A("historique").Add(new JObj { ["service"] = serviceId, ["gagne"] = won, ["chahut"] = chahut });
            if (won)
            {
                if (!IsWon(serviceId)) progress.A("gagnes").Add(serviceId);
                if (serviceId == data.S("bulletin_apres")) progress["termine"] = true;
                int idx = ServiceIndex();
                if (idx + 1 < Services().Count && IsPlayable((JObj)Services()[idx + 1])) progress["service"] = idx + 1;
            }
            return o;
        }

        public static string EndStatus(Unit u)
        {
            if (u.status == Status.Active) return "a_table";
            if (u.moral <= 0) return "sature";
            return "colle";
        }

        public string Appreciation(string name)
        {
            var e = Student(name);
            int played = Math.Max(1, e.I("services"));
            double per = (double)e.I("touches") / played;
            if (e.I("satures") >= 4) return "Terreur du réfectoire. Les dames de service demandent sa mutation.";
            if (per >= 4.0) return "Excellent lanceur. Doit maintenant apprendre à manger ce qu'il y a dans son assiette.";
            if (e["colle"] is bool b && b) return "Trop souvent surpris par les surveillants. Manque de discrétion.";
            if (per >= 2.0) return "Participe activement. Ensemble satisfaisant.";
            return "Élève effacé. Peut mieux faire, et surtout plus fort.";
        }

        public int Grade(string name)
        {
            var e = Student(name);
            int played = Math.Max(1, e.I("services"));
            double score = 6.0 + 2.0 * e.I("touches") / played + 3.0 * e.I("satures") / played;
            if (e["colle"] is bool b && b) score -= 2.0;
            return Math.Max(2, Math.Min(19, GameSetup.RoundHalfAway(score)));
        }
    }

    /// Sauvegarde d'une partie : l'état de règles en JSON, et retour, dés compris.
    public static class SaveGame
    {
        public const int Version = 1;

        public static JObj ToJson(GameState s)
        {
            var units = new List<object>();
            foreach (var u in s.units)
                units.Add(new JObj
                {
                    ["id"] = u.id, ["kind"] = (int)u.kind, ["name"] = u.name, ["team"] = u.team, ["status"] = (int)u.status, ["moral"] = u.moral,
                    ["max_moral"] = u.maxMoral, ["dex_d6"] = u.dexD6, ["dex_bonus"] = u.dexBonus, ["ap"] = u.ap, ["ap_bonus"] = u.apBonus,
                    ["has_shot"] = u.hasShot, ["on_table"] = u.onTable, ["turns_on_table"] = u.turnsOnTable, ["loaded"] = u.loaded,
                    ["rallied"] = u.rallied, ["captor_id"] = u.captorId, ["pos"] = new List<object> { u.pos.x, u.pos.y },
                    ["captive_ids"] = u.captiveIds.Cast<object>().ToList(),
                });
            var chahut = new JObj();
            foreach (var kv in s.chahut) chahut[kv.Key.ToString()] = kv.Value;
            var options = new JObj();
            foreach (var kv in s.options) options[kv.Key] = kv.Value;
            return new JObj
            {
                ["version"] = Version, ["turn"] = s.turn, ["current_team"] = s.currentTeam, ["team_count"] = s.teamCount,
                ["team_turns_done"] = s.teamTurnsDone, ["teachers_spawned"] = s.teachersSpawned, ["cook_awake"] = s.cookAwake,
                ["options"] = options, ["ai_teams"] = s.aiTeams.Cast<object>().ToList(), ["chahut"] = chahut, ["next_id"] = s.NextUnitId,
                ["dice_seed"] = s.dice.RngSeed.ToString(CultureInfo.InvariantCulture), ["dice_state"] = s.dice.RngState.ToString(CultureInfo.InvariantCulture),
                ["units"] = units,
            };
        }

        static bool Bool(object v) => v is bool b ? b : Json.ToInt(v) != 0;

        /// Remplace l'état de `s` (fraîchement construit sur le même niveau) par celui sauvegardé.
        public static bool Apply(GameState s, JObj d)
        {
            if (d == null || !d.ContainsKey("version") || d.I("version") != Version || !d.ContainsKey("units")) return false;
            s.turn = d.I("turn"); s.currentTeam = d.I("current_team"); s.teamCount = d.I("team_count");
            s.teamTurnsDone = d.I("team_turns_done"); s.teachersSpawned = d.I("teachers_spawned"); s.cookAwake = Bool(d["cook_awake"]);
            s.options = new Dictionary<string, object>();
            foreach (var kv in d.O("options"))
                s.options[kv.Key] = kv.Value is double x && x == Math.Floor(x) ? (object)(int)x : kv.Value;
            s.aiTeams = d.A("ai_teams").Select(Json.ToInt).ToList();
            s.chahut = new Dictionary<int, int>();
            foreach (var kv in d.O("chahut")) s.chahut[int.Parse(kv.Key)] = Json.ToInt(kv.Value);
            s.units.Clear();
            foreach (JObj ud in d.A("units"))
            {
                int I(string k, int def) => ud.ContainsKey(k) ? Json.ToInt(ud[k]) : def;
                bool Bo(string k) => ud.ContainsKey(k) && Bool(ud[k]);
                var u = new Unit
                {
                    id = I("id", 0), kind = (Kind)I("kind", 0), name = ud.Get("name", "") as string ?? "", team = I("team", Unit.NoTeam), status = (Status)I("status", 0),
                    moral = I("moral", 0), maxMoral = I("max_moral", 0), dexD6 = I("dex_d6", 0), dexBonus = I("dex_bonus", 0), ap = I("ap", 0), apBonus = I("ap_bonus", 0),
                    hasShot = Bo("has_shot"), onTable = Bo("on_table"), turnsOnTable = I("turns_on_table", 0), loaded = Bo("loaded"), rallied = Bo("rallied"), captorId = I("captor_id", -1),
                };
                u.pos = Level.ToCell(ud["pos"]);
                foreach (var c in ud.A("captive_ids")) u.captiveIds.Add(Json.ToInt(c));
                s.units.Add(u);
            }
            s.NextUnitId = d.I("next_id");
            s.dice.Restore(long.Parse(d.S("dice_seed"), CultureInfo.InvariantCulture), long.Parse(d.S("dice_state"), CultureInfo.InvariantCulture));
            return true;
        }
    }

    public static class JsonWriter
    {
        public static string Write(object v)
        {
            var sb = new StringBuilder();
            W(sb, v);
            return sb.ToString();
        }

        static void W(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case string s:
                    sb.Append('"');
                    foreach (var c in s)
                    {
                        if (c == '"') sb.Append("\\\""); else if (c == '\\') sb.Append("\\\\"); else if (c == '\n') sb.Append("\\n");
                        else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c);
                    }
                    sb.Append('"');
                    break;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); break;
                case double d: sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); break;
                case JObj o:
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in o) { if (!first) sb.Append(','); first = false; W(sb, kv.Key); sb.Append(':'); W(sb, kv.Value); }
                    sb.Append('}');
                    break;
                case System.Collections.IEnumerable a:
                    sb.Append('[');
                    bool f = true;
                    foreach (var x in a) { if (!f) sb.Append(','); f = false; W(sb, x); }
                    sb.Append(']');
                    break;
                default: sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); break;
            }
        }
    }
}
