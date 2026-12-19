using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>Small factory helpers for building UI Toolkit elements in code.</summary>
    public static class Ui
    {
        public static Label Label(string text, params string[] classes)
        {
            var label = new Label(text);
            foreach (var c in classes) label.AddToClassList(c);
            return label;
        }

        /// <summary>
        /// A button that never takes keyboard focus, so Space keeps pausing the game instead of
        /// clicking whichever button was pressed last.
        /// </summary>
        public static Button Button(string text, Action onClick, params string[] classes)
        {
            var button = new Button(onClick) { text = text, focusable = false };
            button.AddToClassList("btn");
            foreach (var c in classes) button.AddToClassList(c);
            return button;
        }

        public static VisualElement Element(params string[] classes)
        {
            var e = new VisualElement();
            foreach (var c in classes) e.AddToClassList(c);
            return e;
        }

        /// <summary>A drawn icon. Its size and colour come from the style sheet (width, height, -unity-background-image-tint-color).</summary>
        public static VisualElement Icon(SpaceCompany.Core.Graphics.UiIcon icon, params string[] classes)
        {
            var e = Element(classes);
            e.AddToClassList("icon");
            e.pickingMode = PickingMode.Ignore;
            SetIcon(e, icon);
            return e;
        }

        public static void SetIcon(VisualElement element, SpaceCompany.Core.Graphics.UiIcon icon)
        {
            var texture = IconTextures.Get(icon);
            if (element.style.backgroundImage.value.texture != texture) element.style.backgroundImage = new StyleBackground(texture);
        }

        public static VisualElement Row(params string[] classes)
        {
            var row = Element(classes);
            row.AddToClassList("row");
            return row;
        }

        /// <summary>Title on the left (after the panel's icon, if it has one) and a small close button on the right.</summary>
        public static Label Header(VisualElement parent, string title, Action onClose, SpaceCompany.Core.Graphics.UiIcon? icon = null)
        {
            var row = Element("header-row");
            var titleGroup = Row("header-title");
            if (icon.HasValue)
            {
                var badge = Element("header-icon-badge");
                badge.Add(Icon(icon.Value, "header-icon"));
                titleGroup.Add(badge);
            }
            var label = Label(title, "title");
            titleGroup.Add(label);
            row.Add(titleGroup);
            if (onClose != null) row.Add(Button("\u00d7", onClose, "btn--small", "btn--close"));
            parent.Add(row);
            return label;
        }

        /// <summary>A labelled row ("Engine  [control]") added to a parent. Returns the row.</summary>
        public static VisualElement Field(VisualElement parent, string name)
        {
            var row = Row("field-row");
            row.Add(Label(name, "field-label"));
            parent.Add(row);
            return row;
        }

        /// <summary>Adds a "name ..... value" row to a parent and returns the value label.</summary>
        public static Label Stat(VisualElement parent, string name)
        {
            var row = Element("stat-row");
            row.Add(Label(name, "stat-name"));
            var value = Label("-", "stat-value");
            row.Add(value);
            parent.Add(row);
            return value;
        }

        /// <summary>A one-line text box that lets go of the keyboard on Enter or Esc.</summary>
        public static TextField TextField(int maxLength)
        {
            var field = new TextField { maxLength = maxLength };
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == UnityEngine.KeyCode.Return || e.keyCode == UnityEngine.KeyCode.KeypadEnter
                    || e.keyCode == UnityEngine.KeyCode.Escape)
                {
                    field.Blur();
                }
            });
            return field;
        }

        public static Slider Slider(float min, float max, float value, EventCallback<ChangeEvent<float>> onChange)
        {
            var slider = new Slider(min, max) { focusable = false };
            slider.SetValueWithoutNotify(value);
            slider.RegisterValueChangedCallback(onChange);
            return slider;
        }

        public static DropdownField Dropdown(List<string> choices, int index, EventCallback<ChangeEvent<string>> onChange)
        {
            var dropdown = new DropdownField(choices, index) { focusable = false };
            dropdown.RegisterValueChangedCallback(onChange);
            return dropdown;
        }

        public static Toggle Toggle(string text, bool value, EventCallback<ChangeEvent<bool>> onChange)
        {
            // Text goes after the box (Toggle.text), not in the wide field label on the left.
            var toggle = new Toggle { focusable = false };
            if (!string.IsNullOrEmpty(text)) toggle.text = text;
            toggle.SetValueWithoutNotify(value);
            toggle.RegisterValueChangedCallback(onChange);
            return toggle;
        }

        public static void Show(VisualElement element, bool visible)
        {
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != display) element.style.display = display;
        }

        public static bool IsShown(VisualElement element) => element.style.display != DisplayStyle.None;

        public static void SetClass(VisualElement element, string className, bool on)
        {
            if (on) element.AddToClassList(className);
            else element.RemoveFromClassList(className);
        }

        /// <summary>Sets text only when it changed, to avoid needless re-layout.</summary>
        public static void SetText(TextElement element, string text)
        {
            if (element.text != text) element.text = text;
        }
    }
}
