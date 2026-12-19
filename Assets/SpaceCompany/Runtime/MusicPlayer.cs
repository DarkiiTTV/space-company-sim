using System;
using SpaceCompany.Core.Audio;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Plays the generated space music (Core/Audio/AmbientMusic.cs) through a streamed audio clip that never ends.
    /// Volume and on/off are remembered between sessions; changes fade in and out over a couple of seconds.
    /// </summary>
    public sealed class MusicPlayer : MonoBehaviour
    {
        private const string VolumeKey = "SpaceCompany.MusicVolume";
        private const string OnKey = "SpaceCompany.MusicOn";
        private const float FadeSeconds = 2.5f;

        private AudioSource _source;
        private AmbientMusic _music;
        private float _volume = 0.5f;
        private bool _on = true;
        private float _level;

        public static MusicPlayer Create(SpaceCompanyGame game)
        {
            var host = new GameObject("Music");
            host.transform.SetParent(game.transform, false);
            return host.AddComponent<MusicPlayer>();
        }

        /// <summary>Whether music plays. Remembered for next time.</summary>
        public bool On
        {
            get => _on;
            set
            {
                if (_on == value) return;
                _on = value;
                PlayerPrefs.SetInt(OnKey, value ? 1 : 0);
                PlayerPrefs.Save();
                Version++;
            }
        }

        /// <summary>Loudness from 0 to 1. Remembered for next time.</summary>
        public float Volume
        {
            get => _volume;
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Approximately(_volume, value)) return;
                _volume = value;
                PlayerPrefs.SetFloat(VolumeKey, value);
                PlayerPrefs.Save();
                Version++;
            }
        }

        /// <summary>Goes up whenever the settings change, so the interface knows to redraw.</summary>
        public int Version { get; private set; }

        /// <summary>The key the music is in now, such as "D".</summary>
        public string Key => _music != null ? _music.KeyName : "";

        /// <summary>Drifts on to a new key and chord sequence.</summary>
        public void NextPiece() => _music?.NextPiece();

        private void Awake()
        {
            _volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 0.5f));
            _on = PlayerPrefs.GetInt(OnKey, 1) == 1;
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0;
            _source.priority = 0;
            _source.dopplerLevel = 0;
            _source.bypassReverbZones = true;
            _source.volume = 0;
        }

        private void Start()
        {
            // Sound needs a listener; the globe camera normally has one.
            if (FindFirstObjectByType<AudioListener>() == null)
            {
                var cam = Camera.main;
                (cam != null ? cam.gameObject : gameObject).AddComponent<AudioListener>();
            }

            int rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            _music = new AmbientMusic(rate, Environment.TickCount);
            // A minute-long streamed clip set to loop: Unity keeps asking for more, and the music never repeats.
            _source.clip = AudioClip.Create("Space music", rate * 60, 2, rate, true, OnAudioRead);
            if (_on) _source.Play();
        }

        private void OnAudioRead(float[] data)
        {
            var music = _music;
            if (music == null) Array.Clear(data, 0, data.Length);
            else music.Render(data, 2);
        }

        private void Update()
        {
            if (_source == null || _source.clip == null) return;
            float target = _on ? _volume : 0;
            _level = Mathf.MoveTowards(_level, target, Time.unscaledDeltaTime / FadeSeconds);
            _source.volume = _level;

            // Stop asking for samples once faded out, and pick up again when switched back on.
            if (_on && !_source.isPlaying) _source.Play();
            else if (!_on && _level <= 0 && _source.isPlaying) _source.Pause();
        }
    }
}
