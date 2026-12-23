using System.Collections.Generic;
using UnityEngine;

namespace Cantine.View
{
    /// Charte de la BD (portage de bd.gd) : couleurs, polices, noms des bandes.
    public static class Bd
    {
        public static readonly Color Ink = Hex("1d1d1d");
        public static readonly Color Paper = Hex("fbf6e6");
        public static readonly Color Red = Hex("e23b30");
        public static readonly Color Yellow = Hex("ffd23c");
        public static readonly Color[] TeamColors = { Hex("e8433a"), Hex("2f7fe6"), Hex("36b25a"), Hex("f0a020") };
        public static readonly Color TeacherColor = Hex("8a3fd1");
        public static readonly string[] TeamNames = { "rouge", "bleue", "verte", "jaune" };

        public static Color Hex(string h)
        {
            ColorUtility.TryParseHtmlString("#" + h, out var c);
            return c;
        }

        public static Color TeamColor(int team) => team >= 0 ? TeamColors[team % TeamColors.Length] : Hex("f4efe2");
        public static string TeamName(int team) => "Bande " + TeamNames[team % TeamNames.Length];

        /// Couleurs de Godot : éclaircir et assombrir comme Color.lightened / darkened.
        public static Color Lighten(this Color c, float k) => new Color(c.r + (1 - c.r) * k, c.g + (1 - c.g) * k, c.b + (1 - c.b) * k, c.a);
        public static Color Darken(this Color c, float k) => new Color(c.r * (1 - k), c.g * (1 - k), c.b * (1 - k), c.a);
        public static Color WithAlpha(this Color c, float a) => new Color(c.r, c.g, c.b, a);

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public static Font TitleFont => FontAt("Art/Fonts/Bangers-Regular");
        public static Font HandFont => FontAt("Art/Fonts/PatrickHand-Regular");
        static Font FontAt(string p)
        {
            if (!fonts.TryGetValue(p, out var f)) fonts[p] = f = Resources.Load<Font>(p);
            return f;
        }
    }

    /// Plateau -> monde : une case = 1 m. Le plan (x, y) devient (x, hauteur, -y) : la scène se lit
    /// comme dans le jeu Godot (repère direct), Unity ayant un repère indirect.
    public static class Grid
    {
        public static Vector3 World(Cell c, float h = 0f) => new Vector3(c.x, h, -c.y);
        public static Vector3 World(float x, float y, float h = 0f) => new Vector3(x, h, -y);
        public static Vector3 Dir(Vector2 d) => new Vector3(d.x, 0, -d.y);
        public static Vector2 Board(Vector3 w) => new Vector2(w.x, -w.z);
        public static Cell CellAt(Vector3 w) => new Cell(Mathf.RoundToInt(w.x), Mathf.RoundToInt(-w.z));
    }
}
