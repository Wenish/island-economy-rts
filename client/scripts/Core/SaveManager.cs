using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Save;

namespace IslandEconomyRTS.Client.Core;

/// <summary>One save file as listed in the Load Game screen. <see cref="Error"/> is set for unreadable or
/// incompatible saves (shown disabled with the reason).</summary>
public sealed record SaveEntry(string Path, string FileName, SaveHeader? Header, DateTime ModifiedUtc, string? Error, bool IsAutosave)
{
    public bool Compatible => Error is null && Header is not null;
    public string DisplayName => Header?.SaveName is { Length: > 0 } n ? n : System.IO.Path.GetFileNameWithoutExtension(FileName);
}

/// <summary>Save games in <c>user://saves/*.iesave</c> via <see cref="SaveGameSerializer"/> (atomic writes:
/// temp file + rename). Saving happens on the main thread between simulation ticks (the driver ticks inside
/// its own <c>_Process</c>, so any UI callback runs between ticks). Autosaves rotate through
/// <see cref="AutosaveSlots"/> files.</summary>
public static class SaveManager
{
    public const string Extension = ".iesave";
    public const int AutosaveSlots = 3;
    private const string AutosavePrefix = "autosave_";

    public static string Directory => ProjectSettings.GlobalizePath("user://saves");

    public static string PathFor(string fileStem) => System.IO.Path.Combine(Directory, Sanitize(fileStem) + Extension);

    /// <summary>All saves, newest first, with compatibility against <paramref name="content"/>.</summary>
    public static List<SaveEntry> List(ContentDatabase content)
    {
        var result = new List<SaveEntry>();
        if (!System.IO.Directory.Exists(Directory)) return result;
        foreach (var path in System.IO.Directory.GetFiles(Directory, "*" + Extension))
        {
            var name = System.IO.Path.GetFileName(path);
            var modified = File.GetLastWriteTimeUtc(path);
            var auto = name.StartsWith(AutosavePrefix, StringComparison.Ordinal);
            try
            {
                var header = SaveGameSerializer.ReadHeaderFile(path);
                string? error = null;
                try
                {
                    SaveGameSerializer.CheckCompatibility(header, content);
                }
                catch (SaveGameException e)
                {
                    error = e.Message;
                }
                result.Add(new SaveEntry(path, name, header, modified, error, auto));
            }
            catch (Exception e) when (e is SaveGameException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                result.Add(new SaveEntry(path, name, null, modified, "Unreadable save: " + e.Message, auto));
            }
        }
        return result.OrderByDescending(e => e.Header?.CreatedUtc ?? e.ModifiedUtc).ToList();
    }

    /// <summary>Newest compatible save (manual or autosave) for "Continue".</summary>
    public static SaveEntry? Latest(ContentDatabase content) => List(content).FirstOrDefault(e => e.Compatible && e.Header?.IsMultiplayer == false);

    /// <summary>Writes a save. Returns the file path. Throws on IO errors (caller shows the message).</summary>
    public static string Save(GameSimulation sim, string saveName, string? fileStem = null)
    {
        var stem = fileStem ?? $"{Sanitize(saveName)}_{DateTime.Now:yyyyMMdd_HHmmss}";
        var path = PathFor(stem);
        SaveGameSerializer.SaveToFile(sim, path, saveName, DateTime.UtcNow);
        return path;
    }

    /// <summary>Autosave into the oldest of the rotation slots (autosave_1..3). Packing and writing happens in the background, so the
    /// match only pauses for the copy of the state. The task fails with an IO error if the file could not be written.</summary>
    public static Task Autosave(GameSimulation sim)
    {
        var slot = 1;
        var oldest = DateTime.MaxValue;
        for (var i = 1; i <= AutosaveSlots; i++)
        {
            var p = PathFor(AutosavePrefix + i);
            if (!File.Exists(p)) { slot = i; break; }
            var t = File.GetLastWriteTimeUtc(p);
            if (t < oldest) { oldest = t; slot = i; }
        }
        return Task.Run(SaveGameSerializer.PrepareFile(sim, PathFor(AutosavePrefix + slot), $"Autosave {slot}", DateTime.UtcNow));
    }

    /// <summary>Loads a save into a new simulation. Throws <see cref="SaveGameException"/> with a readable message.</summary>
    public static GameSimulation Load(string path, ContentDatabase content)
    {
        try
        {
            return SaveGameSerializer.LoadFromFile(path, content);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SaveGameException(SaveErrorKind.Corrupt, "Save could not be read: " + e.Message, e);
        }
    }

    public static bool Delete(string path)
    {
        try
        {
            if (!path.StartsWith(Directory, StringComparison.Ordinal) || !File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static string Sanitize(string name)
    {
        var chars = name.Trim().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray();
        var s = new string(chars);
        if (s.Length == 0) s = "save";
        return s.Length > 48 ? s[..48] : s;
    }
}
