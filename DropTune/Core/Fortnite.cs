using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DropTune.Core;

public static class Fortnite
{
    public const string ProcessName = "FortniteClient-Win64-Shipping";

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FortniteGame", "Saved", "Config", "WindowsClient", "GameUserSettings.ini");

    public static bool IsRunning() => Process.GetProcessesByName(ProcessName).Length > 0;

    /// <summary>Finds FortniteClient-Win64-Shipping.exe, or returns null if it cannot be found.</summary>
    public static string? FindExe(AppState state)
    {
        if (!string.IsNullOrEmpty(state.FortniteExeOverride) && File.Exists(state.FortniteExeOverride))
            return state.FortniteExeOverride;

        string? fromLauncher = FromEpicManifest();
        if (fromLauncher != null) return fromLauncher;

        string defaultPath = ExeIn(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games", "Fortnite"));
        if (File.Exists(defaultPath)) return defaultPath;

        return FromRunningProcess();
    }

    private static string ExeIn(string installDir) =>
        Path.Combine(installDir, "FortniteGame", "Binaries", "Win64", ProcessName + ".exe");

    private static string? FromEpicManifest()
    {
        string dat = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");
        if (!File.Exists(dat)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(dat));
            foreach (var item in doc.RootElement.GetProperty("InstallationList").EnumerateArray())
            {
                if (!item.TryGetProperty("AppName", out var app) || app.GetString() != "Fortnite") continue;
                string? dir = item.GetProperty("InstallLocation").GetString();
                if (dir == null) continue;
                string exe = ExeIn(dir);
                if (File.Exists(exe)) return exe;
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or IOException or System.Collections.Generic.KeyNotFoundException)
        {
        }
        return null;
    }

    private static string? FromRunningProcess()
    {
        try
        {
            return Process.GetProcessesByName(ProcessName)
                .Select(p => p.MainModule?.FileName)
                .FirstOrDefault(f => f != null);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }
}
