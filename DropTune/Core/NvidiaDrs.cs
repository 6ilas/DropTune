using System;
using System.Runtime.InteropServices;

namespace DropTune.Core;

/// <summary>
/// Minimal access to NVIDIA driver profiles (the same settings NVIDIA Profile Inspector edits) through nvapi64.dll.
/// Function IDs and struct layouts follow NVIDIA Profile Inspector (Orbmu2k/nvidiaProfileInspector, MIT).
/// </summary>
public sealed class NvidiaDrs : IDisposable
{
    public const int NVAPI_OK = 0;
    public const int NVAPI_SETTING_NOT_FOUND = -160;
    public const int NVAPI_PROFILE_NOT_FOUND = -163;
    public const int NVAPI_EXECUTABLE_NOT_FOUND = -166;
    public const int NVAPI_ACCESS_DENIED = -175;

    // NVDRS_SETTING (version 1): 12320 bytes. NVDRS_APPLICATION_V4: 20492 bytes.
    private const int SettingSize = 12320;
    private const uint SettingVersion = SettingSize | (1u << 16);
    private const int OffSettingId = 4100, OffSettingType = 4104, OffLocation = 4108,
                      OffIsCurrentPredefined = 4112, OffCurrentValue = 8220;
    private const int ApplicationSize = 20492;
    private const uint ApplicationVersion = ApplicationSize | (4u << 16);
    private const int UnicodeStringBytes = 2048 * 2;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr QueryInterfaceFn(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitializeFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateSessionFn(out IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SessionFn(IntPtr session);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FindApplicationFn(IntPtr session, IntPtr appName, out IntPtr profile, IntPtr application);
    // Both take extra trailing arguments that Profile Inspector always passes as 0.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetSettingFn(IntPtr session, IntPtr profile, uint settingId, IntPtr setting, ref uint x);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetSettingFn(IntPtr session, IntPtr profile, IntPtr setting, uint x, uint y);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SettingIdFn(IntPtr session, IntPtr profile, uint settingId);

    private readonly SessionFn _destroySession, _saveSettings;
    private readonly FindApplicationFn _findApplication;
    private readonly GetSettingFn _getSetting;
    private readonly SetSettingFn _setSetting;
    private readonly SettingIdFn _deleteSetting, _restoreDefault;
    private IntPtr _session;

    /// <summary>A profile setting as the driver reports it.</summary>
    public readonly record struct SettingState(bool Found, bool SetInThisProfile, bool IsPredefined, uint Value);

    private NvidiaDrs(IntPtr library)
    {
        var query = Marshal.GetDelegateForFunctionPointer<QueryInterfaceFn>(NativeLibrary.GetExport(library, "nvapi_QueryInterface"));

        T Bind<T>(uint id, uint fallback = 0) where T : Delegate
        {
            IntPtr fn = query(id);
            if (fn == IntPtr.Zero && fallback != 0) fn = query(fallback);
            if (fn == IntPtr.Zero) throw new InvalidOperationException($"This NVIDIA driver is missing a needed function (0x{id:X8}).");
            return Marshal.GetDelegateForFunctionPointer<T>(fn);
        }

        Check(Bind<InitializeFn>(0x0150E828)(), "start the NVIDIA driver interface");
        var createSession = Bind<CreateSessionFn>(0x0694D52E);
        var loadSettings = Bind<SessionFn>(0x375DBD6B);
        _destroySession = Bind<SessionFn>(0xDAD9CFF8);
        _saveSettings = Bind<SessionFn>(0xFCBC7E14);
        _findApplication = Bind<FindApplicationFn>(0xEEE566B2);
        _getSetting = Bind<GetSettingFn>(0xEA99498D, 0x73BF8338);
        _setSetting = Bind<SetSettingFn>(0x8A2CF5F5, 0x577DD202);
        _deleteSetting = Bind<SettingIdFn>(0xD20D29DF, 0xE4A26362);
        _restoreDefault = Bind<SettingIdFn>(0x7DD5B261, 0x53F0381E);

        Check(createSession(out _session), "open an NVIDIA settings session");
        Check(loadSettings(_session), "read the NVIDIA driver profiles");
    }

    /// <summary>Opens the driver profiles, or returns null with a reason if there is no NVIDIA driver.</summary>
    public static NvidiaDrs? TryOpen(out string? reason)
    {
        if (!NativeLibrary.TryLoad("nvapi64.dll", out IntPtr library))
        {
            reason = "No NVIDIA graphics driver found on this PC.";
            return null;
        }
        try
        {
            reason = null;
            return new NvidiaDrs(library);
        }
        catch (Exception e) when (e is InvalidOperationException or EntryPointNotFoundException)
        {
            reason = e.Message;
            return null;
        }
    }

    /// <summary>Finds the driver profile that applies to an exe name, e.g. FortniteClient-Win64-Shipping.exe.</summary>
    public IntPtr FindProfileFor(string exeName)
    {
        IntPtr name = Marshal.AllocHGlobal(UnicodeStringBytes);
        IntPtr app = Marshal.AllocHGlobal(ApplicationSize);
        try
        {
            Zero(name, UnicodeStringBytes);
            byte[] chars = System.Text.Encoding.Unicode.GetBytes(exeName);
            Marshal.Copy(chars, 0, name, Math.Min(chars.Length, UnicodeStringBytes - 2));
            Zero(app, ApplicationSize);
            Marshal.WriteInt32(app, 0, unchecked((int)ApplicationVersion));

            int status = _findApplication(_session, name, out IntPtr profile, app);
            if (status == NVAPI_EXECUTABLE_NOT_FOUND || status == NVAPI_PROFILE_NOT_FOUND)
                throw new InvalidOperationException($"The NVIDIA driver has no profile for {exeName}. Update your NVIDIA driver, or launch Fortnite once and try again.");
            Check(status, "find the Fortnite driver profile");
            return profile;
        }
        finally
        {
            Marshal.FreeHGlobal(name);
            Marshal.FreeHGlobal(app);
        }
    }

    public SettingState Get(IntPtr profile, uint settingId)
    {
        IntPtr buffer = NewSetting(settingId);
        try
        {
            uint x = 0;
            int status = _getSetting(_session, profile, settingId, buffer, ref x);
            if (status == NVAPI_SETTING_NOT_FOUND) return new SettingState(false, false, false, 0);
            Check(status, $"read driver setting 0x{settingId:X8}");
            return new SettingState(
                Found: true,
                SetInThisProfile: Marshal.ReadInt32(buffer, OffLocation) == 0, // NVDRS_CURRENT_PROFILE_LOCATION
                IsPredefined: Marshal.ReadInt32(buffer, OffIsCurrentPredefined) != 0,
                Value: unchecked((uint)Marshal.ReadInt32(buffer, OffCurrentValue)));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Set(IntPtr profile, uint settingId, uint value)
    {
        IntPtr buffer = NewSetting(settingId);
        try
        {
            Marshal.WriteInt32(buffer, OffSettingType, 0); // NVDRS_DWORD_TYPE
            Marshal.WriteInt32(buffer, OffLocation, 0);    // NVDRS_CURRENT_PROFILE_LOCATION
            Marshal.WriteInt32(buffer, OffCurrentValue, unchecked((int)value));
            Check(_setSetting(_session, profile, buffer, 0, 0), $"change driver setting 0x{settingId:X8}");
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Removes this profile's own value, so NVIDIA's default for the profile applies again.</summary>
    public void RestoreDefault(IntPtr profile, uint settingId)
    {
        int status = _restoreDefault(_session, profile, settingId);
        if (status == NVAPI_OK || status == NVAPI_SETTING_NOT_FOUND) return;
        status = _deleteSetting(_session, profile, settingId);
        if (status == NVAPI_OK || status == NVAPI_SETTING_NOT_FOUND) return;
        Check(status, $"reset driver setting 0x{settingId:X8}");
    }

    public void Save() => Check(_saveSettings(_session), "save the NVIDIA driver profiles");

    public void Dispose()
    {
        if (_session == IntPtr.Zero) return;
        _destroySession(_session);
        _session = IntPtr.Zero;
    }

    private static IntPtr NewSetting(uint settingId)
    {
        IntPtr buffer = Marshal.AllocHGlobal(SettingSize);
        Zero(buffer, SettingSize);
        Marshal.WriteInt32(buffer, 0, unchecked((int)SettingVersion));
        Marshal.WriteInt32(buffer, OffSettingId, unchecked((int)settingId));
        return buffer;
    }

    private static void Zero(IntPtr p, int length) => Marshal.Copy(new byte[length], 0, p, length);

    private static void Check(int status, string action)
    {
        if (status == NVAPI_OK) return;
        string hint = status == NVAPI_ACCESS_DENIED ? " (DropTune needs to run as administrator)" : "";
        throw new InvalidOperationException($"Could not {action}: NVIDIA error {status}{hint}.");
    }
}
