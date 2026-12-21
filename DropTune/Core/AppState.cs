using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DropTune.Core;

/// <summary>
/// Persists the original value of everything DropTune changes, so each tweak can be reverted.
/// Stored at %LOCALAPPDATA%\DropTune\state.json.
/// </summary>
public sealed class AppState
{
    public Dictionary<string, string?> Backups { get; set; } = new();
    public string? FortniteExeOverride { get; set; }

    /// <summary>
    /// Values Potato mode replaced, keyed "section|key" (null = the key did not exist).
    /// Non-null while Potato mode is on.
    /// </summary>
    public Dictionary<string, string?>? PotatoSnapshot { get; set; }

    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DropTune");
    private static readonly string FilePath = Path.Combine(Folder, "state.json");

    public static AppState Load()
    {
        if (!File.Exists(FilePath)) return new AppState();
        try
        {
            return JsonSerializer.Deserialize<AppState>(File.ReadAllText(FilePath)) ?? new AppState();
        }
        catch (JsonException)
        {
            // Keep the unreadable file instead of overwriting the user's backups.
            File.Move(FilePath, FilePath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            return new AppState();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Records the original value only the first time, so re-applying never loses it.</summary>
    public void Remember(string key, string? original)
    {
        if (Backups.ContainsKey(key)) return;
        Backups[key] = original;
        Save();
    }

    public bool TryRecall(string key, out string? original) => Backups.TryGetValue(key, out original);

    public bool Has(string key) => Backups.ContainsKey(key);

    public void Forget(string key)
    {
        if (Backups.Remove(key)) Save();
    }
}
