using System.Collections.Generic;
using Cantine.Ui;
using UnityEngine;

namespace Cantine.View
{
    /// Musique et bruitages (portage de sound.gd). Un seul exemplaire, qui survit aux changements d'écran.
    public sealed class Sound : MonoBehaviour
    {
        static Sound instance;
        AudioSource music, ambience;
        readonly List<AudioSource> pool = new List<AudioSource>();
        string currentMusic = "";

        static Sound Get()
        {
            if (instance != null) return instance;
            var go = new GameObject("Sons");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Sound>();
            instance.music = go.AddComponent<AudioSource>();
            instance.music.loop = true;
            instance.music.volume = Db(-12f);
            instance.ambience = go.AddComponent<AudioSource>();
            instance.ambience.loop = true;
            instance.ambience.volume = Db(-22f);
            for (int i = 0; i < 8; i++) instance.pool.Add(go.AddComponent<AudioSource>());
            foreach (var s in instance.pool) s.playOnAwake = false;
            if (Object.FindAnyObjectByType<AudioListener>() == null) go.AddComponent<AudioListener>();
            return instance;
        }

        static float Db(float db) => Mathf.Pow(10f, db / 20f);

        public static void Play(string name, float volumeDb = 0f, float pitch = 1f)
        {
            if (!GameConfig.SoundOn) return;
            var clip = Art.Sound(name);
            if (clip == null) return;
            var s = Get();
            foreach (var p in s.pool)
                if (!p.isPlaying)
                {
                    p.clip = clip;
                    p.volume = Db(volumeDb);
                    // La vitesse des animations (×3) ne doit pas changer la hauteur des sons.
                    p.pitch = pitch * Random.Range(0.94f, 1.06f);
                    p.Play();
                    return;
                }
        }

        public static void Music(string name)
        {
            var s = Get();
            if (name == s.currentMusic) return;
            s.currentMusic = name;
            s.music.Stop();
            s.music.clip = name != "" ? Art.Music(name) : null;
            if (s.music.clip != null && GameConfig.MusicOn) s.music.Play();
        }

        public static void Ambience(bool on)
        {
            var s = Get();
            if (on && !s.ambience.isPlaying)
            {
                s.ambience.clip = Art.Sound("brouhaha");
                if (s.ambience.clip != null) s.ambience.Play();
                s.ambience.mute = !GameConfig.SoundOn;
            }
            else if (!on) s.ambience.Stop();
        }

        /// Musique coupée : arrêtée pour de bon ; rallumée : elle reprend.
        public static void RefreshSettings()
        {
            var s = Get();
            if (!GameConfig.MusicOn) s.music.Stop();
            else if (s.music.clip != null && !s.music.isPlaying) s.music.Play();
            s.ambience.mute = !GameConfig.SoundOn;
        }
    }
}
