using System.Collections.Generic;
using SpaceCompany.Core.Graphics;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>A small card under the Music button: off or one of three volumes, and a button for the next piece.</summary>
    public sealed class MusicPanel : HudPart
    {
        /// <summary>The volume steps offered, as the player sees them.</summary>
        public static readonly (string Name, float Volume)[] Levels = { ("Off", 0f), ("Quiet", 0.25f), ("Medium", 0.5f), ("Loud", 0.85f) };

        private readonly List<Button> _buttons = new List<Button>();
        private readonly Label _now;
        private readonly Button _next;
        private int _seenVersion = -1;
        private string _seenKey;

        public MusicPanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "music-panel"))
        {
            Ui.Header(Root, "Music", () => Visible = false, UiIcon.Music);
            Root.Add(Ui.Label("Calm space music, made as you play. Every session sounds a little different.", "subtitle", "music-about"));

            var row = Ui.Row("choice-row", "music-levels");
            foreach (var level in Levels)
            {
                var l = level;
                var button = Ui.Button(l.Name, () => Choose(l.Volume), "choice");
                _buttons.Add(button);
                row.Add(button);
            }
            Root.Add(row);

            var bottom = Ui.Row("music-bottom");
            _now = Ui.Label("", "muted", "music-now");
            bottom.Add(_now);
            _next = Ui.Button("Next piece", () => Game.Music?.NextPiece(), "btn--small");
            bottom.Add(_next);
            Root.Add(bottom);
            Visible = false;
        }

        /// <summary>Which of <see cref="Levels"/> the music is set to now.</summary>
        public static int CurrentLevel(MusicPlayer music)
        {
            if (music == null || !music.On) return 0;
            int best = 1;
            for (int i = 1; i < Levels.Length; i++)
            {
                if (Mathf.Abs(Levels[i].Volume - music.Volume) < Mathf.Abs(Levels[best].Volume - music.Volume)) best = i;
            }
            return best;
        }

        private void Choose(float volume)
        {
            var music = Game.Music;
            if (music == null) return;
            if (volume <= 0)
            {
                music.On = false;
                return;
            }
            music.Volume = volume;
            music.On = true;
        }

        public override void Refresh()
        {
            if (!Visible) return;
            var music = Game.Music;
            int version = music != null ? music.Version : -1;
            string key = music != null ? music.Key : "";
            if (version == _seenVersion && key == _seenKey) return;
            _seenVersion = version;
            _seenKey = key;

            int current = CurrentLevel(music);
            for (int i = 0; i < _buttons.Count; i++) Ui.SetClass(_buttons[i], "btn--active", i == current);
            bool playing = music != null && music.On;
            _next.SetEnabled(playing);
            Ui.SetText(_now, playing && key.Length > 0 ? $"Now drifting in {key}" : "Music is off");
        }
    }
}
