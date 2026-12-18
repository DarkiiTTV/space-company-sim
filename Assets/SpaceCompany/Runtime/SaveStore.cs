using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SpaceCompany.Core.Save;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>A save file on disk, with the facts the load list shows (or why it can't be read).</summary>
    public sealed class SaveSlot
    {
        public SaveSlot(string path, DateTime modifiedUtc, SaveSummary summary, string error)
        {
            Path = path;
            ModifiedUtc = modifiedUtc;
            Summary = summary;
            Error = error;
        }

        public string Path { get; }
        public DateTime ModifiedUtc { get; }
        public SaveSummary Summary { get; }
        public string Error { get; }
        public bool IsReadable => Summary != null;
        public string FileName => System.IO.Path.GetFileNameWithoutExtension(Path);
        public string Name => Summary?.Name ?? FileName;
    }

    /// <summary>
    /// Save files in the player's data folder (on Windows, %USERPROFILE%\AppData\LocalLow\&lt;company&gt;\&lt;product&gt;\Saves).
    /// One JSON file per save, named after it.
    /// </summary>
    public static class SaveStore
    {
        public const string AutosaveName = "Autosave";
        private const string Extension = ".json";

        private static readonly Dictionary<string, SaveSlot> Cache = new Dictionary<string, SaveSlot>();

        public static string Folder => System.IO.Path.Combine(Application.persistentDataPath, "Saves");

        /// <summary>Every save, newest first. Files are only read again when they change.</summary>
        public static List<SaveSlot> List()
        {
            var slots = new List<SaveSlot>();
            if (!Directory.Exists(Folder)) return slots;
            foreach (var path in Directory.GetFiles(Folder, "*" + Extension))
            {
                DateTime modified = File.GetLastWriteTimeUtc(path);
                if (!Cache.TryGetValue(path, out var slot) || slot.ModifiedUtc != modified)
                {
                    try
                    {
                        slot = new SaveSlot(path, modified, SaveGame.ReadSummary(File.ReadAllText(path, Encoding.UTF8)), null);
                    }
                    catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException)
                    {
                        slot = new SaveSlot(path, modified, null, e.Message);
                    }
                    Cache[path] = slot;
                }
                slots.Add(slot);
            }
            return slots.OrderByDescending(s => s.ModifiedUtc).ToList();
        }

        /// <summary>The newest save that can be loaded, or null.</summary>
        public static SaveSlot Latest() => List().FirstOrDefault(s => s.IsReadable);

        /// <summary>Writes a save, replacing any save of the same name.</summary>
        public static void Write(SaveData data)
        {
            Directory.CreateDirectory(Folder);
            string path = PathFor(data.Name);
            string text = SaveGame.Write(data);
            // Write next to it first, so a crash halfway never leaves a broken save behind.
            string temp = path + ".tmp";
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
            Cache.Remove(path);
        }

        /// <summary>Rebuilds the game in a save. Throws <see cref="FormatException"/> if it can't be read.</summary>
        public static SaveData Read(SaveSlot slot) =>
            SaveGame.Read(File.ReadAllText(slot.Path, Encoding.UTF8), Environment.TickCount);

        public static void Delete(SaveSlot slot)
        {
            if (File.Exists(slot.Path)) File.Delete(slot.Path);
            Cache.Remove(slot.Path);
        }

        public static bool Exists(string name) => File.Exists(PathFor(name));

        /// <summary>A file name from a save name: letters, digits, spaces, dashes and underscores.</summary>
        public static string PathFor(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in (name ?? "").Trim())
            {
                sb.Append(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' ? c : '_');
                if (sb.Length >= 60) break;
            }
            string file = sb.ToString().Trim();
            if (file.Length == 0) file = "Save";
            return System.IO.Path.Combine(Folder, file + Extension);
        }
    }
}
