using System;
using Cantine.View;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using TextElement = UnityEngine.UIElements.TextElement;

namespace Cantine.Ui
{
    /// Charte de l'interface (portage de bd.gd) : étiquettes aux polices du jeu, feuilles de cahier,
    /// boutons autocollants. Tout est construit en code avec UI Toolkit, sans fichier de style.
    public static class Ui
    {
        static FontAsset title, hand;
        static PanelSettings settings;

        public static FontAsset TitleFont => title ??= Make(Bd.TitleFont);
        public static FontAsset HandFont => hand ??= Make(Bd.HandFont);

        static FontAsset Make(Font f)
        {
            if (f == null) return null;
            var a = FontAsset.CreateFontAsset(f);
            a.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            return a;
        }

        /// Réglages d'écran communs : l'interface est dessinée pour 1920 × 1080 et suit la taille de la fenêtre.
        public static PanelSettings Settings
        {
            get
            {
                if (settings != null) return settings;
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                settings.referenceResolution = new Vector2Int(1920, 1080);
                settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                settings.match = 0.5f;
                settings.sortingOrder = 10;
                settings.clearColor = false;
                var theme = Resources.Load<ThemeStyleSheet>("Ui/Theme");
                if (theme != null) settings.themeStyleSheet = theme;
                return settings;
            }
        }

        /// Racine plein écran d'un document d'interface.
        public static VisualElement Document(GameObject host, int order = 10)
        {
            var doc = host.AddComponent<UIDocument>();
            var ps = UnityEngine.Object.Instantiate(Settings);
            ps.sortingOrder = order;
            doc.panelSettings = ps;
            var root = doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.flexGrow = 1;
            return root;
        }

        public static T Put<T>(this VisualElement parent, T child) where T : VisualElement { parent.Add(child); return child; }

        public static VisualElement Box(FlexDirection dir = FlexDirection.Column, float gap = 0)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.flexDirection = dir;
            if (gap > 0) e.Gap(gap);
            return e;
        }

        public static VisualElement Row(float gap = 0) => Box(FlexDirection.Row, gap);
        public static VisualElement Column(float gap = 0) => Box(FlexDirection.Column, gap);

        /// Espace entre les enfants (marges posées au moment de l'ajout).
        public static void Gap(this VisualElement e, float gap)
        {
            e.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                bool row = e.resolvedStyle.flexDirection == FlexDirection.Row;
                int i = 0;
                foreach (var c in e.Children())
                {
                    if (row) c.style.marginLeft = i == 0 ? 0 : gap; else c.style.marginTop = i == 0 ? 0 : gap;
                    i++;
                }
            });
        }

        /// Espaces insécables devant la ponctuation double, à la française.
        public static string Fr(string t) => t?.Replace(" :", "\u00a0:").Replace(" !", "\u00a0!").Replace(" ?", "\u00a0?").Replace("« ", "«\u00a0").Replace(" »", "\u00a0»");

        public static Label Label(string text, float size, Color? color = null, bool titleFont = false)
        {
            var l = new Label(Fr(text)) { pickingMode = PickingMode.Ignore };
            Style(l, size, color ?? Bd.Ink, titleFont);
            return l;
        }

        public static void Style(TextElement l, float size, Color color, bool titleFont)
        {
            var f = titleFont ? TitleFont : HandFont;
            if (f != null) l.style.unityFontDefinition = FontDefinition.FromSDFFont(f);
            l.style.fontSize = size;
            l.style.color = color;
            l.style.paddingLeft = l.style.paddingRight = l.style.paddingTop = l.style.paddingBottom = 0;
            l.style.marginLeft = l.style.marginRight = l.style.marginTop = l.style.marginBottom = 0;
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            l.style.whiteSpace = WhiteSpace.Normal;
        }

        public static void Outline(TextElement l, float width, Color? color = null)
        {
            l.style.unityTextOutlineWidth = width;
            l.style.unityTextOutlineColor = color ?? Bd.Ink;
        }

        public static void Border(VisualElement e, float width, Color color, float radius)
        {
            e.style.borderLeftWidth = e.style.borderRightWidth = e.style.borderTopWidth = e.style.borderBottomWidth = width;
            e.style.borderLeftColor = e.style.borderRightColor = e.style.borderTopColor = e.style.borderBottomColor = color;
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
        }

        public static void Pad(VisualElement e, float all) => Pad(e, all, all, all, all);
        public static void Pad(VisualElement e, float l, float t, float r, float b)
        {
            e.style.paddingLeft = l; e.style.paddingTop = t; e.style.paddingRight = r; e.style.paddingBottom = b;
        }

        /// Aplat à l'encre, coins arrondis, ombre portée (les ombres sont un second cadre décalé).
        public static VisualElement Flat(Color color, float margin = 10, float radius = 10, float border = 4, bool shadow = true)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.backgroundColor = color;
            Border(e, border, Bd.Ink, radius);
            Pad(e, margin);
            if (shadow) Shadow(e, radius);
            return e;
        }

        /// Ombre portée sous un panneau : un aplat sombre décalé, dessiné derrière lui.
        public static void Shadow(VisualElement e, float radius)
        {
            e.generateVisualContent += ctx =>
            {
                var r = e.contentRect;
                var p = ctx.painter2D;
                var w = e.layout.width; var h = e.layout.height;
                p.fillColor = new Color(0, 0, 0, 0.35f);
                p.BeginPath();
                RoundRect(p, new Rect(3 - e.resolvedStyle.borderLeftWidth - e.resolvedStyle.paddingLeft, 4 - e.resolvedStyle.borderTopWidth - e.resolvedStyle.paddingTop, w, h), radius);
                p.Fill();
            };
        }

        static void RoundRect(Painter2D p, Rect r, float rad)
        {
            p.MoveTo(new Vector2(r.xMin + rad, r.yMin));
            p.LineTo(new Vector2(r.xMax - rad, r.yMin)); p.ArcTo(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMin + rad), rad);
            p.LineTo(new Vector2(r.xMax, r.yMax - rad)); p.ArcTo(new Vector2(r.xMax, r.yMax), new Vector2(r.xMax - rad, r.yMax), rad);
            p.LineTo(new Vector2(r.xMin + rad, r.yMax)); p.ArcTo(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMax - rad), rad);
            p.LineTo(new Vector2(r.xMin, r.yMin + rad)); p.ArcTo(new Vector2(r.xMin, r.yMin), new Vector2(r.xMin + rad, r.yMin), rad);
            p.ClosePath();
        }

        static Texture2D paper;
        /// Feuille de cahier : papier à carreaux, cadre à l'encre. Le contenu va dans le panneau rendu.
        public static VisualElement Paper(float margin = 14)
        {
            var e = Flat(Bd.Paper, margin, 6, 4);
            paper ??= Art.Texture("Textures", "papier");
            if (paper != null)
            {
                e.style.backgroundImage = paper;
                e.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.Repeat);
                e.style.backgroundSize = new BackgroundSize(paper.width, paper.height);
            }
            return e;
        }

        /// Bouton autocollant : couleur franche, bord à l'encre, s'éclaire au survol, s'enfonce au clic.
        public static Button Sticker(string text, Color color, float size = 26, Action clicked = null, Color? textColor = null)
        {
            var tc = textColor ?? Color.white;
            var b = new Button { text = Fr(text), focusable = false };
            b.ClearClassList();
            Style(b, size, tc, true);
            b.style.unityTextAlign = TextAnchor.MiddleCenter;
            if (tc != Bd.Ink) Outline(b, 1.2f);
            b.style.backgroundColor = color;
            Border(b, 4, Bd.Ink, 12);
            Pad(b, 18, 8, 18, 8);
            Shadow(b, 12);
            b.userData = color;
            bool over = false, down = false, toggled = false;
            void Paint()
            {
                var c = (Color)b.userData;
                if (!b.enabledSelf) c = Color.Lerp(c, Bd.Hex("9a9a9a"), 0.7f);
                else if (down || toggled) c = c.Darken(0.15f);
                else if (over) c = c.Lighten(0.18f);
                b.style.backgroundColor = c;
                b.style.translate = new Translate(0, down ? 2 : 0);
            }
            b.RegisterCallback<PointerEnterEvent>(_ => { over = true; Paint(); });
            b.RegisterCallback<PointerLeaveEvent>(_ => { over = false; down = false; Paint(); });
            b.RegisterCallback<PointerDownEvent>(_ => { down = true; Paint(); }, TrickleDown.TrickleDown);
            b.RegisterCallback<PointerUpEvent>(_ => { down = false; Paint(); }, TrickleDown.TrickleDown);
            b.RegisterCallback<AttachToPanelEvent>(_ => Paint());
            b.schedule.Execute(Paint).Every(150);
            if (clicked != null) b.clicked += clicked;
            toggles.AddOrUpdate(b, on => { toggled = on; Paint(); });
            return b;
        }

        public static void SetColor(Button b, Color c) => b.userData = c;
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, Action<bool>> toggles = new System.Runtime.CompilerServices.ConditionalWeakTable<Button, Action<bool>>();
        public static void SetToggled(Button b, bool on) { if (toggles.TryGetValue(b, out var a)) a(on); }

        public static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        public static void Fill(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = e.style.top = e.style.right = e.style.bottom = 0;
        }
    }
}
