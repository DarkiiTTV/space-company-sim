using System.Collections.Generic;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>
    /// Collects the screen rectangles drawn by IMGUI panels and windows each frame, so the globe
    /// camera and selection can ignore clicks and drags that start on the interface.
    /// </summary>
    public static class HudRegistry
    {
        private static readonly List<Rect> Current = new List<Rect>();
        private static readonly List<Rect> Previous = new List<Rect>();
        private static int _frame = -1;

        /// <summary>Registers a rect in IMGUI coordinates (top-left origin).</summary>
        public static void Register(Rect guiRect)
        {
            if (Time.frameCount != _frame)
            {
                Previous.Clear();
                Previous.AddRange(Current);
                Current.Clear();
                _frame = Time.frameCount;
            }
            Current.Add(guiRect);
        }

        /// <summary>Screen position uses Unity's bottom-left origin.</summary>
        public static bool IsPointerOver(Vector2 screenPosition)
        {
            var p = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
            foreach (var r in Current) if (r.Contains(p)) return true;
            foreach (var r in Previous) if (r.Contains(p)) return true;
            return false;
        }
    }

    /// <summary>Shared IMGUI styles.</summary>
    public static class HudStyles
    {
        private static GUIStyle _title, _label, _small, _warning, _good;

        public static GUIStyle Title => _title ?? (_title = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold });
        public static GUIStyle Label => _label ?? (_label = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true });

        public static GUIStyle Small
        {
            get
            {
                if (_small != null) return _small;
                _small = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
                _small.normal.textColor = new Color(0.8f, 0.82f, 0.86f);
                return _small;
            }
        }

        public static GUIStyle Warning
        {
            get
            {
                if (_warning != null) return _warning;
                _warning = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
                _warning.normal.textColor = new Color(1f, 0.7f, 0.4f);
                return _warning;
            }
        }

        public static GUIStyle Good
        {
            get
            {
                if (_good != null) return _good;
                _good = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
                _good.normal.textColor = new Color(0.55f, 1f, 0.6f);
                return _good;
            }
        }

        public static string Tonnes(double kg) => kg <= 0 ? "none" : (kg >= 10_000 ? $"{kg / 1000:N1} t" : $"{kg:N0} kg");
        public static string Money(double millions) => millions >= 1000 ? $"${millions / 1000:N2}B" : $"${millions:N1}M";

        public static string Duration(double seconds)
        {
            var t = System.TimeSpan.FromSeconds(seconds);
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours} h {t.Minutes:D2} min";
            return t.TotalMinutes >= 1 ? $"{t.Minutes} min {t.Seconds:D2} s" : $"{t.Seconds} s";
        }
    }
}
