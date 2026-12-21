using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DropTune.Core;

namespace DropTune;

public partial class MainWindow : Window
{
    private const string MainSection = "/Script/FortniteGame.FortGameUserSettings";
    private const string Scalability = "ScalabilityGroups";

    private static readonly int[] FpsChoices = { 30, 60, 120, 144, 165, 240, 360, 0 };
    private static readonly string[] QualityNames = { "Low", "Medium", "High", "Epic", "Cinematic" };
    private static readonly (string Label, string Key)[] QualityKeys =
    {
        ("View distance", "sg.ViewDistanceQuality"),
        ("Shadows", "sg.ShadowQuality"),
        ("Anti-aliasing", "sg.AntiAliasingQuality"),
        ("Textures", "sg.TextureQuality"),
        ("Effects", "sg.EffectsQuality"),
        ("Post processing", "sg.PostProcessQuality"),
        ("Global illumination", "sg.GlobalIlluminationQuality"),
        ("Reflections", "sg.ReflectionQuality"),
        ("Foliage", "sg.FoliageQuality"),
        ("Shading", "sg.ShadingQuality"),
    };

    private readonly AppState _state = AppState.Load();
    private readonly ObservableCollection<TweakRow> _rows = new();
    private readonly Dictionary<string, ComboBox> _qualityBoxes = new();
    private IniFile? _ini;

    private static string BackupPath => Fortnite.SettingsPath + ".droptune.bak";
    private static string OriginalBackupPath => Fortnite.SettingsPath + ".droptune-original.bak";

    public MainWindow()
    {
        InitializeComponent();
        BuildQualityGrid();
        foreach (int fps in FpsChoices) FpsBox.Items.Add(FpsLabel(fps));

        foreach (var tweak in TweakCatalog.Create(_state)) _rows.Add(new TweakRow(tweak));
        TweakList.ItemsSource = _rows;

        foreach (var level in PotatoTextures.Levels) PotatoTexturesBox.Items.Add(level);

        LoadIni();
        RefreshTweaks();
        RefreshPotatoTextures();
    }

    // ---------------------------------------------------------------- Fortnite settings

    private void BuildQualityGrid()
    {
        QualityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        QualityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        QualityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        QualityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (int i = 0; i < QualityKeys.Length; i++)
        {
            int row = i / 2, col = (i % 2) * 2;
            if (QualityGrid.RowDefinitions.Count <= row)
                QualityGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });

            var label = new TextBlock { Text = QualityKeys[i].Label, Style = (Style)FindResource("Label") };
            var box = new ComboBox { ItemsSource = QualityNames, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(label, row); Grid.SetColumn(label, col);
            Grid.SetRow(box, row); Grid.SetColumn(box, col + 1);
            QualityGrid.Children.Add(label);
            QualityGrid.Children.Add(box);
            _qualityBoxes[QualityKeys[i].Key] = box;
        }
    }

    private void LoadIni()
    {
        string path = Fortnite.SettingsPath;
        IniPathText.Text = path;
        RestoreButton.IsEnabled = File.Exists(BackupPath);

        if (!File.Exists(path))
        {
            _ini = null;
            IniPathText.Text = path + "\n\nNot found. Start Fortnite once and change any setting so the game creates this file.";
            SetStatus("Fortnite settings file not found.");
            return;
        }

        _ini = IniFile.Load(path);

        WindowModeBox.SelectedIndex = Math.Clamp(GetInt(MainSection, "FullscreenMode", 1), 0, 2);
        ResXBox.Text = GetInt(MainSection, "ResolutionSizeX", 1920).ToString(CultureInfo.InvariantCulture);
        ResYBox.Text = GetInt(MainSection, "ResolutionSizeY", 1080).ToString(CultureInfo.InvariantCulture);
        VSyncBox.IsChecked = string.Equals(_ini.Get(MainSection, "bUseVSync"), "True", StringComparison.OrdinalIgnoreCase);

        int fps = (int)Math.Round(GetDouble(MainSection, "FrameRateLimit", 0));
        string fpsLabel = FpsLabel(fps);
        if (!FpsBox.Items.Contains(fpsLabel)) FpsBox.Items.Insert(0, fpsLabel);
        FpsBox.SelectedItem = fpsLabel;

        RefreshQualityControls();
        ReadOnlyBox.IsChecked = new FileInfo(path).IsReadOnly;
        PotatoBox.IsChecked = _state.PotatoSnapshot != null;
        SetStatus("Loaded Fortnite settings.");
    }

    private void RefreshQualityControls()
    {
        ResQualitySlider.Value = Math.Clamp(GetInt(Scalability, "sg.ResolutionQuality", 100), 25, 100);
        foreach (var (key, box) in _qualityBoxes)
            box.SelectedIndex = Math.Clamp(GetInt(Scalability, key, 2), 0, QualityNames.Length - 1);
    }

    /// <summary>
    /// Backs up the settings file, applies <paramref name="change"/>, and saves it, keeping the lock setting.
    /// Returns false (and changes nothing) if the file is missing or Fortnite is running.
    /// </summary>
    private bool WriteIni(Action<IniFile> change)
    {
        if (_ini == null) { SetStatus("Nothing to save: the settings file was not found."); return false; }
        if (Fortnite.IsRunning())
        {
            MessageBox.Show(this, "Close Fortnite first. The game rewrites this file when it exits, which would undo your changes.",
                "Fortnite is running", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        string path = Fortnite.SettingsPath;
        var info = new FileInfo(path);
        if (info.IsReadOnly) info.IsReadOnly = false;

        if (!File.Exists(OriginalBackupPath)) File.Copy(path, OriginalBackupPath);
        File.Copy(path, BackupPath, overwrite: true);

        change(_ini);
        _ini.Save();
        if (ReadOnlyBox.IsChecked == true) new FileInfo(path).IsReadOnly = true;
        RestoreButton.IsEnabled = true;
        return true;
    }

    private void SaveIni_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(ResXBox.Text, out int resX) || !int.TryParse(ResYBox.Text, out int resY)
            || resX < 640 || resY < 480 || resX > 7680 || resY > 4320)
        {
            MessageBox.Show(this, "Enter a resolution between 640 x 480 and 7680 x 4320.", "Resolution",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!WriteIni(ini => WriteAllControls(ini, resX, resY))) return;
        SetStatus($"Saved. Previous file backed up to {Path.GetFileName(BackupPath)}. Start Fortnite to see the changes.");
    }

    private void WriteAllControls(IniFile ini, int resX, int resY)
    {
        string mode = WindowModeBox.SelectedIndex.ToString(CultureInfo.InvariantCulture);
        ini.Set(MainSection, "FullscreenMode", mode);
        ini.Set(MainSection, "LastConfirmedFullscreenMode", mode);
        ini.Set(MainSection, "PreferredFullscreenMode", mode);

        foreach (string axis in new[] { "X", "Y" })
        {
            string value = (axis == "X" ? resX : resY).ToString(CultureInfo.InvariantCulture);
            ini.Set(MainSection, "ResolutionSize" + axis, value);
            ini.Set(MainSection, "LastUserConfirmedResolutionSize" + axis, value);
        }

        int fps = ParseFps((string)FpsBox.SelectedItem);
        ini.Set(MainSection, "FrameRateLimit", fps.ToString("F6", CultureInfo.InvariantCulture));
        ini.Set(MainSection, "bUseVSync", VSyncBox.IsChecked == true ? "True" : "False");

        ini.Set(Scalability, "sg.ResolutionQuality", ((int)ResQualitySlider.Value).ToString(CultureInfo.InvariantCulture));
        foreach (var (key, box) in _qualityBoxes)
            ini.Set(Scalability, key, box.SelectedIndex.ToString(CultureInfo.InvariantCulture));
    }

    // ---------------------------------------------------------------- Potato mode

    /// <summary>Everything Potato mode sets: lowest quality everywhere, 50% 3D resolution, low-detail meshes.</summary>
    private static IEnumerable<(string Section, string Key, string Value)> PotatoValues() =>
        QualityKeys.Select(q => (Scalability, q.Key, "0"))
            .Append((Scalability, "sg.LandscapeQuality", "0"))
            .Append((Scalability, "sg.ResolutionQuality", "50"))
            .Append(("PerformanceMode", "MeshQuality", "0"));

    private void PotatoBox_Click(object sender, RoutedEventArgs e)
    {
        bool turnOn = PotatoBox.IsChecked == true;
        bool done;

        if (turnOn)
        {
            var snapshot = new Dictionary<string, string?>();
            done = WriteIni(ini =>
            {
                foreach (var (section, key, value) in PotatoValues())
                {
                    snapshot[section + "|" + key] = ini.Get(section, key);
                    ini.Set(section, key, value);
                }
            });
            if (done) _state.PotatoSnapshot = snapshot;
        }
        else
        {
            var snapshot = _state.PotatoSnapshot;
            done = snapshot != null && WriteIni(ini =>
            {
                foreach (var (id, original) in snapshot)
                {
                    int bar = id.IndexOf('|');
                    string section = id.Substring(0, bar), key = id.Substring(bar + 1);
                    if (original == null) ini.Remove(section, key);
                    else ini.Set(section, key, original);
                }
            });
            if (done) _state.PotatoSnapshot = null;
        }

        if (!done)
        {
            PotatoBox.IsChecked = !turnOn;
            return;
        }
        _state.Save();
        RefreshQualityControls();
        SetStatus(turnOn
            ? "Lowest settings mode on and saved. Start Fortnite to see it."
            : "Lowest settings mode off: your previous graphics settings are back.");
    }

    // ---------------------------------------------------------------- Potato textures (NVIDIA)

    private void RefreshPotatoTextures()
    {
        using var drs = NvidiaDrs.TryOpen(out string? reason);
        if (drs == null)
        {
            PotatoTexturesBox.IsEnabled = PotatoTexturesApply.IsEnabled = false;
            PotatoTexturesStatus.Text = reason;
            return;
        }
        try
        {
            uint current = PotatoTextures.ReadCurrent(drs);
            foreach (var stale in PotatoTexturesBox.Items.OfType<PotatoTextures.Level>().Except(PotatoTextures.Levels).ToList())
                PotatoTexturesBox.Items.Remove(stale);
            var level = PotatoTextures.Levels.FirstOrDefault(l => l.Value == current);
            if (level == null)
            {
                level = new PotatoTextures.Level("Custom", current);
                PotatoTexturesBox.Items.Add(level);
            }
            PotatoTexturesBox.SelectedItem = level;
            PotatoTexturesStatus.Text = current == 0 ? "Currently off." : $"Currently on: LOD bias +{PotatoTextures.Bias(current):0.###}.";
            PotatoTexturesBox.IsEnabled = PotatoTexturesApply.IsEnabled = true;
        }
        catch (InvalidOperationException ex)
        {
            PotatoTexturesBox.IsEnabled = PotatoTexturesApply.IsEnabled = false;
            PotatoTexturesStatus.Text = ex.Message;
        }
    }

    private void PotatoTexturesApply_Click(object sender, RoutedEventArgs e)
    {
        if (PotatoTexturesBox.SelectedItem is not PotatoTextures.Level level) return;
        if (Fortnite.IsRunning())
            MessageBox.Show(this, "Fortnite is running. The change will apply the next time you start it.",
                "Potato textures", MessageBoxButton.OK, MessageBoxImage.Information);

        using var drs = NvidiaDrs.TryOpen(out string? reason);
        if (drs == null) { SetStatus(reason ?? "NVIDIA driver not available."); return; }
        try
        {
            PotatoTextures.Apply(drs, _state, level);
            SetStatus(level.Value == 0
                ? "Potato textures off: NVIDIA driver settings for Fortnite are back to how they were."
                : $"Potato textures set to {level.Name}. Restart Fortnite to see it.");
        }
        catch (InvalidOperationException ex)
        {
            MessageBox.Show(this, ex.Message, "Potato textures", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        RefreshPotatoTextures();
    }

    private void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(BackupPath)) return;
        if (Fortnite.IsRunning()) { SetStatus("Close Fortnite before restoring."); return; }
        if (MessageBox.Show(this, "Put back the settings file from before your last save?", "Undo last save",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        var info = new FileInfo(Fortnite.SettingsPath);
        if (info.Exists && info.IsReadOnly) info.IsReadOnly = false;
        File.Copy(BackupPath, Fortnite.SettingsPath, overwrite: true);
        File.Delete(BackupPath);
        LoadIni();
        SetStatus("Restored the settings from before your last save.");
    }

    private void CompetitivePreset_Click(object sender, RoutedEventArgs e)
    {
        foreach (var box in _qualityBoxes.Values) box.SelectedIndex = 0;
        _qualityBoxes["sg.ViewDistanceQuality"].SelectedIndex = 1; // Medium: see players further away
        ResQualitySlider.Value = 100;
        VSyncBox.IsChecked = false;
        WindowModeBox.SelectedIndex = 0;
        SetStatus("Competitive preset filled in. Click \"Save settings\" to write it.");
    }

    private void NativeRes_Click(object sender, RoutedEventArgs e)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        ResXBox.Text = ((int)Math.Round(SystemParameters.PrimaryScreenWidth * dpi.DpiScaleX)).ToString(CultureInfo.InvariantCulture);
        ResYBox.Text = ((int)Math.Round(SystemParameters.PrimaryScreenHeight * dpi.DpiScaleY)).ToString(CultureInfo.InvariantCulture);
    }

    private void Reload_Click(object sender, RoutedEventArgs e) => LoadIni();

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        string? folder = Path.GetDirectoryName(Fortnite.SettingsPath);
        if (folder != null && Directory.Exists(folder)) Process.Start("explorer.exe", folder);
    }

    private int GetInt(string section, string key, int fallback) =>
        (int)Math.Round(GetDouble(section, key, fallback));

    private double GetDouble(string section, string key, double fallback) =>
        double.TryParse(_ini?.Get(section, key), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;

    private static string FpsLabel(int fps) => fps <= 0 ? "Unlimited" : fps + " FPS";

    private static int ParseFps(string label) =>
        label == "Unlimited" ? 0 : int.Parse(label.Split(' ')[0], CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- Windows tweaks

    private void RefreshTweaks()
    {
        ExePathText.Text = Fortnite.FindExe(_state) ?? "Not found";
        foreach (var row in _rows) row.Refresh(_state);
    }

    private void ApplyTweak_Click(object sender, RoutedEventArgs e) => Run((TweakRow)((FrameworkElement)sender).DataContext, apply: true);

    private void RevertTweak_Click(object sender, RoutedEventArgs e) => Run((TweakRow)((FrameworkElement)sender).DataContext, apply: false);

    private void ApplyAll_Click(object sender, RoutedEventArgs e)
    {
        var todo = _rows.Where(r => r.CanApply).ToList();
        if (todo.Count == 0) { SetStatus("Everything available is already on."); return; }
        if (MessageBox.Show(this, "Apply these tweaks?\n\n- " + string.Join("\n- ", todo.Select(r => r.Title)),
                "Apply all", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var row in todo) Run(row, apply: true, quiet: true);
        SetStatus($"Applied {todo.Count} tweak(s). Some need a restart to take full effect.");
    }

    private void RevertAll_Click(object sender, RoutedEventArgs e)
    {
        var todo = _rows.Where(r => r.CanRevert).ToList();
        if (todo.Count == 0) { SetStatus("Nothing to revert."); return; }
        foreach (var row in todo) Run(row, apply: false, quiet: true);
        SetStatus($"Reverted {todo.Count} tweak(s) to how they were before DropTune.");
    }

    private void Run(TweakRow row, bool apply, bool quiet = false)
    {
        try
        {
            if (apply) row.Tweak.Apply(_state);
            else row.Tweak.Revert(_state);
            if (!quiet) SetStatus($"{(apply ? "Applied" : "Reverted")}: {row.Title}.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException
                                       or System.Security.SecurityException or IOException)
        {
            MessageBox.Show(this, ex.Message, row.Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        row.Refresh(_state);
    }

    private void RefreshTweaks_Click(object sender, RoutedEventArgs e)
    {
        RefreshTweaks();
        SetStatus("Refreshed.");
    }

    private void BrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Find FortniteClient-Win64-Shipping.exe",
            Filter = "Fortnite|" + Fortnite.ProcessName + ".exe|Programs (*.exe)|*.exe",
            FileName = Fortnite.ProcessName + ".exe",
        };
        if (dialog.ShowDialog(this) != true) return;
        _state.FortniteExeOverride = dialog.FileName;
        _state.Save();
        RefreshTweaks();
    }

    private void SetStatus(string text) => StatusBar.Text = text;
}
