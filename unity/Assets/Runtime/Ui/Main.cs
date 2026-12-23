using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using Cantine.View;
using UnityEngine;

namespace Cantine.Ui
{
    /// Scène principale (portage de main.gd) : écran titre, partie, année scolaire.
    /// Lancement direct pour les essais : -- partie [facile|normal|difficile] graine=N duo niveau=2 annee reprendre auto
    /// et captures de contrôle : capture=fichier.png attente=secondes nombre=N toutes=secondes.
    public sealed class Main : MonoBehaviour
    {
        public static string[] Args = new string[0];
        GameObject current;

        public static float F(string arg) => float.Parse(arg.Substring(arg.IndexOf('=') + 1), CultureInfo.InvariantCulture);

        void Awake()
        {
            Stage.UseResources();
            var all = Environment.GetCommandLineArgs();
            int dash = Array.IndexOf(all, "--");
            Args = dash >= 0 ? all.Skip(dash + 1).ToArray() : new string[0];
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 1;
        }

        void Start()
        {
            foreach (var a in Args)
                if (a.StartsWith("capture=")) StartCoroutine(CaptureLater(a.Substring(8)));
            GameConfig.campaign = Args.Contains("annee") || GameConfig.campaign;
            if (Args.Contains("annee_ecran")) { GameConfig.showBulletin = Args.Contains("bulletin"); ShowCampaign(); return; }
            if (Args.Contains("partie"))
            {
                var diffs = GameSetup.Difficulties();
                foreach (var a in Args)
                {
                    if (diffs.ContainsKey(a) && a != "ordre") GameConfig.difficulty = a;
                    if (a.StartsWith("graine=")) GameConfig.seed = long.Parse(a.Substring(7));
                    if (a == "duo") GameConfig.solo = false;
                    if (a.StartsWith("niveau=")) GameConfig.levelPath = $"niveaux/niveau_{a.Substring(7)}.json";
                    if (a == "reprendre") GameConfig.pendingLoad = SaveSlots.All().Get("auto") as JObj;
                }
                ShowGame();
            }
            else ShowMenu();
        }

        // Mesure des performances (argument « fps ») : images par seconde moyennes et pire image, toutes les 5 s.
        float fpsTime, fpsWorst; int fpsFrames;
        void Update()
        {
            if (!Args.Contains("fps")) return;
            float dt = Time.unscaledDeltaTime;
            fpsTime += dt; fpsFrames++; fpsWorst = Mathf.Max(fpsWorst, dt);
            if (fpsTime < 5f) return;
            Debug.Log($"CANTINE images : {fpsFrames / fpsTime:F0} par seconde, pire image {fpsWorst * 1000f:F0} ms");
            fpsTime = 0; fpsFrames = 0; fpsWorst = 0;
        }

        void Swap(GameObject next)
        {
            if (current != null) Destroy(current);
            current = next;
        }

        void ShowMenu()
        {
            var m = Menu.Create(transform);
            m.startGame = ShowGame;
            m.openCampaign = ShowCampaign;
            Swap(m.gameObject);
            if (Args.Contains("sauvegardes")) StartCoroutine(OpenSavesLater(m));
        }

        IEnumerator OpenSavesLater(Menu m)
        {
            yield return null;
            SavePanel.Open(m.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement, false, _ => { });
        }

        void ShowGame()
        {
            var g = GameView.Create(transform);
            g.backToMenu = ShowMenu;
            g.replay = ShowGame;
            g.campaignNext = ShowCampaign;
            Swap(g.gameObject);
        }

        /// Écran de l'année scolaire (campagne solo).
        void ShowCampaign()
        {
            var year = CampaignStore.LoadYear();
            if (year == null)
            {
                year = Campaign.NewYear(GameConfig.difficulty, GameData.LoadDefault().studentNames);
                CampaignStore.SaveYear(year);
            }
            var s = CampaignScreen.Create(transform, year);
            s.playService = () => { GameConfig.campaign = true; GameConfig.lastGains = null; ShowGame(); };
            s.backToMenu = () => { GameConfig.lastGains = null; ShowMenu(); };
            Swap(s.gameObject);
        }

        IEnumerator CaptureLater(string file)
        {
            float delay = 3f, every = 2f;
            int count = 1;
            foreach (var a in Args)
            {
                if (a.StartsWith("attente=")) delay = F(a);
                else if (a.StartsWith("nombre=")) count = int.Parse(a.Substring(7));
                else if (a.StartsWith("toutes=")) every = F(a);
            }
            yield return new WaitForSecondsRealtime(delay);
            for (int i = 0; i < count; i++)
            {
                yield return new WaitForEndOfFrame();
                var name = count == 1 ? file : file.Replace(".png", $"_{i:00}.png");
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                System.IO.File.WriteAllBytes(name, tex.EncodeToPNG());
                Destroy(tex);
                if (i < count - 1) yield return new WaitForSecondsRealtime(every);
            }
            Application.Quit();
        }
    }
}
