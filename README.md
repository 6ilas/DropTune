# DropTune — Fortnite PC tweaker

A small Windows app (C# / WPF, .NET 8) that tunes Fortnite's settings and Windows for higher FPS and lower input lag.
Every change it makes is backed up first and can be reverted.

> Not affiliated with or endorsed by Epic Games or NVIDIA. DropTune never touches Fortnite's game files or Easy Anti-Cheat.
> Use at your own risk.

## Features

### Fortnite settings
Edits `%LOCALAPPDATA%\FortniteGame\Saved\Config\WindowsClient\GameUserSettings.ini`:

- Window mode, resolution, FPS cap, V-Sync, 3D resolution and every graphics quality group
- **Competitive preset**: everything Low, view distance Medium, 3D resolution 100%, V-Sync off
- **Lowest settings mode**: one click sets every quality group to its lowest, 3D resolution to 50% and low-detail meshes; turning it off restores exactly what you had
- **Lock the file** (read-only) so Fortnite can't reset your values
- Before each save the old file is copied to `GameUserSettings.ini.droptune.bak` ("Undo last save"); the first save also keeps `GameUserSettings.ini.droptune-original.bak`
- Saving is blocked while Fortnite runs, because the game rewrites the file on exit

### Potato textures (NVIDIA)
Changes Fortnite's NVIDIA driver profile through NVAPI, the same settings NVIDIA Profile Inspector edits:

| Setting | ID | Light | Potato |
|---|---|---|---|
| Texture filtering - LOD Bias (DX) | `0x00738E8F` | `0x18` (+3.0) | `0x45` (+8.625) |
| Texture filtering - Negative LOD bias | `0x0019BB68` | Clamp | Clamp |
| Antialiasing - Transparency Supersampling | `0x10D48A85` | 8x Sparse Grid | 8x Sparse Grid |

Set Fortnite's Rendering Mode to **DirectX 12** for it to take effect (it has no effect in Performance mode), and restart the game after changing it.
Choosing **Off** puts back the values the profile had before.

### Windows performance
Each tweak shows On/Off and can be applied and reverted on its own:

| Tweak | What it changes |
|---|---|
| High performance power plan | `powercfg /setactive` (creates the plan if Windows hides it) |
| Game Mode | `HKCU\Software\Microsoft\GameBar` |
| Background recording off | `HKCU\System\GameConfigStore`, `HKCU\...\GameDVR` |
| GPU scheduling | `HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\HwSchMode` (restart) |
| Transparency off | `HKCU\...\Themes\Personalize\EnableTransparency` |
| Mouse acceleration off | `SystemParametersInfo(SPI_SETMOUSE)`, applies immediately |
| High-performance GPU for Fortnite | `HKCU\Software\Microsoft\DirectX\UserGpuPreferences` |
| Fullscreen optimizations off | `HKCU\...\AppCompatFlags\Layers` |

The original value of everything changed is stored in `%LOCALAPPDATA%\DropTune\state.json` the first time it is changed;
"Revert" puts that value back (or deletes the value if it did not exist).

## Build

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet build DropTune\DropTune.csproj -c Release
```

Single self-contained exe (no .NET needed on the target PC):

```powershell
dotnet publish DropTune\DropTune.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

## Install

After publishing, run as administrator:

```powershell
powershell -ExecutionPolicy Bypass -File installer\install.ps1
```

This installs to `C:\Program Files\DropTune`, adds Start menu and desktop shortcuts, and registers DropTune under
Settings > Apps > Installed apps so it can be uninstalled normally.

The app asks for administrator rights on start (needed for GPU scheduling and the NVIDIA driver profile).
The exe is not code-signed, so Windows SmartScreen will warn and Smart App Control will block it.

## Credits

NVAPI function IDs and struct layouts follow [NVIDIA Profile Inspector](https://github.com/Orbmu2k/nvidiaProfileInspector) (MIT).
