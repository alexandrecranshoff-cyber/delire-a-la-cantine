using System;
using System.Collections.Generic;
using System.Linq;
using Cantine.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cantine.Ui
{
    /// Année scolaire (portage de campaign_screen.gd) : calendrier des services, fiches des six élèves
    /// (expérience et améliorations), lancement du service du mois, bulletin de fin de trimestre.
    /// Les règles sont dans Campaign.
    public sealed class CampaignScreen : MonoBehaviour
    {
        public Action playService, backToMenu;
        public Campaign campaign;

        static readonly Dictionary<string, Color> MonthColors = new Dictionary<string, Color>
        {
            ["gagne"] = Bd.Hex("36b25a"), ["actuel"] = Bd.Hex("e23b30"), ["a_venir"] = Bd.Hex("2f7fe6"), ["bientot"] = Bd.Hex("8a8a8a"),
        };

        VisualElement root, body;
        GameData data;

        public static CampaignScreen Create(Transform parent, Campaign c)
        {
            var go = new GameObject("Année scolaire");
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<CampaignScreen>();
            s.campaign = c;
            s.root = Ui.Document(go, 20);
            return s;
        }

        void Start()
        {
            data = GameData.LoadDefault();
            var cam = new GameObject("Caméra").AddComponent<Camera>();
            cam.transform.SetParent(transform, false);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Bd.Hex("3b2f4a"); cam.cullingMask = 0;
            var bg = new VisualElement { pickingMode = PickingMode.Ignore };
            Ui.Fill(bg);
            bg.style.backgroundImage = Resources.Load<Texture2D>("Screens/titre");
            bg.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
            root.Add(bg);
            var shade = new VisualElement { pickingMode = PickingMode.Ignore };
            Ui.Fill(shade);
            shade.style.backgroundColor = new Color(0.1f, 0.07f, 0.16f, 0.62f);
            root.Add(shade);
            var center = Ui.Column();
            Ui.Fill(center);
            center.style.alignItems = Align.Center; center.style.justifyContent = Justify.Center;
            root.Add(center);
            var sheet = Ui.Paper(24);
            sheet.style.width = 1780;
            sheet.style.rotate = new Rotate(-0.006f * Mathf.Rad2Deg);
            sheet.pickingMode = PickingMode.Position;
            center.Add(sheet);
            body = sheet.Put(Ui.Column());
            Rebuild();
            Sound.Ambience(false);
            Sound.Music("musique_menu");
            if (GameConfig.showBulletin) { GameConfig.showBulletin = false; ShowBulletin(); }
        }

        void Rebuild()
        {
            body.Clear();
            var diffs = GameSetup.Difficulties();
            var head = body.Put(Ui.Row());
            head.style.alignItems = Align.Center;
            var title = head.Put(Ui.Label(campaign.data.S("nom").ToUpperInvariant(), 54, Bd.Red, true));
            Ui.Outline(title, 2f);
            title.style.flexGrow = 1;
            var dk = campaign.Difficulty();
            head.Add(Ui.Label("Difficulté : " + (diffs.ContainsKey(dk) ? diffs.O(dk).S("nom") : dk), 30, Bd.Hex("3a5fb0"), true));
            Space(body.Put(Calendar()));
            Space(body.Put(ServiceBox()));
            Space(body.Put(Ui.Label("LA BANDE", 30, Bd.Hex("3a5fb0"), true)));
            Space(body.Put(Ui.Label("Après chaque service, les élèves gagnent des points : tirs réussis, adversaires saturés, rester à table jusqu'au bout, victoire. Dépense-les ici. Un élève emmené par un prof ou plongé dans un bac est collé : il commence le service suivant avec moins de moral.", 22)));
            var cards = body.Put(Ui.Row());
            Space(cards);
            foreach (var n in Names())
            {
                var c = cards.Put(StudentCard(n));
                if (cards.childCount > 1) c.style.marginLeft = 12;
            }
            var row = body.Put(Ui.Row());
            Space(row);
            row.style.justifyContent = Justify.Center;
            var service = campaign.CurrentService();
            var play = row.Put(Ui.Sticker($"À TABLE ! ({service.S("mois").ToUpperInvariant()})", Bd.Red, 44, () => playService?.Invoke()));
            play.SetEnabled(Campaign.IsPlayable(service));
            if (Done)
            {
                var report = row.Put(Ui.Sticker("BULLETIN DU TRIMESTRE", Bd.Hex("f0a020"), 30, ShowBulletin));
                report.style.marginLeft = 18;
            }
            row.Put(Ui.Sticker("NOUVELLE ANNÉE", Bd.Hex("7a5fc0"), 26, ConfirmNewYear)).style.marginLeft = 18;
            row.Put(Ui.Sticker("MENU", Bd.Hex("6b6b6b"), 26, () => backToMenu?.Invoke())).style.marginLeft = 18;
        }

        bool Done => campaign.progress.Get("termine", false) is bool b && b;

        static void Space(VisualElement e) => e.style.marginTop = 12;

        /// Les six mois de l'année : gagnés, mois en cours, à venir, pas encore construits.
        VisualElement Calendar()
        {
            var row = Ui.Row();
            int current = campaign.ServiceIndex(), i = 0;
            foreach (JObj s in campaign.Services())
            {
                string st = "a_venir";
                if (campaign.IsWon(s.S("id"))) st = "gagne";
                else if (i == current) st = "actuel";
                else if (!Campaign.IsPlayable(s)) st = "bientot";
                var box = Ui.Flat(MonthColors[st], 10, 10, st != "actuel" ? 4 : 6);
                box.style.flexGrow = 1; box.style.flexBasis = 0;
                if (i > 0) box.style.marginLeft = 10;
                if (st == "bientot") box.style.opacity = 0.7f;
                var month = box.Put(Ui.Label(s.S("mois").ToUpperInvariant(), 30, Color.white, true));
                Ui.Outline(month, 1.5f);
                month.style.unityTextAlign = TextAnchor.MiddleCenter;
                var sub = new Dictionary<string, string> { ["gagne"] = "✓ " + s.S("titre"), ["actuel"] = "► " + s.S("titre"), ["a_venir"] = s.S("titre"), ["bientot"] = "bientôt" };
                var t = box.Put(Ui.Label(sub[st], 22, Color.white));
                Ui.Outline(t, 1f);
                t.style.unityTextAlign = TextAnchor.MiddleCenter;
                row.Add(box);
                i++;
            }
            return row;
        }

        VisualElement ServiceBox()
        {
            var s = campaign.CurrentService();
            var box = Ui.Flat(Bd.Hex("fff3c4"), 14, 8, 3);
            bool wonAll = Done && campaign.IsWon(s.S("id"));
            string line = wonAll ? "Premier trimestre terminé ! La suite de l'année arrive bientôt." : $"{s.S("mois")} : « {s.S("titre")} »";
            box.Add(Ui.Label(line, 34, Bd.Ink, true));
            string text = s.S("resume");
            if (!wonAll && Campaign.IsPlayable(s))
            {
                var lv = Level.LoadFile(Campaign.LevelPath(s));
                if (lv.MenuName() != "") text += "  Menu : " + lv.MenuName().ToLowerInvariant() + ".";
            }
            if (wonAll) text = "Tu peux rejouer décembre pour gagner encore des points, ou lire le bulletin.";
            box.Add(Ui.Label(text, 24));
            if (GameConfig.lastGains != null)
            {
                bool won = GameConfig.lastWon;
                box.Add(Ui.Label(won ? "Service gagné ! Le mois suivant est ouvert." : "Service perdu : il faut le refaire. Les points gagnés sont gardés.", 26, won ? Bd.Hex("2c9a3f") : Bd.Red, true));
            }
            return box;
        }

        VisualElement StudentCard(string name)
        {
            var e = campaign.Student(name);
            var sheet = campaign.Sheet(name, data.Character(name));
            var card = Ui.Flat(Color.white, 10, 8, 3);
            card.style.flexGrow = 1; card.style.flexBasis = 0;
            card.pickingMode = PickingMode.Position;
            var top = card.Put(Ui.Row());
            var face = top.Put(new VisualElement { pickingMode = PickingMode.Ignore });
            face.style.width = 92; face.style.height = 92; face.style.flexShrink = 0;
            face.style.backgroundImage = Art.Portrait(new Unit { kind = Kind.Student, name = name, team = 0 });
            face.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            var names = top.Put(Ui.Column());
            names.style.marginLeft = 6;
            names.Add(Ui.Label(name.ToUpperInvariant(), 30, Bd.TeamColors[0], true));
            int xp = e.I("xp");
            names.Add(Ui.Label($"{xp} point{(xp > 1 ? "s" : "")}", 26, Bd.Hex("3a5fb0"), true));
            if (GameConfig.lastGains != null && GameConfig.lastGains.TryGetValue(name, out var g))
                names.Add(Ui.Label($"+{g.xp} ce service", 20, Bd.Hex("2c9a3f")));
            if (e["colle"] is bool colle && colle)
            {
                var stamp = names.Put(Ui.Label("COLLÉ !", 26, Bd.Red, true));
                stamp.style.rotate = new Rotate(-0.08f * Mathf.Rad2Deg);
            }
            string dex = $"{sheet.dexD6}D{(sheet.dexBonus > 0 ? "+" + sheet.dexBonus : "")}";
            card.Put(Ui.Label($"Moral {sheet.moral} · Adresse {dex} · {data.ApPerTurn() + sheet.apBonus} PA", 22)).style.marginTop = 4;
            foreach (var kind in Campaign.Upgrades)
            {
                var info = campaign.data.O("ameliorations").O(kind);
                int level = e.I(kind);
                string label = level >= campaign.UpgradeMax(kind) ? info.S("nom").ToUpperInvariant() + " : MAXIMUM" : $"{info.S("nom").ToUpperInvariant()}  ({info.I("cout")} pts)";
                string k = kind;
                var b = Ui.Sticker(label, Bd.Hex("36b25a"), 18, () =>
                {
                    if (campaign.Upgrade(name, k)) { CampaignStore.SaveYear(campaign); Sound.Play("lancer", -6f); Rebuild(); }
                });
                b.SetEnabled(campaign.CanUpgrade(name, kind));
                b.style.marginTop = 4;
                card.Add(b);
            }
            return card;
        }

        VisualElement Dim()
        {
            var bg = new VisualElement();
            Ui.Fill(bg);
            bg.style.backgroundColor = new Color(0.1f, 0.07f, 0.16f, 0.86f);
            bg.style.alignItems = Align.Center; bg.style.justifyContent = Justify.Center;
            root.Add(bg);
            return bg;
        }

        VisualElement CenterSheet(VisualElement parent, float width)
        {
            var sheet = Ui.Paper(26);
            sheet.style.width = width;
            sheet.pickingMode = PickingMode.Position;
            parent.Add(sheet);
            return sheet;
        }

        void ConfirmNewYear()
        {
            var bg = Dim();
            var sheet = CenterSheet(bg, 820);
            sheet.Add(Ui.Label("Recommencer l'année ? Les points et les services gagnés seront perdus.", 30));
            var row = sheet.Put(Ui.Row());
            row.style.justifyContent = Justify.Center; row.style.marginTop = 14;
            var diffs = GameSetup.Difficulties();
            foreach (var o in diffs.A("ordre"))
            {
                string k = (string)o;
                var b = row.Put(Ui.Sticker(diffs.O(k).S("nom").ToUpperInvariant(), Bd.Hex("7a5fc0"), 26, () =>
                {
                    campaign = Campaign.NewYear(k, data.studentNames);
                    CampaignStore.SaveYear(campaign);
                    GameConfig.lastGains = null;
                    bg.RemoveFromHierarchy();
                    Rebuild();
                }));
                if (row.childCount > 1) b.style.marginLeft = 18;
            }
            row.Put(Ui.Sticker("ANNULER", Bd.Hex("6b6b6b"), 26, () => bg.RemoveFromHierarchy())).style.marginLeft = 18;
        }

        /// Bulletin du premier trimestre : une note et une appréciation par élève.
        void ShowBulletin()
        {
            var bg = Dim();
            var sheet = CenterSheet(bg, 1500);
            sheet.Add(Ui.Label("COLLÈGE JULES-FERRY · " + campaign.data.S("nom").ToUpperInvariant(), 24, Bd.Hex("3a5fb0"), true));
            var t = sheet.Put(Ui.Label("BULLETIN DU PREMIER TRIMESTRE", 64, Bd.Red, true));
            Ui.Outline(t, 2f);
            var widths = new[] { 200f, 110f, 170f, 120f, 760f };
            VisualElement Line(params VisualElement[] cells)
            {
                var r = Ui.Row();
                r.style.alignItems = Align.Center; r.style.marginTop = 6;
                for (int i = 0; i < cells.Length; i++) { cells[i].style.width = widths[i]; if (i > 0) cells[i].style.marginLeft = 26; r.Add(cells[i]); }
                return r;
            }
            sheet.Add(Line(new[] { "Élève", "Note", "Tirs réussis", "Saturés", "Appréciation" }.Select(h => (VisualElement)Ui.Label(h, 26, Bd.Hex("3a5fb0"), true)).ToArray()));
            int total = 0;
            var list = Names();
            foreach (var n in list)
            {
                var e = campaign.Student(n);
                int g = campaign.Grade(n);
                total += g;
                sheet.Add(Line(Ui.Label(n, 30, Bd.Ink, true), Ui.Label($"{g}/20", 32, g < 10 ? Bd.Red : Bd.Hex("2c9a3f"), true),
                    Ui.Label(e.I("touches").ToString(), 28), Ui.Label(e.I("satures").ToString(), 28), Ui.Label(campaign.Appreciation(n), 24, Bd.Hex("b3261e"))));
            }
            float avg = total / Mathf.Max(1f, campaign.progress.O("eleves").Count);
            string verdict = avg >= 12f ? "Avis du conseil de classe : félicitations… de la part des autres élèves." : "Avis du conseil de classe : encouragements. La cantine n'a pas fini d'entendre parler de vous.";
            if (avg < 9f) verdict = "Avis du conseil de classe : avertissement pour manque de chahut. Un comble.";
            sheet.Put(Ui.Label(verdict, 28)).style.marginTop = 8;
            var close = sheet.Put(Ui.Sticker("FERMER", Bd.Hex("6b6b6b"), 30, () => bg.RemoveFromHierarchy()));
            close.style.marginTop = 8; close.style.alignSelf = Align.FlexStart;
            Sound.Play("victoire", -4f);
        }

        /// Élèves dans l'ordre de la fiche du livret.
        List<string> Names() => data.studentNames.Where(n => campaign.progress.O("eleves").ContainsKey(n)).ToList();
    }
}
