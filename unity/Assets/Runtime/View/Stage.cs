using UnityEngine;

namespace Cantine.View
{
    /// Éclairage et lecture des données, communs au jeu et aux captures de contrôle.
    public static class Stage
    {
        /// Les fichiers de data/ sont copiés dans Resources/Data : le jeu les lit comme des TextAsset.
        public static void UseResources()
        {
            GameData.Reader = p =>
            {
                var path = "Data/" + p.Replace(".json", "");
                var t = Resources.Load<TextAsset>(path);
                if (t == null) throw new System.IO.FileNotFoundException(path);
                return t.text;
            };
        }

        /// Soleil de biais et lumière d'ambiance douce, comme dans la version Godot.
        public static Light Light()
        {
            var go = new GameObject("Soleil");
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.85f;
            l.intensity = 1f;
            l.color = Color.white;
            go.transform.rotation = Quaternion.LookRotation(new Vector3(-0.281f, -0.848f, 0.449f));
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.86f, 0.84f, 0.9f) * 0.62f;
            RenderSettings.fog = false;
            return l;
        }
    }
}
