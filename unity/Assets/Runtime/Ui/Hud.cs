using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cantine.View;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cantine.Ui
{
    /// Interface de partie façon cahier d'écolier (portage de hud.gd) : barre d'état en haut, bande à
    /// gauche, fiche de l'élève, plateau de dés et « fin de tour » en bas.
    public sealed class Hud : MonoBehaviour
    {
        public Action endTurnPressed, projectPressed, menuPressed, replayPressed, campaignPressed, savePressed;
        public Action<bool> wateringToggled, speedToggled;
        public Action<int> rotatePressed, unitPicked;
        public bool autoPass;

        public DiceTray dice;
        public VisualElement root;

        Label turnLabel, teamLabel, ammoLabel, scoreLabel, nameLabel, moralLabel, infoLabel, hint;
        VisualElement teamDot, portrait, moralFill, apBox, card, roster, logBox, banner, overlay, help;
        ScrollView log;
        Button waterButton, projectButton, endButton, speedButton, musicButton;
        bool watering, fast, projectReady;
        float stickyUntil;
        string hoverHint;

        public static Hud Create(Transform parent)
        {
            var go = new GameObject("Interface");
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<Hud>();
            h.root = Ui.Document(go, 10);
            h.Build();
            return h;
        }

        /// Vrai si l'interface est sous la souris (le clic ne va pas à la salle).
        public bool Over(Vector2 screen)
        {
            var p = root.panel;
            if (p == null) return false;
            var pos = RuntimePanelUtils.ScreenToPanel(p, new Vector2(screen.x, Screen.height - screen.y));
            var picked = p.Pick(pos);
            return picked != null && picked != root;
        }

        void Build()
        {
            BuildTop();
            BuildRoster();
            BuildBottom();
            BuildHint();
            BuildHelp();
        }

        /// Bulle d'aide au survol des boutons (l'équivalent des infobulles de Godot).
        void Tip(VisualElement e, string text)
        {
            e.RegisterCallback<PointerEnterEvent>(_ => { hoverHint = text; ShowHint(text); });
            e.RegisterCallback<PointerLeaveEvent>(_ => { if (hoverHint == text) { hoverHint = null; ShowHint(lastHint); } });
        }

        // --- Construction -------------------------------------------------------------

        void BuildTop()
        {
            var top = Ui.Paper(8);
            top.style.position = Position.Absolute;
            top.style.left = -6; top.style.right = -6; top.style.top = -8; top.style.height = 74;
            top.pickingMode = PickingMode.Position;
            root.Add(top);
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.flexGrow = 1;
            top.Add(row);
            row.Add(Spacer(12));
            turnLabel = row.Put(Ui.Label("TOUR 1 / 12", 40, Bd.Ink, true));
            row.Add(Spacer(18));
            row.Add(Ui.Label("•", 30, Bd.Hex("9a9a9a"), true));
            row.Add(Spacer(18));
            teamDot = row.Put(new VisualElement());
            teamDot.style.width = 34; teamDot.style.height = 34;
            Ui.Border(teamDot, 4, Bd.Ink, 17);
            row.Add(Spacer(12));
            teamLabel = row.Put(Ui.Label("", 40, Bd.Ink, true));
            scoreLabel = row.Put(Ui.Label("", 22));
            scoreLabel.style.marginLeft = 22; scoreLabel.style.marginRight = 12;
            scoreLabel.style.flexGrow = 1; scoreLabel.style.flexShrink = 1;
            scoreLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            scoreLabel.style.overflow = Overflow.Hidden; scoreLabel.style.whiteSpace = WhiteSpace.NoWrap;
            scoreLabel.style.textOverflow = TextOverflow.Ellipsis;
            ammoLabel = row.Put(Ui.Label("", 26, Bd.Hex("3a5fb0")));
            ammoLabel.style.whiteSpace = WhiteSpace.NoWrap;
            row.Add(Spacer(18));
            speedButton = Ui.Sticker("VITESSE ×1", Bd.Hex("7a5fc0"), 20, () => { SetFast(!fast); speedToggled?.Invoke(fast); });
            Tip(speedButton, "Accélérer les animations et les dés (V)");
            row.Add(speedButton);
            row.Add(Spacer(10));
            // Musique coupable en pleine partie, comme sur l'écran de démarrage (touche M).
            musicButton = Ui.Sticker("MUSIQUE", Bd.Hex("7a5fc0"), 20, () =>
            {
                GameConfig.MusicOn = !GameConfig.MusicOn;
                SetMusic(GameConfig.MusicOn);
                Sound.RefreshSettings();
            });
            Tip(musicButton, "Couper ou remettre la musique (M)");
            row.Add(musicButton);
            SetMusic(GameConfig.MusicOn);
            row.Add(Spacer(10));
            var save = Ui.Sticker("SAUVER", Bd.Hex("2f7fe6"), 20, () => savePressed?.Invoke());
            Tip(save, "Sauvegarder la partie (F5)");
            row.Add(save);
            row.Add(Spacer(10));
            var helpBtn = Ui.Sticker("?", Bd.Hex("2f9e8f"), 22, ToggleHelp);
            Tip(helpBtn, "Comment jouer (F1)");
            row.Add(helpBtn);
            row.Add(Spacer(10));
            // Un premier clic demande confirmation : la partie en cours serait perdue.
            Button menu = null;
            menu = Ui.Sticker("MENU", Bd.Hex("6b6b6b"), 20, () =>
            {
                if (menu.text == "QUITTER\u00a0?") { menuPressed?.Invoke(); return; }
                menu.text = "QUITTER\u00a0?";
                Ui.SetColor(menu, Bd.Hex("b05050"));
                menu.schedule.Execute(() => { menu.text = "MENU"; Ui.SetColor(menu, Bd.Hex("6b6b6b")); }).StartingIn(3000);
            });
            Tip(menu, "Quitter la partie (deux clics)");
            row.Add(menu);
            row.Add(Spacer(10));
            // Seul le résumé des scores se tasse : le reste de la barre garde sa taille, sur une ligne.
            foreach (var child in row.Children())
                if (child != scoreLabel) { child.style.flexShrink = 0; child.style.whiteSpace = WhiteSpace.NoWrap; }
        }

        static VisualElement Spacer(float w) { var e = new VisualElement { pickingMode = PickingMode.Ignore }; e.style.width = w; e.style.flexShrink = 0; return e; }

        void BuildRoster()
        {
            roster = Ui.Column();
            roster.style.position = Position.Absolute;
            roster.style.left = 12; roster.style.top = 84;
            root.Add(roster);
        }

        void BuildBottom()
        {
            var bottom = Ui.Row();
            bottom.style.position = Position.Absolute;
            bottom.style.left = 12; bottom.style.right = 12; bottom.style.bottom = 12; bottom.style.height = 220;
            root.Add(bottom);

            // Fiche de l'élève : photo d'identité, moral, points d'action cochés.
            card = Ui.Paper(12);
            card.style.width = 520; card.style.flexShrink = 0;
            card.pickingMode = PickingMode.Position;
            bottom.Add(card);
            var cardRow = Ui.Row();
            cardRow.style.alignItems = Align.Center;
            cardRow.style.flexGrow = 1;
            card.Add(cardRow);
            var photo = Ui.Flat(Bd.Hex("f7f3ea"), 8, 4, 3);
            photo.style.paddingBottom = 20;
            photo.style.rotate = new Rotate(-0.04f * Mathf.Rad2Deg);
            photo.style.flexShrink = 0;
            cardRow.Add(photo);
            portrait = photo.Put(new VisualElement { pickingMode = PickingMode.Ignore });
            portrait.style.width = 132; portrait.style.height = 132;
            portrait.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            cardRow.Add(Spacer(14));
            var col = Ui.Column();
            col.style.flexGrow = 1; col.style.flexShrink = 1;
            cardRow.Add(col);
            nameLabel = col.Put(Ui.Label("", 38, Bd.Ink, true));
            var moralRow = Ui.Row();
            moralRow.style.alignItems = Align.Center;
            col.Add(moralRow);
            moralRow.Add(Ui.Label("MORAL", 22, Bd.Red, true));
            moralRow.Add(Spacer(8));
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.style.flexGrow = 1; bar.style.height = 22;
            bar.style.backgroundColor = Color.white;
            Ui.Border(bar, 3, Bd.Ink, 5);
            bar.style.overflow = Overflow.Hidden;
            moralRow.Add(bar);
            moralFill = bar.Put(new VisualElement { pickingMode = PickingMode.Ignore });
            moralFill.style.height = Length.Percent(100);
            moralFill.style.backgroundColor = Bd.Red;
            moralRow.Add(Spacer(8));
            moralLabel = moralRow.Put(Ui.Label("", 24, Bd.Ink, true));
            var apRow = Ui.Row();
            apRow.style.alignItems = Align.Center;
            apRow.style.marginTop = 2;
            col.Add(apRow);
            apRow.Add(Ui.Label("PA", 22, Bd.Hex("3a5fb0"), true));
            apRow.Add(Spacer(8));
            apBox = apRow.Put(Ui.Row());
            infoLabel = col.Put(Ui.Label("", 22));
            bottom.Add(Spacer(14));

            // Plateau de dés : les jets défilent dedans sans pousser le reste de l'interface.
            var tray = Ui.Paper(12);
            tray.style.flexGrow = 1; tray.style.flexShrink = 1;
            tray.style.overflow = Overflow.Hidden;
            tray.pickingMode = PickingMode.Position;
            bottom.Add(tray);
            dice = new DiceTray(this);
            tray.Add(dice.box);
            dice.AddText("Plateau de dés : chaque jet du livret roule ici.", 22, Bd.Hex("8a8a8a"));
            bottom.Add(Spacer(14));

            // Journal et actions.
            var right = Ui.Column();
            right.style.width = 430; right.style.flexShrink = 0;
            bottom.Add(right);
            var logPanel = Ui.Paper(5);
            logPanel.style.flexGrow = 1; logPanel.style.flexBasis = 0; logPanel.style.minHeight = 0;
            logPanel.style.overflow = Overflow.Hidden; // le journal défile dans son cadre sans le déborder
            logPanel.pickingMode = PickingMode.Position;
            right.Add(logPanel);
            log = new ScrollView(ScrollViewMode.Vertical) { pickingMode = PickingMode.Ignore };
            log.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            log.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            log.style.flexGrow = 1; log.style.minHeight = 0;
            logPanel.Add(log);
            var buttons = Ui.Row();
            buttons.style.marginTop = 6;
            right.Add(buttons);
            waterButton = Ui.Sticker("ARROSER", Bd.Hex("2f7fe6"), 20, () => { SetWatering(!watering); wateringToggled?.Invoke(watering); });
            Tip(waterButton, "Au contact d'un robinet : portée 5, dégâts 1D (R)");
            buttons.Add(waterButton);
            buttons.Add(Spacer(8));
            projectButton = Ui.Sticker("PROJETER", Bd.Hex("c2571a"), 20, () => projectPressed?.Invoke());
            Tip(projectButton, "Tous ensemble au contact d'un ennemi près d'un bac ou d'un chariot : dans le plat du jour ! Clic pour savoir ce qu'il manque (P)");
            buttons.Add(projectButton);
            foreach (var (dir, tip) in new[] { (-1, "Tourner la vue à gauche (Q)"), (1, "Tourner la vue à droite (E)") })
            {
                buttons.Add(Spacer(8));
                var rot = Ui.Sticker("", Bd.Hex("6b6b6b"), 22, () => rotatePressed?.Invoke(dir));
                rot.style.width = 48; rot.style.paddingLeft = rot.style.paddingRight = 0;
                var icon = rot.Put(new VisualElement { pickingMode = PickingMode.Ignore });
                Ui.Fill(icon);
                int d = dir;
                icon.generateVisualContent += ctx => DrawRotate(ctx, icon.contentRect, d);
                Tip(rot, tip);
                buttons.Add(rot);
            }
            endButton = Ui.Sticker("FIN DE TOUR !", Bd.Red, 40, () => endTurnPressed?.Invoke());
            Tip(endButton, "Entrée");
            endButton.style.height = 62; endButton.style.marginTop = 6; // plus bas : le journal garde cinq lignes
            endButton.style.rotate = new Rotate(-0.02f * Mathf.Rad2Deg);
            right.Add(endButton);
        }

        /// Flèche tournante dessinée (les polices du jeu n'ont pas ce signe).
        static void DrawRotate(MeshGenerationContext ctx, Rect r, int direction)
        {
            var p = ctx.painter2D;
            var c = r.center;
            float rad = Mathf.Min(r.width, r.height) * 0.24f;
            float from = -200f * Mathf.Deg2Rad, to = 35f * Mathf.Deg2Rad;
            Vector2 Pt(Vector2 v) => direction < 0 ? new Vector2(2 * c.x - v.x, v.y) : v;
            p.strokeColor = Color.white; p.lineWidth = 3.5f; p.lineCap = LineCap.Round;
            p.BeginPath();
            for (int i = 0; i <= 20; i++)
            {
                float a = Mathf.Lerp(from, to, i / 20f);
                var v = Pt(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad);
                if (i == 0) p.MoveTo(v); else p.LineTo(v);
            }
            p.Stroke();
            var tip = c + new Vector2(Mathf.Cos(to), Mathf.Sin(to)) * rad;
            var along = new Vector2(-Mathf.Sin(to), Mathf.Cos(to));
            var outv = new Vector2(Mathf.Cos(to), Mathf.Sin(to));
            p.fillColor = Color.white;
            p.BeginPath();
            p.MoveTo(Pt(tip + along * 10f)); p.LineTo(Pt(tip - outv * 8f - along * 2f)); p.LineTo(Pt(tip + outv * 8f - along * 2f));
            p.ClosePath();
            p.Fill();
        }

        void BuildHint()
        {
            hint = Ui.Label("", 26);
            hint.style.backgroundColor = Bd.Hex("fffbea");
            Ui.Border(hint, 3, Bd.Ink, 6);
            Ui.Pad(hint, 16, 2, 16, 2);
            hint.style.position = Position.Absolute;
            hint.style.bottom = 250;
            hint.style.alignSelf = Align.Center;
            hint.style.maxWidth = 1500;
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            var holder = Ui.Row();
            Ui.Fill(holder);
            holder.style.justifyContent = Justify.Center;
            holder.Add(hint);
            root.Add(holder);
            Ui.Show(hint, false);
        }

        void BuildHelp()
        {
            help = new VisualElement();
            Ui.Fill(help);
            help.style.backgroundColor = new Color(0, 0, 0, 0.55f);
            help.style.alignItems = Align.Center; help.style.justifyContent = Justify.Center;
            help.RegisterCallback<PointerDownEvent>(_ => ToggleHelp());
            root.Add(help);
            var sheet = Ui.Paper(28);
            sheet.style.width = 1180;
            help.Add(sheet);
            sheet.Add(Ui.Label("COMMENT JOUER", 54, Bd.Red, true));
            var data = GameData.LoadDefault();
            var rules = data.rules;
            var ap = rules.O("points_action");
            var req = rules.O("projection_eleves_requis");
            var lines = new[]
            {
                $"But : être la dernière bande dans la cantine. À la sonnerie (tour {rules.I("tours_max")}), la bande qui a le plus chahuté les autres (moral qu'elle leur a fait perdre) gagne.",
                $"Clic sur un de tes élèves pour le choisir (ou Tab), clic sur une case verte pour y aller : {ap.I("deplacement")} PA par case, {ap.I("par_tour")} PA par tour. Cases rouges : à portée d'un prof ou du cuisinier.",
                $"Clic sur un adversaire pour lui lancer ce qui te tombe sous la main : {ap.I("tir")} PA, une fois par tour. Deux dés désignent le projectile.",
                "Pour toucher, les dés de dextérité doivent atteindre la distance + la difficulté (CX) du projectile. Plus tu es près, mieux c'est.",
                "Munitions : au contact d'une table (tours 1 à 4), puis seulement des bacs et des chariots de la cuisine. On garde une munition en poche.",
                "Moral à zéro : l'élève est saturé et file vers la sortie. Un tir raté retombe sur un voisin.",
                "Les profs entrent par une porte tirée au dé. À la fin de chaque tour complet, ils avancent de 4 cases vers l'élève le plus proche et l'attrapent au contact : tiens-toi à plus de 5 cases, ou sature-les (30 de moral).",
                "Le cuisinier défend sa cuisine, lui aussi en fin de tour : il tire et plonge les imprudents dans le plat du jour.",
                "Neutre touché : sur 1 il te rejoint, sur 6 il devient berserk, sinon il s'enfuit.",
                $"Clic sur une table au contact pour grimper dessus (tout le tour). Chariot : clic dessus depuis une case voisine, puis clic sur une case jaune ({rules.I("chariot_cases_max")} cases max, {ap.I("pousser_chariot")} PA, pas de tir ensuite).",
                $"Projeter : {req.I("eleve")} de ta bande au contact d'un ennemi qui est à {rules.I("distance_max_bac")} cases au plus d'un bac ou d'un chariot, puis P ou PROJETER ({ap.I("projection")} PA chacun, 1 à {rules.O("jets").I("projection_max")} sur 1D6). Pousse un chariot près de lui pour y arriver !",
                "Caméra : clic droit pour tourner (glisser en haut ou en bas pour l'incliner, ou Page préc. et Page suiv.), Q et E par crans, molette pour zoomer, flèches ou clic molette pour se déplacer.",
                "Entrée : fin du tour.  R : arroser au robinet.  P : projeter.  V : vitesse.  M : musique.  F5 : sauvegarder.  Espace : accélérer le tour des autres.  Échap : désélectionner.",
            };
            foreach (var line in lines)
            {
                var l = sheet.Put(Ui.Label("•  " + line, 25));
                l.style.marginTop = 6;
            }
            var close = sheet.Put(Ui.Label("Clique pour fermer", 22, Bd.Hex("7a7a7a")));
            close.style.marginTop = 6;
            Ui.Show(help, false);
        }

        // --- Mise à jour ------------------------------------------------------------------

        public void SetStatus(GameState state, bool humanTurn)
        {
            turnLabel.text = $"TOUR {Mathf.Min(state.turn, state.MaxTurns())} / {state.MaxTurns()}";
            var col = Bd.TeamColor(state.currentTeam);
            teamLabel.text = Bd.TeamName(state.currentTeam).ToUpperInvariant() + (humanTurn ? "" : " (ORDI)");
            teamLabel.style.color = col.Darken(0.15f);
            teamDot.style.backgroundColor = col;
            int left = state.Option("tours_munitions_tables") - state.turn + 1;
            if (state.TablesHaveAmmo())
            {
                ammoLabel.text = $"Tables garnies : encore {left} tour{(left > 1 ? "s" : "")}";
                ammoLabel.style.color = Bd.Hex("3a5fb0");
            }
            else
            {
                ammoLabel.text = "Tables vides : bacs et chariots !";
                ammoLabel.style.color = Bd.Red;
            }
            var parts = new List<string>();
            for (int t = 0; t < state.teamCount; t++)
            {
                string name = Bd.TeamNames[t];
                parts.Add($"{char.ToUpperInvariant(name[0]) + name.Substring(1)} {state.StudentsLeft(t).Count} él. · moral {state.TeamMoral(t)} · chahut {(state.chahut.TryGetValue(t, out var ch) ? ch : 0)}");
            }
            scoreLabel.text = Ui.Fr(string.Join("   |   ", parts));
            ammoLabel.text = Ui.Fr(ammoLabel.text);
            endButton.SetEnabled(humanTurn);
        }

        /// `playing` : nom de la bande qui joue quand ce n'est pas au joueur (ordinateur, profs).
        public void SetUnit(Unit u, int maxAp, GameState state, string playing = "")
        {
            if (u == null)
            {
                card.style.opacity = 0.55f;
                portrait.style.backgroundImage = null;
                nameLabel.text = playing == "" ? "Choisis un élève" : playing.ToUpperInvariant() + " JOUE…";
                nameLabel.style.color = Bd.Ink;
                moralFill.style.width = 0;
                moralLabel.text = "";
                infoLabel.text = Ui.Fr(playing == "" ? "Clique sur un de tes pions, ou appuie sur Tab." : "Regarde bien : ton tour arrive.");
                FillAp(0, 0);
                return;
            }
            card.style.opacity = 1f;
            portrait.style.backgroundImage = Art.Portrait(u);
            nameLabel.text = u.kind != Kind.Neutral ? u.name.ToUpperInvariant() : (u.rallied ? "NEUTRE RALLIÉ" : "NEUTRE");
            nameLabel.style.color = u.team >= 0 ? Bd.TeamColor(u.team).Darken(0.2f) : Bd.Ink;
            moralFill.style.width = Length.Percent(100f * Mathf.Clamp01(u.moral / (float)Mathf.Max(1, u.maxMoral)));
            moralLabel.text = $"{u.moral} / {u.maxMoral}";
            var lines = new List<string> { "Dextérité : " + u.dexD6 + "D" + (u.dexBonus > 0 ? "+" + u.dexBonus : "") };
            if (u.IsControllable)
            {
                FillAp(u.ap, maxAp);
                if (u.hasShot) lines.Add("Tir : déjà fait ce tour");
                else if (u.loaded) lines.Add("Tir : prêt (munition en main)");
                else lines.Add("Tir : pas de munition !");
                if (u.onTable) lines.Add($"Debout sur la table (tour {u.turnsOnTable + 1} sur 2)");
            }
            else
            {
                FillAp(0, 0);
                switch (u.kind)
                {
                    case Kind.Teacher: lines.Add($"Attrape l'élève le plus proche (1 à {state.data.RollThreshold("capture_max")} sur 1D)"); break;
                    case Kind.Cook: lines.Add("Défend sa cuisine : tire et plonge dans le plat du jour"); break;
                    case Kind.Neutral: lines.Add(u.status == Status.Berserk ? "Berserk : tire sur tout le monde !" : "Mange tranquillement… pour l'instant"); break;
                    case Kind.Student: lines.Add("Élève de la " + Bd.TeamName(u.team).ToLowerInvariant()); break;
                }
            }
            infoLabel.text = Ui.Fr(string.Join("\n", lines));
        }

        void FillAp(int ap, int maxAp)
        {
            apBox.Clear();
            for (int i = 0; i < maxAp; i++)
            {
                var b = new VisualElement { pickingMode = PickingMode.Ignore };
                b.style.width = 19; b.style.height = 22; b.style.marginRight = 2;
                b.style.backgroundColor = i < ap ? Bd.Hex("3a5fb0") : new Color(1, 1, 1, 0.6f);
                Ui.Border(b, 2, Bd.Ink, 3);
                apBox.Add(b);
            }
        }

        /// Vignettes de la bande, à gauche : un clic choisit l'élève.
        public void SetRoster(List<Unit> units, Unit selected)
        {
            roster.Clear();
            foreach (var u in units)
            {
                bool active = u.IsControllable;
                var col = Bd.TeamColor(u.team);
                bool sel = u == selected;
                var b = new VisualElement();
                b.style.width = 96; b.style.height = 86; b.style.marginBottom = 6;
                var bg = sel ? Bd.Yellow : Bd.Paper;
                b.style.backgroundColor = bg;
                Ui.Border(b, sel ? 4 : 3, sel ? Bd.Ink : col.Darken(0.2f), 8);
                int id = u.id;
                if (active)
                {
                    b.RegisterCallback<PointerEnterEvent>(_ => b.style.backgroundColor = bg.Lighten(0.3f));
                    b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = bg);
                    b.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0) unitPicked?.Invoke(id); });
                }
                Tip(b, $"{u.name} : moral {u.moral} / {u.maxMoral}, {u.ap} PA");
                var face = b.Put(new VisualElement { pickingMode = PickingMode.Ignore });
                face.style.position = Position.Absolute;
                face.style.left = 6; face.style.top = 4; face.style.right = 6; face.style.bottom = 18;
                face.style.backgroundImage = Art.Portrait(u);
                face.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
                var bar = b.Put(new VisualElement { pickingMode = PickingMode.Ignore });
                bar.style.position = Position.Absolute;
                bar.style.left = 8; bar.style.right = 8; bar.style.bottom = 6; bar.style.height = 10;
                bar.style.backgroundColor = Bd.Ink;
                Ui.Border(bar, 0, Bd.Ink, 3);
                var fill = bar.Put(new VisualElement { pickingMode = PickingMode.Ignore });
                fill.style.height = Length.Percent(100);
                fill.style.width = Length.Percent(100f * Mathf.Clamp01(u.moral / (float)Mathf.Max(1, u.maxMoral)));
                fill.style.backgroundColor = Bd.Red;
                Ui.Border(fill, 0, Bd.Ink, 3);
                if (!active)
                {
                    face.style.unityBackgroundImageTintColor = new Color(0.45f, 0.45f, 0.45f, 0.8f);
                    var tag = Ui.Label(u.status == Status.Captured ? "PRIS" : "SORTI", 24, Bd.Red, true);
                    Ui.Outline(tag, 2f, Color.white);
                    tag.style.position = Position.Absolute;
                    tag.style.left = 0; tag.style.right = 0; tag.style.top = 26;
                    tag.style.unityTextAlign = TextAnchor.MiddleCenter;
                    tag.style.rotate = new Rotate(-0.2f * Mathf.Rad2Deg);
                    b.Add(tag);
                }
                else if (u.ap <= 0 || (u.hasShot && u.ap < 1)) face.style.unityBackgroundImageTintColor = new Color(0.75f, 0.75f, 0.75f);
                else if (!u.hasShot)
                {
                    // Pastille : cet élève peut encore tirer.
                    var dot = b.Put(new VisualElement { pickingMode = PickingMode.Ignore });
                    dot.style.position = Position.Absolute;
                    dot.style.left = 70; dot.style.top = 2; dot.style.width = 16; dot.style.height = 16;
                    dot.style.backgroundColor = Bd.Hex("5fd34a");
                    Ui.Border(dot, 2, Bd.Ink, 8);
                }
                roster.Add(b);
            }
        }

        string lastHint = "";

        public void SetHint(string text)
        {
            if (Time.unscaledTime < stickyUntil) return; // une explication demandée par le joueur reste lisible quelques secondes
            lastHint = text;
            if (hoverHint == null) ShowHint(text);
        }

        void ShowHint(string text)
        {
            hint.text = Ui.Fr(text ?? "");
            Ui.Show(hint, !string.IsNullOrEmpty(text));
        }

        /// Bulle d'aide qui reste affichée malgré les survols (réponse à un clic du joueur).
        public void ShowNote(string text, float seconds = 6f)
        {
            stickyUntil = 0;
            SetHint(text);
            stickyUntil = Time.unscaledTime + seconds;
        }

        public void ClearNote() => stickyUntil = 0;

        public void SetWatering(bool on) { watering = on; Ui.SetToggled(waterButton, on); }

        public void SetActions(bool canWater, bool canProject, bool humanTurn)
        {
            waterButton.SetEnabled(canWater);
            // PROJETER reste cliquable pendant son tour : s'il n'y a personne à projeter, un clic explique pourquoi.
            projectButton.SetEnabled(humanTurn);
            projectButton.text = canProject ? "PROJETER\u00a0!" : "PROJETER";
            projectReady = canProject;
            Ui.SetColor(projectButton, canProject ? Bd.Hex("c2571a") : Color.Lerp(Bd.Hex("c2571a"), Bd.Hex("9a9a9a"), 0.7f));
            endButton.SetEnabled(humanTurn);
        }

        public void SetMusic(bool on)
        {
            musicButton.text = on ? "MUSIQUE" : "MUSIQUE : NON";
            musicButton.style.opacity = on ? 1f : 0.7f;
            Ui.SetToggled(musicButton, on);
        }

        public void SetFast(bool on)
        {
            fast = on;
            Ui.SetToggled(speedButton, on);
            speedButton.text = on ? "VITESSE ×3" : "VITESSE ×1";
        }

        /// Ligne du journal ; [b]…[/b] met en gras, comme dans la version Godot.
        public void LogLine(string text)
        {
            var l = Ui.Label(text.Replace("[b]", "<b>").Replace("[/b]", "</b>"), 16);
            l.enableRichText = true;
            l.style.flexShrink = 0; // sinon les lignes repliées se chevauchent
            log.Add(l);
            while (log.contentContainer.childCount > 80) log.contentContainer.RemoveAt(0);
            log.schedule.Execute(() => log.scrollOffset = new Vector2(0, float.MaxValue)).StartingIn(20);
        }

        public void ToggleHelp() => Ui.Show(help, !HelpOpen);
        public bool HelpOpen => help.resolvedStyle.display == DisplayStyle.Flex && help.style.display != DisplayStyle.None;

        /// Grand titre qui traverse l'écran (changement de tour, sonnerie). Attend qu'il soit passé.
        public IEnumerator ShowBanner(string text, Color color, string sub = "", float time = 1.1f)
        {
            banner?.RemoveFromHierarchy();
            var holder = Ui.Column();
            Ui.Fill(holder);
            holder.style.alignItems = Align.Center; holder.style.justifyContent = Justify.Center;
            holder.style.paddingBottom = 160;
            banner = holder;
            root.Add(holder);
            var l = holder.Put(Ui.Label(text, 110, color, true));
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            Ui.Outline(l, 5f);
            if (sub != "")
            {
                var s = holder.Put(Ui.Label(sub, 40, Color.white, true));
                s.style.unityTextAlign = TextAnchor.MiddleCenter;
                Ui.Outline(s, 3f);
            }
            for (float t = 0; t < 0.25f; t += Time.unscaledDeltaTime)
            {
                holder.style.opacity = Mathf.Clamp01(t / 0.15f);
                holder.style.translate = new Translate(Mathf.LerpUnclamped(-200, 0, Tween.BackOut(t / 0.25f)), 0);
                yield return null;
            }
            holder.style.opacity = 1; holder.style.translate = new Translate(0, 0);
            yield return Wait(time);
            for (float t = 0; t < 0.25f; t += Time.unscaledDeltaTime) { holder.style.opacity = 1f - t / 0.25f; yield return null; }
            holder.RemoveFromHierarchy();
        }

        /// Attente qui suit la vitesse du jeu (×3, accéléré), comme les minuteries de Godot.
        public static IEnumerator Wait(float seconds) { yield return new WaitForSeconds(Mathf.Max(0.01f, seconds)); }

        VisualElement DimOverlay()
        {
            overlay?.RemoveFromHierarchy();
            var bg = new VisualElement();
            Ui.Fill(bg);
            bg.style.backgroundColor = new Color(0.1f, 0.07f, 0.16f, 0.86f);
            bg.style.alignItems = Align.Center; bg.style.justifyContent = Justify.Center;
            root.Add(bg);
            overlay = bg;
            return bg;
        }

        /// Écran « passe la main » entre deux joueurs sur le même écran. Attend le clic.
        public IEnumerator ShowPassScreen(int team)
        {
            var bg = DimOverlay();
            bg.style.backgroundColor = new Color(0.1f, 0.07f, 0.16f, 1f);
            var t = bg.Put(Ui.Label("PASSE LA MAIN !", 120, Bd.Yellow, true));
            Ui.Outline(t, 5f);
            var s = bg.Put(Ui.Label("Au tour de la " + Bd.TeamName(team).ToLowerInvariant(), 60, Bd.TeamColor(team).Lighten(0.2f), true));
            Ui.Outline(s, 3f);
            s.style.marginTop = 26;
            bool go = false;
            var b = bg.Put(Ui.Sticker("C'EST MOI !", Bd.TeamColor(team), 48, () => go = true));
            b.style.marginTop = 26;
            if (autoPass) yield return new WaitForSecondsRealtime(2.5f);
            else while (!go) yield return null;
            bg.RemoveFromHierarchy();
        }

        /// Bulletin de fin de partie.
        public void ShowGameOver(string title, Color color, string intro, List<int> teams, List<List<string>> rows, string comment, bool campaign = false)
        {
            var bg = DimOverlay();
            var sheet = Ui.Paper(30);
            sheet.style.width = 900;
            bg.Add(sheet);
            sheet.Add(Ui.Label("BULLETIN DE FIN DE SERVICE", 30, Bd.Hex("3a5fb0"), true));
            var t = sheet.Put(Ui.Label(title, 84, color, true));
            Ui.Outline(t, 3f);
            var first = sheet.Put(Ui.Label(intro, 30));
            first.style.marginTop = 10;
            // Le tableau du bulletin : une colonne par bande.
            var grid = Ui.Column();
            grid.style.marginTop = 10;
            sheet.Add(grid);
            var head = Ui.Row();
            grid.Add(head);
            head.Add(Cell("", 28, false, true));
            foreach (var team in teams) { var h = Cell(Bd.TeamName(team), 34, true, false); h.style.color = Bd.TeamColor(team); head.Add(h); }
            foreach (var r in rows)
            {
                var line = Ui.Row();
                grid.Add(line);
                for (int i = 0; i < r.Count; i++) line.Add(Cell(r[i], i == 0 ? 28 : 32, i > 0, i == 0));
            }
            if (comment != "")
            {
                var note = sheet.Put(Ui.Label(comment, 28, Bd.Hex("b3261e")));
                note.style.marginTop = 10;
            }
            var row = Ui.Row();
            row.style.justifyContent = Justify.Center;
            row.style.marginTop = 14;
            sheet.Add(row);
            if (campaign) row.Add(Ui.Sticker("SUITE DE L'ANNÉE", Bd.Red, 40, () => campaignPressed?.Invoke()));
            else row.Add(Ui.Sticker("REJOUER", Bd.Red, 40, () => replayPressed?.Invoke()));
            row.Add(Spacer(20));
            row.Add(Ui.Sticker("MENU", Bd.Hex("6b6b6b"), 40, () => menuPressed?.Invoke()));
            sheet.style.scale = new Scale(Vector3.one * 0.6f);
            sheet.schedule.Execute(() => sheet.style.scale = new Scale(Vector3.one));
            sheet.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("scale") };
            sheet.style.transitionDuration = new List<TimeValue> { new TimeValue(0.3f) };
            sheet.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOutBack) };
        }

        static Label Cell(string text, float size, bool title, bool first)
        {
            var l = Ui.Label(text, size, Bd.Ink, title);
            if (first) l.style.width = 360;
            else { l.style.width = 170; l.style.marginLeft = 36; l.style.unityTextAlign = TextAnchor.MiddleCenter; }
            return l;
        }
    }

    /// Plateau de dés (portage de dice_tray.gd) : tous les jets du livret sont montrés, dé par dé, avant leur effet.
    public sealed class DiceTray
    {
        public const float DieSize = 40f;
        public readonly VisualElement box;
        readonly Hud hud;

        public DiceTray(Hud hud)
        {
            this.hud = hud;
            box = Ui.Column();
            box.style.flexGrow = 1;
        }

        sealed class Die : VisualElement
        {
            public int value = 1;
            public Color color = Color.white, pip = Bd.Ink;
            public float spin;

            public Die()
            {
                pickingMode = PickingMode.Ignore;
                style.width = DieSize; style.height = DieSize; style.flexShrink = 0;
                generateVisualContent += Draw;
            }

            void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                float s = DieSize;
                var c = new Vector2(s / 2f, s / 2f);
                Vector2 R(Vector2 v) { float cs = Mathf.Cos(spin), sn = Mathf.Sin(spin); return c + new Vector2(v.x * cs - v.y * sn, v.x * sn + v.y * cs); }
                float h = s / 2f - 3f, r = 9f;
                p.fillColor = color; p.strokeColor = Bd.Ink; p.lineWidth = 3f;
                p.BeginPath();
                const int seg = 4;
                var corners = new[] { new Vector2(h, -h), new Vector2(h, h), new Vector2(-h, h), new Vector2(-h, -h) };
                var startAngles = new[] { -90f, 0f, 90f, 180f };
                bool first = true;
                for (int k = 0; k < 4; k++)
                {
                    var cc = corners[k] - new Vector2(Mathf.Sign(corners[k].x), Mathf.Sign(corners[k].y)) * r;
                    for (int i = 0; i <= seg; i++)
                    {
                        float a = (startAngles[k] + 90f * i / seg) * Mathf.Deg2Rad;
                        var v = R(cc + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                        if (first) { p.MoveTo(v); first = false; } else p.LineTo(v);
                    }
                }
                p.ClosePath();
                p.Fill(); p.Stroke();
                float d = s * 0.23f;
                var spots = new Dictionary<int, Vector2[]>
                {
                    [1] = new[] { Vector2.zero },
                    [2] = new[] { new Vector2(-d, -d), new Vector2(d, d) },
                    [3] = new[] { new Vector2(-d, -d), Vector2.zero, new Vector2(d, d) },
                    [4] = new[] { new Vector2(-d, -d), new Vector2(d, -d), new Vector2(-d, d), new Vector2(d, d) },
                    [5] = new[] { new Vector2(-d, -d), new Vector2(d, -d), Vector2.zero, new Vector2(-d, d), new Vector2(d, d) },
                    [6] = new[] { new Vector2(-d, -d), new Vector2(d, -d), new Vector2(-d, 0), new Vector2(d, 0), new Vector2(-d, d), new Vector2(d, d) },
                };
                if (!spots.TryGetValue(value, out var pts)) return;
                p.fillColor = pip;
                foreach (var q in pts)
                {
                    p.BeginPath();
                    p.Arc(R(q), s * 0.085f, 0, 360);
                    p.Fill();
                }
            }
        }

        public void Clear() => box.Clear();

        public Label AddText(string text, float size = 22, Color? color = null, bool title = false)
        {
            var l = Ui.Label(text, size, color ?? Bd.Ink, title);
            box.Add(l);
            Trim();
            return l;
        }

        /// Lance des dés à l'écran : ils roulent un instant puis montrent les vraies faces. Attend la fin.
        public IEnumerator Roll(string title, Roll result, string suffix, Color color, float time = 0.45f)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            box.Add(row);
            Trim();
            row.Put(Ui.Label(title, 22)).style.marginRight = 6;
            var dice = new List<Die>();
            foreach (var f in result.faces)
            {
                var die = new Die { color = color, pip = Luminance(color) < 0.5f ? Color.white : Bd.Ink };
                die.style.marginRight = 6;
                row.Add(die);
                dice.Add(die);
            }
            if (result.bonus > 0) row.Put(Ui.Label("+ " + result.bonus, 26, Bd.Ink, true)).style.marginRight = 6;
            if (dice.Count > 0)
            {
                Sound.Play("des", -4f);
                int steps = Mathf.Max(2, (int)(time / 0.05f));
                for (int i = 0; i < steps; i++)
                {
                    foreach (var die in dice)
                    {
                        die.value = UnityEngine.Random.Range(1, 7); // purement visuel : le vrai tirage vient du moteur de règles
                        die.spin = UnityEngine.Random.Range(-0.5f, 0.5f);
                        die.MarkDirtyRepaint();
                    }
                    yield return new WaitForSeconds(0.05f);
                }
                for (int i = 0; i < dice.Count; i++) { dice[i].value = result.faces[i]; dice[i].spin = 0; dice[i].MarkDirtyRepaint(); }
            }
            row.Add(Ui.Label(suffix, 24, Bd.Ink, true));
        }

        static float Luminance(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// Tampon de résultat, comme une appréciation dans un carnet.
        public void Stamp(string text, Color color)
        {
            var l = Ui.Label(text, 34, color, true);
            l.style.rotate = new Rotate(-0.05f * Mathf.Rad2Deg);
            l.style.alignSelf = Align.FlexStart;
            box.Add(l);
            Trim();
            hud.StartCoroutine(StampIn(l));
        }

        static IEnumerator StampIn(Label l)
        {
            for (float t = 0; t < 0.15f; t += Time.deltaTime)
            {
                float k = t / 0.15f;
                l.style.scale = new Scale(Vector3.one * Mathf.Lerp(2.2f, 1f, k * k));
                l.style.opacity = Mathf.Clamp01(t / 0.1f);
                yield return null;
            }
            l.style.scale = new Scale(Vector3.one); l.style.opacity = 1;
        }

        void Trim()
        {
            while (box.childCount > 4) box.RemoveAt(0);
        }
    }
}
