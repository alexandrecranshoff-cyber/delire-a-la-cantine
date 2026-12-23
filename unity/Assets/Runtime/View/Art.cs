using System.Collections.Generic;
using UnityEngine;

namespace Cantine.View
{
    /// Accès aux images, sons et apparences (portage de game_assets.gd). Les fichiers viennent du dépôt
    /// (assets/hd), copiés sous Resources/Art par l'outil de synchronisation.
    public static class Art
    {
        static readonly Dictionary<string, Object> cache = new Dictionary<string, Object>();

        static T Load<T>(string path) where T : Object
        {
            if (!cache.TryGetValue(path, out var o)) cache[path] = o = Resources.Load<T>(path);
            return o as T;
        }

        static string Strip(string name) => name.EndsWith(".png") || name.EndsWith(".wav") || name.EndsWith(".ogg") ? name.Substring(0, name.Length - 4) : name;

        public static Texture2D Texture(string family, string name) => Load<Texture2D>("Art/" + family + "/" + Strip(name));
        public static AudioClip Sound(string name) => Load<AudioClip>("Art/Sfx/" + Strip(name));
        public static AudioClip Music(string name) => Load<AudioClip>("Art/Music/" + Strip(name));
        public static GameObject Character(string image) => Load<GameObject>("Characters/" + image);

        static JObj look, pawnMeta, habits;

        /// Apparence d'un pion : image, taille (m) ; chariots à part.
        public sealed class Look { public string image; public float height; public bool cart; }

        public static Look LookFor(Unit u)
        {
            if (look == null)
            {
                look = GameData.ReadJson("apparence.json");
                habits = GameData.ReadJson("habits.json").O("personnages");
            }
            JObj e;
            switch (u.kind)
            {
                case Kind.Student: e = look.O("eleves").ContainsKey(u.name) ? look.O("eleves").O(u.name) : (JObj)look.A("neutres")[0]; break;
                case Kind.Teacher: e = look.O("autres").O("prof"); break;
                case Kind.Cook: e = look.O("autres").O("cuisinier"); break;
                case Kind.Neutral: var v = look.A("neutres"); e = (JObj)v[u.id % v.Count]; break;
                default: return new Look { image = look.O("chariots").S("image"), height = (float)look.O("chariots").D("taille"), cart = true };
            }
            return new Look { image = e.S("image"), height = (float)e.D("taille") };
        }

        /// Le personnage a-t-il des habits repeints à la couleur de sa bande (data/habits.json) ?
        public static bool HasClothes(string image) { if (habits == null) LookFor(new Unit()); return habits.ContainsKey(image); }

        public static Texture2D Portrait(Unit u) => u.kind == Kind.Cart ? Texture("Props", "chariot") : Texture("Portraits", LookFor(u).image);
    }
}
