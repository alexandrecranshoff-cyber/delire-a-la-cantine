using System;
using System.Collections.Generic;
using Cantine.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cantine.Ui
{
    /// Écran titre (portage de menu.gd) : campagne (année scolaire) ou partie seule (une des trois cartes,
    /// contre l'ordinateur ou à deux), difficulté, réglages.
    public sealed class Menu : MonoBehaviour
    {
        public Action startGame, openCampaign;

        VisualElement root, levelBox, difficultyBox;
        Label summary;
        Button play;
        readonly Dictionary<string, Button> modeButtons = new Dictionary<string, Button>(), levelButtons = new Dictionary<string, Button>(),
            vsButtons = new Dictionary<string, Button>(), difficultyButtons = new Dictionary<string, Button>();
        string mode = "seule", vs = "ordi";

        public static Menu Create(Transform parent)
        {
            var go = new GameObject("Menu");
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<Menu>();
            m.root = Ui.Document(go, 20);
            return m;
        }

        void Start()
        {
            // Une caméra pour l'écran titre : fond uni derrière l'image.
            var cam = new GameObject("Caméra du menu").AddComponent<Camera>();
            cam.transform.SetParent(transform, false);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Bd.Hex("3b2f4a");
            cam.cullingMask = 0;

            var bg = new VisualElement { pickingMode = PickingMode.Ignore };
            Ui.Fill(bg);
            bg.style.backgroundImage = Resources.Load<Texture2D>("Screens/titre");
            bg.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            root.Add(bg);

            var sheet = Ui.Paper(22);
            sheet.style.position = Position.Absolute;
            sheet.style.right = 48; sheet.style.bottom = 44; sheet.style.width = 780;
            sheet.style.rotate = new Rotate(-0.012f * Mathf.Rad2Deg);
            sheet.pickingMode = PickingMode.Position;
            root.Add(sheet);

            var modes = sheet.Put(Ui.Row());
            foreach (var (k, label) in new[] { ("campagne", "CAMPAGNE"), ("seule", "PARTIE SEULE") })
            {
                var m = k;
                var b = Ui.Sticker(label, Bd.Hex("2f7fe6"), 34, () => SetMode(m));
                b.style.height = 64; b.style.flexGrow = 1; b.style.flexBasis = 0;
                if (modes.childCount > 0) b.style.marginLeft = 10;
                modes.Add(b);
                modeButtons[k] = b;
            }

            // Partie seule : une des trois cartes (les services construits de data/campagne.json), puis l'adversaire.
            levelBox = sheet.Put(Ui.Column());
            levelBox.style.marginTop = 10;
            levelBox.Add(Ui.Label("CHOISIS TA CARTE", 30, Bd.Hex("3a5fb0"), true));
            var lrow = levelBox.Put(Ui.Row());
            lrow.style.marginTop = 8;
            int n = 0;
            foreach (JObj service in Campaign.LoadData().A("services"))
            {
                if (!Campaign.IsPlayable(service)) continue;
                n++;
                var path = Campaign.LevelPath(service);
                var b = Ui.Sticker("", Bd.Hex("e07a2f"), 21, () => SetLevel(path));
                b.style.height = 176; b.style.flexGrow = 1; b.style.flexBasis = 0;
                b.style.flexDirection = FlexDirection.Column; b.style.justifyContent = Justify.FlexEnd;
                Ui.Pad(b, 8, 8, 8, 6);
                if (lrow.childCount > 0) b.style.marginLeft = 10;
                var img = b.Put(new VisualElement { pickingMode = PickingMode.Ignore });
                img.style.flexGrow = 1;
                img.style.backgroundImage = Resources.Load<Texture2D>("Screens/carte_" + n);
                img.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
                var t = b.Put(Ui.Label(service.S("titre").ToUpperInvariant(), 21, Color.white, true));
                t.style.unityTextAlign = TextAnchor.MiddleCenter;
                Ui.Outline(t, 1.2f);
                lrow.Add(b);
                levelButtons[path] = b;
            }
            var vsRow = levelBox.Put(Ui.Row());
            vsRow.style.marginTop = 8;
            foreach (var (k, label) in new[] { ("ordi", "CONTRE L'ORDINATEUR"), ("duo", "À DEUX, MÊME ÉCRAN") })
            {
                var key = k;
                var b = Ui.Sticker(label, Bd.Hex("7a5fc0"), 22, () => SetVs(key));
                b.style.flexGrow = 1; b.style.flexBasis = 0;
                if (vsRow.childCount > 0) b.style.marginLeft = 10;
                vsRow.Add(b);
                vsButtons[k] = b;
            }

            difficultyBox = sheet.Put(Ui.Column());
            difficultyBox.style.marginTop = 10;
            difficultyBox.Add(Ui.Label("DIFFICULTÉ", 30, Bd.Hex("3a5fb0"), true));
            var row = difficultyBox.Put(Ui.Row());
            row.style.marginTop = 8;
            var diffs = GameSetup.Difficulties();
            var colors = new Dictionary<string, Color> { ["facile"] = Bd.Hex("36b25a"), ["normal"] = Bd.Hex("f0a020"), ["difficile"] = Bd.Hex("c0392b") };
            foreach (var o in diffs.A("ordre"))
            {
                var key = (string)o;
                var b = Ui.Sticker(diffs.O(key).S("nom").ToUpperInvariant(), colors.TryGetValue(key, out var c) ? c : Bd.Hex("6b6b6b"), 23, () => SetDifficulty(key));
                b.style.flexGrow = 1; b.style.flexBasis = 0;
                if (row.childCount > 0) b.style.marginLeft = 10;
                row.Add(b);
                difficultyButtons[key] = b;
            }
            summary = sheet.Put(Ui.Label("", 24));
            summary.style.minHeight = 62; summary.style.marginTop = 10;

            play = sheet.Put(Ui.Sticker("À TABLE !", Bd.Red, 60, OnPlay));
            play.style.height = 96; play.style.marginTop = 10;
            // Reprendre une partie sauvegardée (reprise automatique ou emplacement choisi).
            if (SaveSlots.HasAny())
            {
                var resume = sheet.Put(Ui.Sticker("REPRENDRE UNE PARTIE", Bd.Hex("2f7fe6"), 28, () =>
                    SavePanel.Open(root, false, key =>
                    {
                        GameConfig.pendingLoad = SaveSlots.All().Get(key) as JObj;
                        startGame?.Invoke();
                    })));
                resume.style.marginTop = 10;
            }

            var opts = sheet.Put(Ui.Row());
            opts.style.marginTop = 10;
            Button music = null, sfx = null;
            music = Ui.Sticker(GameConfig.MusicOn ? "MUSIQUE : OUI" : "MUSIQUE : NON", Bd.Hex("7a5fc0"), 20, () =>
            {
                GameConfig.MusicOn = !GameConfig.MusicOn;
                music.text = Ui.Fr(GameConfig.MusicOn ? "MUSIQUE : OUI" : "MUSIQUE : NON");
                Sound.RefreshSettings();
            });
            opts.Add(music);
            sfx = Ui.Sticker(GameConfig.SoundOn ? "BRUITAGES : OUI" : "BRUITAGES : NON", Bd.Hex("7a5fc0"), 20, () =>
            {
                GameConfig.SoundOn = !GameConfig.SoundOn;
                sfx.text = Ui.Fr(GameConfig.SoundOn ? "BRUITAGES : OUI" : "BRUITAGES : NON");
                Sound.RefreshSettings();
            });
            sfx.style.marginLeft = 10;
            opts.Add(sfx);
            if (Application.platform != RuntimePlatform.WebGLPlayer)
            {
                var full = Ui.Sticker("PLEIN ÉCRAN", Bd.Hex("6b6b6b"), 20, () => Screen.fullScreen = !Screen.fullScreen);
                full.style.marginLeft = 10;
                opts.Add(full);
                var quit = Ui.Sticker("QUITTER", Bd.Hex("6b6b6b"), 20, Application.Quit);
                quit.style.marginLeft = 10;
                opts.Add(quit);
            }

            var credit = Ui.Label("D'après le jeu de plateau de D. Guiserix et F. Marcela-Froideval. Prototype personnel, version " + (Application.platform == RuntimePlatform.WebGLPlayer ? "web" : "PC") + ".", 20, Color.white);
            Ui.Outline(credit, 1.5f);
            credit.style.position = Position.Absolute;
            credit.style.left = 20; credit.style.bottom = 14;
            root.Add(credit);

            SetLevel(GameConfig.levelPath);
            vs = GameConfig.solo ? "ordi" : "duo";
            SetMode(GameConfig.campaign ? "campagne" : "seule");
            SetDifficulty(GameConfig.difficulty);
            Sound.Ambience(false);
            Sound.Music("musique_menu");
        }

        static void Mark(Dictionary<string, Button> buttons, string key)
        {
            foreach (var kv in buttons)
            {
                Ui.SetToggled(kv.Value, kv.Key == key);
                kv.Value.style.opacity = kv.Key == key ? 1f : 0.8f;
            }
        }

        void SetMode(string m)
        {
            mode = m;
            Mark(modeButtons, m);
            Ui.Show(levelBox, m == "seule");
            var year = m == "campagne" ? CampaignStore.LoadYear() : null;
            play.text = Ui.Fr(m == "seule" ? "À TABLE !" : year != null ? "CONTINUER L'ANNÉE" : "COMMENCER L'ANNÉE");
            play.style.fontSize = m == "seule" ? 60 : 46;
            SetVs(vs);
        }

        /// Partie seule : contre l'ordinateur ou à deux sur le même écran.
        void SetVs(string k)
        {
            vs = k;
            GameConfig.solo = mode == "campagne" || k == "ordi";
            Mark(vsButtons, k);
            // Une année en cours garde sa difficulté : on la règle en commençant une nouvelle année.
            var year = mode == "campagne" ? CampaignStore.LoadYear() : null;
            difficultyBox.style.opacity = !GameConfig.solo || year != null ? 0.35f : 1f;
            SetDifficulty(GameConfig.difficulty);
        }

        void SetLevel(string path)
        {
            if (!levelButtons.ContainsKey(path)) foreach (var k in levelButtons.Keys) { path = k; break; }
            GameConfig.levelPath = path;
            Mark(levelButtons, path);
        }

        void OnPlay()
        {
            GameConfig.campaign = mode == "campagne";
            GameConfig.solo = mode == "campagne" || vs == "ordi";
            if (mode == "campagne")
            {
                if (CampaignStore.LoadYear() == null) CampaignStore.SaveYear(Campaign.NewYear(GameConfig.difficulty, GameData.LoadDefault().studentNames));
                openCampaign?.Invoke();
            }
            else startGame?.Invoke();
        }

        void SetDifficulty(string key)
        {
            var diffs = GameSetup.Difficulties();
            if (mode == "campagne" && CampaignStore.LoadYear() is Campaign y) key = y.Difficulty();
            GameConfig.difficulty = key;
            Mark(difficultyButtons, key);
            if (mode == "campagne")
            {
                var year = CampaignStore.LoadYear();
                if (year != null)
                {
                    var s = year.CurrentService();
                    summary.text = Ui.Fr($"Année en cours : {s.S("mois").ToLowerInvariant()}, « {s.S("titre")} ». Difficulté « {diffs.O(key).S("nom")} ».");
                }
                else summary.text = Ui.Fr("L'année scolaire : la même bande de service en service, expérience, colles et bulletin. " + diffs.O(key).S("resume"));
            }
            else if (GameConfig.solo) summary.text = Ui.Fr(diffs.O(key).S("resume") + " Une partie dure 20 à 30 minutes.");
            else summary.text = Ui.Fr("Chacun sa bande, à tour de rôle. Un écran « passe la main » cache le jeu entre deux tours.");
        }
    }
}
