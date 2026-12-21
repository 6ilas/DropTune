using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DropTune.Core;

public abstract class Tweak
{
    protected Tweak(string title, string description, string? note = null)
    {
        Title = title;
        Description = description;
        Note = note;
    }

    public string Title { get; }
    public string Description { get; }
    public string? Note { get; }

    /// <summary>Non-null when the tweak cannot be used on this PC right now.</summary>
    public virtual string? UnavailableReason => null;

    public abstract bool IsApplied();
    public abstract void Apply(AppState state);
    public abstract void Revert(AppState state);
    protected abstract IEnumerable<string> BackupKeys();

    public bool HasBackup(AppState state) => BackupKeys().Any(state.Has);
}

/// <summary>One registry value. An int is written as REG_DWORD, a string as REG_SZ.</summary>
public sealed record RegValue(RegistryHive Hive, string Path, string Name, object Value)
{
    public string BackupKey => $"reg:{Hive}\\{Path}\\{Name}";
}

public sealed class RegistryTweak : Tweak
{
    private readonly Func<IReadOnlyList<RegValue>?> _values;
    private readonly string _missingReason;

    public RegistryTweak(string title, string description, IReadOnlyList<RegValue> values, string? note = null)
        : this(title, description, () => values, "", note) { }

    /// <param name="values">Returns null when the values cannot be built (for example, Fortnite was not found).</param>
    public RegistryTweak(string title, string description, Func<IReadOnlyList<RegValue>?> values,
        string missingReason, string? note = null)
        : base(title, description, note)
    {
        _values = values;
        _missingReason = missingReason;
    }

    public override string? UnavailableReason => _values() == null ? _missingReason : null;

    public override bool IsApplied()
    {
        var values = _values();
        return values != null && values.All(v =>
            string.Equals(Convert.ToString(Read(v), CultureInfo.InvariantCulture),
                          Convert.ToString(v.Value, CultureInfo.InvariantCulture),
                          StringComparison.OrdinalIgnoreCase));
    }

    public override void Apply(AppState state)
    {
        var values = _values() ?? throw new InvalidOperationException(_missingReason);
        foreach (var v in values)
        {
            state.Remember(v.BackupKey, Serialize(v));
            using var key = OpenBase(v.Hive).CreateSubKey(v.Path, writable: true);
            key.SetValue(v.Name, v.Value, v.Value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
        }
    }

    public override void Revert(AppState state)
    {
        var values = _values() ?? throw new InvalidOperationException(_missingReason);
        bool any = false;
        foreach (var v in values)
        {
            if (!state.TryRecall(v.BackupKey, out var original)) continue;
            any = true;
            using var key = OpenBase(v.Hive).CreateSubKey(v.Path, writable: true);
            if (original == null)
            {
                key.DeleteValue(v.Name, throwOnMissingValue: false);
            }
            else
            {
                int bar = original.IndexOf('|');
                string kind = original.Substring(0, bar), data = original.Substring(bar + 1);
                if (kind == nameof(RegistryValueKind.DWord))
                    key.SetValue(v.Name, int.Parse(data, CultureInfo.InvariantCulture), RegistryValueKind.DWord);
                else
                    key.SetValue(v.Name, data, RegistryValueKind.String);
            }
            state.Forget(v.BackupKey);
        }
        if (!any) throw new InvalidOperationException("No saved original value, so there is nothing to revert.");
    }

    protected override IEnumerable<string> BackupKeys() =>
        _values()?.Select(v => v.BackupKey) ?? Enumerable.Empty<string>();

    private static RegistryKey OpenBase(RegistryHive hive) => RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);

    private static object? Read(RegValue v)
    {
        using var key = OpenBase(v.Hive).OpenSubKey(v.Path);
        return key?.GetValue(v.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    /// <summary>"Kind|data", or null if the value did not exist (revert then deletes it).</summary>
    private static string? Serialize(RegValue v)
    {
        using var key = OpenBase(v.Hive).OpenSubKey(v.Path);
        object? current = key?.GetValue(v.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (current == null) return null;
        var kind = key!.GetValueKind(v.Name) == RegistryValueKind.DWord ? RegistryValueKind.DWord : RegistryValueKind.String;
        return kind + "|" + Convert.ToString(current, CultureInfo.InvariantCulture);
    }
}

/// <summary>Switches to the High performance power plan (creating it if Windows hides it).</summary>
public sealed class PowerPlanTweak : Tweak
{
    private const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    private const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    private const string PreviousKey = "power:previous";
    private const string CreatedKey = "power:created";
    private static readonly Regex GuidRegex = new(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

    private readonly AppState _state;

    public PowerPlanTweak(AppState state) : base(
        "High performance power plan",
        "Keeps the CPU at full clock speed instead of saving power between frames. Reduces stutter, uses more power.",
        "On a laptop, keep it plugged in while playing.")
    {
        _state = state;
    }

    public override bool IsApplied()
    {
        string active = ActiveScheme();
        _state.TryRecall(CreatedKey, out var created);
        return active == HighPerformance || active == Ultimate || (created != null && active == created);
    }

    public override void Apply(AppState state)
    {
        state.Remember(PreviousKey, ActiveScheme());
        if (Powercfg("/setactive " + HighPerformance, out _) == 0) return;

        // Many newer PCs hide the plan: make a copy of it, then activate the copy.
        Powercfg("/duplicatescheme " + HighPerformance, out string output);
        var match = GuidRegex.Match(output);
        if (!match.Success) throw new InvalidOperationException("Windows would not create a High performance plan:\n" + output);
        string guid = match.Value.ToLowerInvariant();
        state.Remember(CreatedKey, guid);
        if (Powercfg("/setactive " + guid, out output) != 0)
            throw new InvalidOperationException("Could not switch power plan:\n" + output);
    }

    public override void Revert(AppState state)
    {
        if (!state.TryRecall(PreviousKey, out var previous) || previous == null)
            throw new InvalidOperationException("No saved power plan to go back to.");
        if (Powercfg("/setactive " + previous, out string output) != 0)
            throw new InvalidOperationException("Could not switch power plan back:\n" + output);
        state.Forget(PreviousKey);
    }

    protected override IEnumerable<string> BackupKeys() => new[] { PreviousKey };

    private static string ActiveScheme()
    {
        Powercfg("/getactivescheme", out string output);
        var match = GuidRegex.Match(output);
        return match.Success ? match.Value.ToLowerInvariant() : "";
    }

    private static int Powercfg(string args, out string output)
    {
        var psi = new ProcessStartInfo("powercfg.exe", args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var p = Process.Start(psi)!;
        output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode;
    }
}

/// <summary>Turns off "Enhance pointer precision" through the Windows API, so it applies immediately.</summary>
public sealed class MouseAccelerationTweak : Tweak
{
    private const string Key = "mouse:accel";
    private const uint SPI_GETMOUSE = 0x0003, SPI_SETMOUSE = 0x0004;
    private const uint SPIF_UPDATEINIFILE = 0x01, SPIF_SENDCHANGE = 0x02;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, int[] values, uint winIni);

    public MouseAccelerationTweak() : base(
        "Turn off mouse acceleration",
        "Disables \"Enhance pointer precision\" so the same hand movement always turns your aim the same distance.")
    { }

    public override bool IsApplied() => Get()[2] == 0;

    public override void Apply(AppState state)
    {
        var current = Get();
        state.Remember(Key, string.Join(",", current));
        Set(new[] { current[0], current[1], 0 });
    }

    public override void Revert(AppState state)
    {
        if (!state.TryRecall(Key, out var original) || original == null)
            throw new InvalidOperationException("No saved mouse setting to go back to.");
        Set(original.Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray());
        state.Forget(Key);
    }

    protected override IEnumerable<string> BackupKeys() => new[] { Key };

    private static int[] Get()
    {
        var values = new int[3];
        if (!SystemParametersInfo(SPI_GETMOUSE, 0, values, 0))
            throw new InvalidOperationException("Could not read mouse settings (error " + Marshal.GetLastWin32Error() + ").");
        return values;
    }

    private static void Set(int[] values)
    {
        if (!SystemParametersInfo(SPI_SETMOUSE, 0, values, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE))
            throw new InvalidOperationException("Could not change mouse settings (error " + Marshal.GetLastWin32Error() + ").");
    }
}

public static class TweakCatalog
{
    public static List<Tweak> Create(AppState state)
    {
        const string notFound = "Fortnite's game file was not found. Use \"Browse\" above to point to FortniteClient-Win64-Shipping.exe.";
        IReadOnlyList<RegValue>? ForExe(Func<string, RegValue[]> build)
        {
            string? exe = Fortnite.FindExe(state);
            return exe == null ? null : build(exe);
        }

        return new List<Tweak>
        {
            new PowerPlanTweak(state),

            new RegistryTweak(
                "Turn on Game Mode",
                "Windows gives the game priority and pauses Windows Update installs and notifications while you play.",
                new[]
                {
                    new RegValue(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1),
                    new RegValue(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1),
                }),

            new RegistryTweak(
                "Turn off background recording (Game DVR)",
                "Stops the Xbox Game Bar from constantly recording gameplay in the background, which costs FPS.",
                new[]
                {
                    new RegValue(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0),
                    new RegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
                },
                "Game Bar clips and Win+Alt+R recording will stop working until you revert this."),

            new RegistryTweak(
                "Hardware-accelerated GPU scheduling",
                "Lets the graphics card manage its own memory queue, which can lower input latency on recent GPUs.",
                new[]
                {
                    new RegValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2),
                },
                "Needs a restart. Requires an NVIDIA GTX 10-series / AMD RX 5000 or newer GPU with an up-to-date driver."),

            new RegistryTweak(
                "Turn off transparency effects",
                "Disables see-through taskbar and window effects, freeing a little GPU work for the game.",
                new[]
                {
                    new RegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0),
                }),

            new MouseAccelerationTweak(),

            new RegistryTweak(
                "Run Fortnite on the high-performance GPU",
                "On laptops with two graphics chips, makes sure Fortnite uses the powerful one.",
                () => ForExe(exe => new[]
                {
                    new RegValue(RegistryHive.CurrentUser, @"Software\Microsoft\DirectX\UserGpuPreferences", exe, "GpuPreference=2;"),
                }),
                notFound),

            new RegistryTweak(
                "Turn off fullscreen optimizations for Fortnite",
                "Makes Fortnite's fullscreen mode use true exclusive fullscreen, which can reduce input latency on some PCs.",
                () => ForExe(exe => new[]
                {
                    new RegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers", exe, "~ DISABLEDXMAXIMIZEDWINDOWEDMODE"),
                }),
                notFound,
                "Only matters when Fortnite's window mode is set to Fullscreen."),
        };
    }
}
