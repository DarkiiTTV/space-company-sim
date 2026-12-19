using System;
using System.Collections.Generic;
using SpaceCompany.Core.Business;
using UnityEngine.UIElements;

namespace SpaceCompany.Runtime.UI
{
    /// <summary>The list of save files, shared by the in-game Save panel and the title screen.</summary>
    public static class SaveList
    {
        /// <summary>Fills a container with one row per save: what it is, when it was made, Load and Delete.</summary>
        /// <param name="onLoad">Called when Load is pressed.</param>
        /// <param name="onDeleted">Called after a save is deleted (Delete asks once more before it deletes).</param>
        public static void Fill(VisualElement container, IReadOnlyList<SaveSlot> slots, Action<SaveSlot> onLoad, Action onDeleted)
        {
            container.Clear();
            if (slots.Count == 0)
            {
                container.Add(Ui.Label("No saved games yet.", "muted", "save-empty"));
                return;
            }
            foreach (var slot in slots)
            {
                var s = slot;
                var row = Ui.Row("save-row");
                var text = Ui.Element("save-text");
                text.Add(Ui.Label(s.Name, "save-name"));
                if (s.IsReadable)
                {
                    var info = s.Summary;
                    string focus = info.PresetId != null ? "" : "  \u00b7  " + CompanyFocusInfo.Get(info.Focus).Name;
                    text.Add(Ui.Label($"{info.CompanyName}{focus}  \u00b7  {info.GameDateUtc:d MMM yyyy}  \u00b7  {Format.Money(info.CashMillions)}",
                        "save-detail"));
                }
                else
                {
                    text.Add(Ui.Label("Can't be read: " + s.Error, "warn"));
                }
                text.Add(Ui.Label("Saved " + When(s.ModifiedUtc), "muted", "save-when"));
                row.Add(text);

                var load = Ui.Button("Load", () => onLoad(s), "btn--small", "save-load");
                load.SetEnabled(s.IsReadable);
                row.Add(load);

                Button delete = null;
                bool armed = false;
                delete = Ui.Button("Delete", () =>
                {
                    if (!armed)
                    {
                        armed = true;
                        delete.text = "Delete for good";
                        delete.AddToClassList("btn--danger");
                        return;
                    }
                    SaveStore.Delete(s);
                    onDeleted();
                }, "btn--small", "save-delete");
                row.Add(delete);
                container.Add(row);
            }
        }

        /// <summary>"today 14:05", "yesterday 09:30" or "3 Jan 2027 18:12", in the player's own time zone.</summary>
        private static string When(DateTime utc)
        {
            var local = utc.ToLocalTime();
            var today = DateTime.Now.Date;
            if (local.Date == today) return "today " + local.ToString("HH:mm");
            if (local.Date == today.AddDays(-1)) return "yesterday " + local.ToString("HH:mm");
            return local.ToString("d MMM yyyy HH:mm");
        }
    }

    /// <summary>Save the running game under a name, or load (or delete) a saved one.</summary>
    public sealed class SavePanel : HudPart
    {
        private readonly TextField _name;
        private readonly Button _save;
        private readonly Label _status;
        private readonly VisualElement _list;
        private bool _dirty = true;

        public SavePanel(PrototypeHud hud) : base(hud, Ui.Element("panel", "center-panel", "saves"))
        {
            Ui.Header(Root, "Save and load", () => Visible = false, Core.Graphics.UiIcon.Save);
            Root.Add(Ui.Label("The game also saves itself to Autosave every game month (at most every two minutes).", "subtitle"));

            var row = Ui.Field(Root, "Save as");
            _name = Ui.TextField(60);
            row.Add(_name);
            _save = Ui.Button("Save", Save, "btn--primary", "save-button");
            row.Add(_save);
            _status = Ui.Label("", "muted", "save-status");
            Root.Add(_status);

            Root.Add(Ui.Label("SAVED GAMES", "section"));
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("save-list");
            _list = Ui.Element();
            scroll.Add(_list);
            Root.Add(scroll);
            Root.Add(Ui.Label("Loading a save replaces the game you're playing; anything since your last save is lost.", "muted", "save-hint"));
            Visible = false;
        }

        public override bool Visible
        {
            get => base.Visible;
            set
            {
                if (value && !base.Visible)
                {
                    _dirty = true;
                    Ui.SetText(_status, "");
                    _name.SetValueWithoutNotify(DefaultName());
                }
                base.Visible = value;
            }
        }

        private string DefaultName()
        {
            string last = Game.SaveName;
            if (!string.IsNullOrEmpty(last) && last != SaveStore.AutosaveName) return last;
            return Game.Company.Name;
        }

        private void Save()
        {
            string name = _name.value?.Trim();
            bool replacing = !string.IsNullOrEmpty(name) && SaveStore.Exists(name);
            string error = Game.SaveGameAs(name);
            Ui.SetText(_status, error ?? (replacing ? $"Saved over \u201c{name}\u201d." : $"Saved as \u201c{name}\u201d."));
            Ui.SetClass(_status, "warn", error != null);
            _dirty = true;
        }

        private void Load(SaveSlot slot)
        {
            string error = Game.LoadGame(slot);
            if (error != null)
            {
                Ui.SetText(_status, error);
                Ui.SetClass(_status, "warn", true);
            }
        }

        public override void Refresh()
        {
            if (!Visible) return;
            _save.SetEnabled(!string.IsNullOrWhiteSpace(_name.value));
            if (!_dirty) return;
            _dirty = false;
            SaveList.Fill(_list, SaveStore.List(), Load, () => _dirty = true);
        }
    }
}
