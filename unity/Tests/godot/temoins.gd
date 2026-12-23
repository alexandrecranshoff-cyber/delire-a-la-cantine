extends SceneTree
## Témoins de la version Godot : parties complètes ordinateur contre ordinateur, chaque événement écrit
## sous une forme canonique, avec un relevé des pions à chaque changement de bande. La version Unity
## rejoue les mêmes parties et doit écrire exactement les mêmes lignes (Tests/Rules).
## godot --headless --path <dépôt> -s unity/Tests/godot/temoins.gd -- sortie=<dossier> parties=4

func canon(v) -> String:
	match typeof(v):
		TYPE_BOOL: return "true" if v else "false"
		TYPE_INT: return str(v)
		TYPE_FLOAT: return "%.6f" % v
		TYPE_STRING, TYPE_STRING_NAME: return "\"" + str(v) + "\""
		TYPE_VECTOR2I: return "[%d,%d]" % [v.x, v.y]
		TYPE_ARRAY, TYPE_PACKED_INT32_ARRAY:
			var parts := []
			for x in v:
				parts.append(canon(x))
			return "[" + ",".join(parts) + "]"
		TYPE_DICTIONARY:
			var keys: Array = v.keys()
			var names := []
			for k in keys:
				names.append(str(k))
			names.sort()
			var parts := []
			for k in names:
				parts.append(k + ":" + canon(v[k]))
			return "{" + ",".join(parts) + "}"
		TYPE_NIL: return "null"
	return "?" + str(v)


func digest(state: GameState) -> String:
	var parts := []
	for u in state.units:
		parts.append("%d:%d:%d:%d,%d:%d:%d/%d:%d:%d%d%d%d:%d:%d:%s" % [u.id, u.kind, u.team, u.pos.x, u.pos.y, u.status, u.moral, u.max_moral, u.ap,
			int(u.has_shot), int(u.on_table), int(u.loaded), int(u.rallied), u.turns_on_table, u.captor_id, canon(Array(u.captive_ids))])
	var ch := []
	for t in state.team_count:
		ch.append(str(int(state.chahut.get(t, 0))))
	return "etat tour=%d bande=%d faits=%d profs=%d cuisinier=%s chahut=%s | %s" % [state.turn, state.current_team, state.team_turns_done,
		state.teachers_spawned, canon(state.cook_awake), ",".join(ch), " ".join(parts)]


func _init() -> void:
	var args := {"sortie": "", "parties": "4"}
	for a in OS.get_cmdline_user_args():
		var kv := a.split("=")
		if kv.size() == 2:
			args[kv[0]] = kv[1]
	var n := int(args["parties"])
	var diffs := GameSetup.difficulties()
	var count := 0
	for niveau in ["1", "2", "3"]:
		for diff in ["facile", "normal", "difficile"]:
			for g in n:
				var data := GameData.load_default()
				var level := Level.load_file("res://data/niveaux/niveau_%s.json" % niveau)
				var seed_value := 1000 + g * 37 + int(niveau) * 7
				var players := 2 + (g % 3)
				var ai: Array = []
				for t in players:
					if t > 0:
						ai.append(t)
				var state := GameSetup.new_game(level, data, seed_value, players, ai, diff)
				var bots := []
				for t in players:
					bots.append(Opponent.new(t, diffs[diff if t > 0 else "normal"]["ia"], seed_value * 3 + t))
				var lines := PackedStringArray()
				lines.append("partie niveau=%s difficulte=%s graine=%d bandes=%d" % [niveau, diff, seed_value, players])
				lines.append(digest(state))
				var guard := 0
				while not state.outcome()["over"] and guard < 5000:
					guard += 1
					var ev: Array = bots[state.current_team].play_next(state)
					var ended := false
					if ev.is_empty():
						ev = TurnFlow.end_team_turn(state)
						ended = true
					for e in ev:
						lines.append(canon(e))
					if ended:
						lines.append(digest(state))
				var o := state.outcome()
				lines.append("fin %s gagnant=%d raison=%s tour=%d" % [canon(o["over"]), o["winner"], o["reason"], state.turn])
				var name := "n%s_%s_%d.txt" % [niveau, diff, g]
				var f := FileAccess.open(args["sortie"].path_join(name), FileAccess.WRITE)
				f.store_string("\n".join(lines) + "\n")
				f.close()
				count += 1
	print("%d témoins écrits dans %s" % [count, args["sortie"]])
	quit(0)
