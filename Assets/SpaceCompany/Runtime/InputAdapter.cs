using UnityEngine;
#if ENABLE_INPUT_SYSTEM && SC_HAS_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SpaceCompany.Runtime
{
    public enum GameKey
    {
        Pause,
        FasterWarp,
        SlowerWarp,
        PanLeft,
        PanRight,
        PanUp,
        PanDown,
        ZoomIn,
        ZoomOut,
        Cancel,
    }

    /// <summary>
    /// Reads mouse and keyboard through whichever input backend the project has enabled
    /// (the Input System package or the legacy Input Manager).
    /// </summary>
    public static class InputAdapter
    {
        /// <summary>
        /// Set by the interface while the player is typing in a text box, so game hotkeys
        /// (WASD, space, ...) don't fire at the same time.
        /// </summary>
        public static System.Func<bool> KeyboardCaptured;

        private static bool Captured => KeyboardCaptured != null && KeyboardCaptured();

#if ENABLE_INPUT_SYSTEM && SC_HAS_INPUT_SYSTEM
        public static Vector2 MousePosition => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        public static Vector2 MouseDelta => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;

        /// <summary>Scroll in notches: positive is away from the user (zoom in).</summary>
        public static float ScrollNotches
        {
            get
            {
                if (Mouse.current == null) return 0;
                float y = Mouse.current.scroll.ReadValue().y;
                // Windows reports 120 per notch; other platforms report about 1.
                return Mathf.Abs(y) > 20 ? y / 120f : y;
            }
        }

        public static bool DragHeld => Mouse.current != null &&
            (Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed);

        public static bool DragStarted => Mouse.current != null &&
            (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame);

        public static bool ClickReleased => Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame;

        public static bool KeyPressed(GameKey key)
        {
            var kb = Keyboard.current;
            if (kb == null || Captured) return false;
            switch (key)
            {
                case GameKey.Pause: return kb.spaceKey.wasPressedThisFrame;
                case GameKey.FasterWarp: return kb.periodKey.wasPressedThisFrame || kb.rightBracketKey.wasPressedThisFrame;
                case GameKey.SlowerWarp: return kb.commaKey.wasPressedThisFrame || kb.leftBracketKey.wasPressedThisFrame;
                case GameKey.Cancel: return kb.escapeKey.wasPressedThisFrame;
                default: return false;
            }
        }

        public static bool KeyHeld(GameKey key)
        {
            var kb = Keyboard.current;
            if (kb == null || Captured) return false;
            switch (key)
            {
                case GameKey.PanLeft: return kb.aKey.isPressed || kb.leftArrowKey.isPressed;
                case GameKey.PanRight: return kb.dKey.isPressed || kb.rightArrowKey.isPressed;
                case GameKey.PanUp: return kb.wKey.isPressed || kb.upArrowKey.isPressed;
                case GameKey.PanDown: return kb.sKey.isPressed || kb.downArrowKey.isPressed;
                case GameKey.ZoomIn: return kb.eKey.isPressed || kb.equalsKey.isPressed;
                case GameKey.ZoomOut: return kb.qKey.isPressed || kb.minusKey.isPressed;
                default: return false;
            }
        }
#else
        private static Vector2 _lastMousePosition;
        private static int _lastFrame = -1;
        private static Vector2 _delta;

        public static Vector2 MousePosition => Input.mousePosition;

        public static Vector2 MouseDelta
        {
            get
            {
                if (_lastFrame != Time.frameCount)
                {
                    Vector2 current = Input.mousePosition;
                    _delta = _lastFrame < 0 ? Vector2.zero : current - _lastMousePosition;
                    _lastMousePosition = current;
                    _lastFrame = Time.frameCount;
                }
                return _delta;
            }
        }

        public static float ScrollNotches => Input.mouseScrollDelta.y;
        public static bool DragHeld => Input.GetMouseButton(0) || Input.GetMouseButton(1);
        public static bool DragStarted => Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
        public static bool ClickReleased => Input.GetMouseButtonUp(0);

        public static bool KeyPressed(GameKey key)
        {
            if (Captured) return false;
            switch (key)
            {
                case GameKey.Pause: return Input.GetKeyDown(KeyCode.Space);
                case GameKey.FasterWarp: return Input.GetKeyDown(KeyCode.Period) || Input.GetKeyDown(KeyCode.RightBracket);
                case GameKey.SlowerWarp: return Input.GetKeyDown(KeyCode.Comma) || Input.GetKeyDown(KeyCode.LeftBracket);
                case GameKey.Cancel: return Input.GetKeyDown(KeyCode.Escape);
                default: return false;
            }
        }

        public static bool KeyHeld(GameKey key)
        {
            if (Captured) return false;
            switch (key)
            {
                case GameKey.PanLeft: return Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
                case GameKey.PanRight: return Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
                case GameKey.PanUp: return Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
                case GameKey.PanDown: return Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
                case GameKey.ZoomIn: return Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Equals);
                case GameKey.ZoomOut: return Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.Minus);
                default: return false;
            }
        }
#endif
    }
}
