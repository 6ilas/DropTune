using System;
using System.Globalization;

namespace DropTune.Core;

/// <summary>
/// "Potato textures": a positive texture LOD bias in Fortnite's NVIDIA driver profile, which makes the driver
/// use blurrier, lower-detail texture levels than the game's lowest menu setting.
/// </summary>
public static class PotatoTextures
{
    public const uint LodBiasDx = 0x00738E8F;        // Texture Filtering - LOD Bias (DX); value = bias * 8
    public const uint NegativeLodBias = 0x0019BB68;  // Texture Filtering - Negative LOD bias; 1 = Clamp
    public const uint TransparencySupersampling = 0x10D48A85; // Antialiasing - Transparency Supersampling
    private const uint SparseGrid8x = 0x38;           // "8x Sparse Grid Supersampling", as potato guides use
    private static readonly uint[] Settings = { LodBiasDx, NegativeLodBias, TransparencySupersampling };

    public sealed record Level(string Name, uint Value)
    {
        public override string ToString() => Value == 0 ? Name : $"{Name} (LOD bias +{Bias(Value):0.###})";
    }

    public static readonly Level Off = new("Off", 0);
    public static readonly Level[] Levels =
    {
        Off,
        new("Light", 0x18),   // +3.0, the highest value Profile Inspector lists
        new("Potato", 0x45),  // +8.625, the value most potato-graphics guides use
    };

    public static double Bias(uint value) => unchecked((int)value) / 8.0;

    private static string Key(uint id) => "nv:" + id.ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>Current LOD bias in Fortnite's profile (0 if not set), or throws if it cannot be read.</summary>
    public static uint ReadCurrent(NvidiaDrs drs)
    {
        IntPtr profile = drs.FindProfileFor(Fortnite.ProcessName + ".exe");
        var state = drs.Get(profile, LodBiasDx);
        return state.Found ? state.Value : 0;
    }

    public static void Apply(NvidiaDrs drs, AppState appState, Level level)
    {
        if (level.Value == 0) { Revert(drs, appState); return; }

        IntPtr profile = drs.FindProfileFor(Fortnite.ProcessName + ".exe");
        foreach (uint id in Settings)
        {
            var current = drs.Get(profile, id);
            // Only a value the user set in this profile is worth putting back; otherwise revert resets to NVIDIA's default.
            appState.Remember(Key(id), current.SetInThisProfile && !current.IsPredefined
                ? current.Value.ToString(CultureInfo.InvariantCulture)
                : null);
        }
        drs.Set(profile, LodBiasDx, level.Value);
        drs.Set(profile, NegativeLodBias, 1);
        drs.Set(profile, TransparencySupersampling, SparseGrid8x);
        drs.Save();
    }

    public static void Revert(NvidiaDrs drs, AppState appState)
    {
        IntPtr profile = drs.FindProfileFor(Fortnite.ProcessName + ".exe");
        foreach (uint id in Settings)
        {
            appState.TryRecall(Key(id), out string? original);
            if (original == null) drs.RestoreDefault(profile, id);
            else drs.Set(profile, id, uint.Parse(original, CultureInfo.InvariantCulture));
        }
        drs.Save();
        foreach (uint id in Settings) appState.Forget(Key(id));
    }
}
