using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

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
    
        /// Finition de l'image : léger vignettage, éclat doux sur les blancs, couleurs un peu plus franches.
        public static void Look(Camera cam)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var go = new GameObject("Finition de l'image");
            go.transform.SetParent(cam.transform, false);
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.24f); vig.smoothness.Override(0.45f); vig.color.Override(new Color(0.16f, 0.09f, 0.2f));
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f); bloom.intensity.Override(0.35f); bloom.scatter.Override(0.6f);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.contrast.Override(6f); ca.saturation.Override(10f);
            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(6f);
            vol.sharedProfile = profile;
        }
    }
}
