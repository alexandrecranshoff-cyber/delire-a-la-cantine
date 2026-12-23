using System.Collections.Generic;
using UnityEngine;

namespace Cantine.Ui
{
    /// Choix du menu pour la partie à lancer (portage de game_config.gd).
    public static class GameConfig
    {
        public static bool solo = true;
        public static string difficulty = "normal";
        public static long seed;
        public static int players = 2;
        public static bool fast;
        /// Sauvegarde à reprendre au prochain lancement de partie (null : nouvelle partie).
        public static JObj pendingLoad;
        /// Niveau joué (partie libre) : data/niveaux/*.json.
        public static string levelPath = "niveaux/niveau_1.json";
        /// Partie lancée depuis l'année scolaire (le service du mois en cours).
        public static bool campaign;
        /// Fin du dernier service joué, pour l'écran de l'année.
        public static bool lastWon;
        public static Dictionary<string, (int xp, bool colle)> lastGains;
        /// Ouvrir le bulletin en arrivant sur l'écran de l'année (trimestre terminé).
        public static bool showBulletin;

        public static bool MusicOn
        {
            get => PlayerPrefs.GetInt("musique", 1) == 1;
            set { PlayerPrefs.SetInt("musique", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool SoundOn
        {
            get => PlayerPrefs.GetInt("bruitages", 1) == 1;
            set { PlayerPrefs.SetInt("bruitages", value ? 1 : 0); PlayerPrefs.Save(); }
        }
    }

    /// Emplacements de sauvegarde (portage de save_slots.gd), rangés dans les préférences du joueur :
    /// sur PC dans le registre ou le dossier de l'utilisateur, dans le navigateur dans son stockage local.
    /// « auto » est réécrit au début de chaque tour du joueur ; « 1 » à « 3 » sont au choix du joueur.
    public static class SaveSlots
    {
        public static readonly string[] Keys = { "auto", "1", "2", "3" };
        const string Pref = "sauvegardes";

        public static JObj All()
        {
            var raw = PlayerPrefs.GetString(Pref, "");
            if (raw == "") return new JObj();
            try { return Json.ParseObj(raw); } catch { return new JObj(); }
        }

        public static bool HasAny() => All().Count > 0;

        public static bool Write(string key, JObj entry)
        {
            var slots = All();
            slots[key] = entry;
            try { PlayerPrefs.SetString(Pref, JsonWriter.Write(slots)); PlayerPrefs.Save(); return true; }
            catch { return false; }
        }

        public static void Erase(string key)
        {
            var slots = All();
            if (!slots.ContainsKey(key)) return;
            slots.Remove(key);
            PlayerPrefs.SetString(Pref, JsonWriter.Write(slots));
            PlayerPrefs.Save();
        }

        public static string Title(string key) => key == "auto" ? "REPRISE AUTO" : "EMPLACEMENT " + key;

        /// Résumé d'une sauvegarde : mode, difficulté, tour, date.
        public static string Describe(JObj entry)
        {
            if (entry == null || entry.Count == 0) return "vide";
            var cfg = entry.ObjOrEmpty("config");
            string mode = "2 joueurs";
            if (cfg.Get("campaign", false) is bool c && c) mode = "Année scolaire";
            else if (!(cfg.Get("solo", true) is bool s) || s)
            {
                var diffs = GameSetup.Difficulties();
                var key = cfg.Get("difficulty", "normal") as string ?? "normal";
                mode = "Solo, " + (diffs.ContainsKey(key) ? diffs.O(key).S("nom") : key);
            }
            mode += ", " + (cfg.Get("level_name", "Cantine du collège") as string ?? "").ToLowerInvariant();
            var st = entry.ObjOrEmpty("state");
            return mode + " · tour " + Json.ToInt(st.Get("turn", 1)) + " · " + (entry.Get("date", "") as string ?? "");
        }
    }

    /// Année scolaire en cours (portage de campaign_store.gd). Une seule année à la fois.
    public static class CampaignStore
    {
        const string Pref = "annee_scolaire";

        public static Campaign LoadYear()
        {
            var raw = PlayerPrefs.GetString(Pref, "");
            if (raw == "") return null;
            try { return Campaign.FromProgress(Json.ParseObj(raw)); } catch { return null; }
        }

        public static bool SaveYear(Campaign c)
        {
            PlayerPrefs.SetString(Pref, JsonWriter.Write(c.progress));
            PlayerPrefs.Save();
            return true;
        }

        public static bool HasYear() => LoadYear() != null;
        public static void Erase() { PlayerPrefs.DeleteKey(Pref); PlayerPrefs.Save(); }
    }
}
