// Contrôle de la version Unity : rejoue les parties témoins de la version Godot et compare chaque ligne.
// Lancement : dotnet run (depuis unity/Tests/Rules). Options : « simuler parties=200 difficulte=normal ».
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Cantine;

static class Program
{
    static string Root;

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        Root = FindRoot();
        GameData.Reader = p => File.ReadAllText(Path.Combine(Root, "data", p), Encoding.UTF8);
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length > 0 && args[0] == "simuler") return Simulate.Run(args.Skip(1).ToArray());
        int r = Witnesses(args.Length > 0 ? args[0] : null);
        return r | SaveRoundTrip();
    }

    static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "project.godot"))) d = d.Parent;
        if (d == null) throw new Exception("Dépôt introuvable (project.godot)");
        return d.FullName;
    }

    static int Witnesses(string only)
    {
        var dir = Path.Combine(Root, "unity", "Tests", "Rules", "temoins");
        int ok = 0, bad = 0;
        foreach (var file in Directory.GetFiles(dir, "*.txt").OrderBy(f => f, StringComparer.Ordinal))
        {
            if (only != null && !Path.GetFileName(file).StartsWith(only)) continue;
            var expected = File.ReadAllLines(file, Encoding.UTF8);
            var head = expected[0].Split(' ').Skip(1).Select(kv => kv.Split('=')).ToDictionary(kv => kv[0], kv => kv[1]);
            var got = Play(head["niveau"], head["difficulte"], long.Parse(head["graine"]), int.Parse(head["bandes"]));
            int n = Math.Min(expected.Length, got.Count), i = 0;
            while (i < n && expected[i] == got[i]) i++;
            if (i == expected.Length && i == got.Count) { ok++; continue; }
            bad++;
            Console.WriteLine($"ÉCART {Path.GetFileName(file)} ligne {i + 1}");
            Console.WriteLine("  Godot : " + (i < expected.Length ? Cut(expected[i]) : "<fin>"));
            Console.WriteLine("  Unity : " + (i < got.Count ? Cut(got[i]) : "<fin>"));
            if (i > 0) Console.WriteLine("  avant : " + Cut(expected[i - 1]));
        }
        Console.WriteLine($"Témoins : {ok} identiques, {bad} différents.");
        return bad == 0 ? 0 : 1;
    }

    /// Une partie sauvegardée en JSON à mi-chemin puis rechargée doit finir exactement comme sans arrêt.
    static int SaveRoundTrip()
    {
        int bad = 0;
        foreach (var (niv, diff, seed, players) in new[] { ("1", "normal", 1007L, 2), ("2", "difficile", 1051L, 3), ("3", "facile", 1132L, 4) })
        {
            var full = Play(niv, diff, seed, players);
            var cut = Play(niv, diff, seed, players, 40);
            if (!full.SequenceEqual(cut)) { bad++; Console.WriteLine($"ÉCART sauvegarde niveau {niv} : la partie reprise diffère."); }
        }
        Console.WriteLine(bad == 0 ? "Sauvegardes : 3 parties reprises à l'identique." : $"Sauvegardes : {bad} écarts.");
        return bad == 0 ? 0 : 1;
    }

    static string Cut(string s) => s.Length > 900 ? s.Substring(0, 900) + "…" : s;

    public static List<string> Play(string niveau, string diff, long seed, int players, int saveAt = -1)
    {
        var data = GameData.LoadDefault();
        var level = Level.LoadFile($"niveaux/niveau_{niveau}.json");
        var diffs = GameSetup.Difficulties();
        var ai = Enumerable.Range(1, players - 1).ToList();
        var state = GameSetup.NewGame(level, data, seed, players, ai, diff);
        var bots = Enumerable.Range(0, players).Select(t => new Opponent(t, diffs.O(t > 0 ? diff : "normal").O("ia"), seed * 3 + t)).ToList();
        var lines = new List<string> { $"partie niveau={niveau} difficulte={diff} graine={seed} bandes={players}", Canon.Digest(state) };
        int guard = 0;
        while (!state.GetOutcome().over && guard < 5000)
        {
            guard++;
            if (guard == saveAt)
            {
                // Sauvegarde, puis reprise sur un état neuf : seul le JSON passe de l'un à l'autre.
                var text = JsonWriter.Write(SaveGame.ToJson(state));
                var fresh = GameSetup.NewGame(Level.LoadFile($"niveaux/niveau_{niveau}.json"), GameData.LoadDefault(), 1, players, ai, diff);
                if (!SaveGame.Apply(fresh, Json.ParseObj(text))) throw new Exception("Sauvegarde illisible");
                state = fresh;
            }
            var ev = bots[state.currentTeam].PlayNext(state);
            bool ended = false;
            if (ev.Count == 0) { ev = TurnFlow.EndTeamTurn(state); ended = true; }
            foreach (var e in ev) lines.Add(Canon.Event(e));
            if (ended) lines.Add(Canon.Digest(state));
        }
        var o = state.GetOutcome();
        lines.Add($"fin {(o.over ? "true" : "false")} gagnant={o.winner} raison={o.reason} tour={state.turn}");
        return lines;
    }
}

/// Forme canonique des événements, identique à canon() de unity/Tests/godot/temoins.gd.
static class Canon
{
    static string C(Cell c) => "[" + c.x + "," + c.y + "]";
    static string B(bool b) => b ? "true" : "false";
    static string L(IEnumerable<Cell> l) => "[" + string.Join(",", l.Select(C)) + "]";
    static string L(IEnumerable<int> l) => "[" + string.Join(",", l) + "]";
    static string Q(string s) => "\"" + s + "\"";

    static string Obj(List<(string k, string v)> kv) =>
        "{" + string.Join(",", kv.OrderBy(p => p.k, StringComparer.Ordinal).Select(p => p.k + ":" + p.v)) + "}";

    static string R(Roll r) => Obj(new List<(string, string)> { ("label", Q(r.label)), ("faces", L(r.faces)), ("bonus", r.bonus.ToString()), ("total", r.total.ToString()) });

    static string Report(ShotReport r)
    {
        var kv = new List<(string, string)> { ("ok", B(r.ok)), ("watering", B(r.watering)), ("shooter_id", r.shooterId.ToString()), ("target_id", r.targetId.ToString()),
            ("projectile", Q(r.projectile)), ("projectile_name", Q(r.projectileName)), ("distance", r.distance.ToString()), ("cx", r.cx.ToString()),
            ("threshold", r.threshold.ToString()), ("trajectory", L(r.trajectory)), ("dex_roll", R(r.dexRoll)), ("hit", B(r.hit)), ("victim_id", r.victimId.ToString()) };
        if (r.projectileRoll != null) kv.Add(("projectile_roll", R(r.projectileRoll)));
        if (r.landingCell.HasValue) kv.Add(("landing_cell", C(r.landingCell.Value)));
        if (r.damageRoll != null) { kv.Add(("damage_roll", R(r.damageRoll))); kv.Add(("damage", r.damage.ToString())); kv.Add(("saturated", B(r.saturated))); }
        if (r.neutralReaction.HasValue) kv.Add(("neutral_reaction", ((int)r.neutralReaction.Value).ToString()));
        return Obj(kv);
    }

    public static string Event(Ev e)
    {
        var kv = new List<(string, string)> { ("type", Q(e.type)) };
        void I(string k, int? v) { if (v.HasValue) kv.Add((k, v.Value.ToString())); }
        void P(string k, Cell? v) { if (v.HasValue) kv.Add((k, C(v.Value))); }
        void Bo(string k, bool? v) { if (v.HasValue) kv.Add((k, B(v.Value))); }
        I("id", e.id); I("team", e.team); I("turn", e.turn); I("cart_id", e.cartId); I("victim_id", e.victimId); I("by", e.by);
        P("from", e.from); P("to", e.to); P("cell", e.cell); P("target_cell", e.targetCell); P("victim_cell", e.victimCell);
        if (e.path != null) kv.Add(("path", L(e.path)));
        if (e.ids != null) kv.Add(("ids", L(e.ids)));
        if (e.captives != null) kv.Add(("captives", L(e.captives)));
        Bo("parallel", e.parallel); Bo("forced", e.forced); Bo("success", e.success);
        if (e.door != null) kv.Add(("door", Q(e.door)));
        if (e.reason != null) kv.Add(("reason", Q(e.reason)));
        if (e.roll != null) kv.Add(("roll", R(e.roll)));
        if (e.report != null) kv.Add(("report", Report(e.report)));
        return Obj(kv);
    }

    public static string Digest(GameState s)
    {
        var parts = s.units.Select(u =>
            $"{u.id}:{(int)u.kind}:{u.team}:{u.pos.x},{u.pos.y}:{(int)u.status}:{u.moral}/{u.maxMoral}:{u.ap}:{(u.hasShot ? 1 : 0)}{(u.onTable ? 1 : 0)}{(u.loaded ? 1 : 0)}{(u.rallied ? 1 : 0)}:{u.turnsOnTable}:{u.captorId}:{L(u.captiveIds)}");
        var ch = Enumerable.Range(0, s.teamCount).Select(t => (s.chahut.TryGetValue(t, out var v) ? v : 0).ToString());
        return $"etat tour={s.turn} bande={s.currentTeam} faits={s.teamTurnsDone} profs={s.teachersSpawned} cuisinier={B(s.cookAwake)} chahut={string.Join(",", ch)} | {string.Join(" ", parts)}";
    }
}

/// Parties ordinateur contre ordinateur, comme tools/simuler_parties.gd, pour régler la difficulté.
static class Simulate
{
    public static int Run(string[] args)
    {
        var a = new Dictionary<string, string> { ["parties"] = "200", ["difficulte"] = "normal", ["joueur"] = "normal", ["niveau"] = "1" };
        foreach (var s in args) { var kv = s.Split('='); if (kv.Length == 2) a[kv[0]] = kv[1]; }
        int n = int.Parse(a["parties"]);
        var diffs = GameSetup.Difficulties();
        int[] wins = new int[3]; int turns = 0;
        var t0 = DateTime.Now;
        for (int g = 0; g < n; g++)
        {
            var data = GameData.LoadDefault();
            var level = Level.LoadFile($"niveaux/niveau_{a["niveau"]}.json");
            var state = GameSetup.NewGame(level, data, 1000 + g, 2, new[] { 1 }, a["difficulte"]);
            var bots = new[] { new Opponent(0, diffs.O(a["joueur"]).O("ia"), g * 2 + 1), new Opponent(1, diffs.O(a["difficulte"]).O("ia"), g * 2 + 2) };
            int guard = 0;
            while (!state.GetOutcome().over && guard++ < 5000)
            {
                var ev = bots[state.currentTeam].PlayNext(state);
                if (ev.Count == 0) TurnFlow.EndTeamTurn(state);
            }
            var o = state.GetOutcome();
            wins[o.winner < 0 ? 2 : o.winner]++;
            turns += state.turn;
        }
        Console.WriteLine($"{n} parties, niveau {a["niveau"]}, difficulté {a["difficulte"]}, joueur simulé {a["joueur"]} ({(DateTime.Now - t0).TotalSeconds:F1} s)");
        Console.WriteLine($"  victoires joueur {wins[0]}, ordinateur {wins[1]}, personne {wins[2]}");
        Console.WriteLine($"  tours en moyenne {(double)turns / n:F1}");
        return 0;
    }
}
