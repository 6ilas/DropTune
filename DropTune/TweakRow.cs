using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using DropTune.Core;

namespace DropTune;

/// <summary>What one tweak card in the list shows.</summary>
public sealed class TweakRow : INotifyPropertyChanged
{
    private static readonly Brush Green = Frozen(0x1E, 0x9E, 0x5A);
    private static readonly Brush Grey = Frozen(0x8A, 0x90, 0x9C);
    private static readonly Brush Amber = Frozen(0xC2, 0x7C, 0x0E);

    public TweakRow(Tweak tweak) => Tweak = tweak;

    public Tweak Tweak { get; }
    public string Title => Tweak.Title;
    public string Description => Tweak.Description;

    public string StatusText { get; private set; } = "";
    public Brush StatusBrush { get; private set; } = Grey;
    public string? Note { get; private set; }
    public Visibility NoteVisibility => string.IsNullOrEmpty(Note) ? Visibility.Collapsed : Visibility.Visible;
    public bool CanApply { get; private set; }
    public bool CanRevert { get; private set; }

    public void Refresh(AppState state)
    {
        string? unavailable = Tweak.UnavailableReason;
        if (unavailable != null)
        {
            StatusText = "Unavailable";
            StatusBrush = Amber;
            Note = unavailable;
            CanApply = CanRevert = false;
        }
        else
        {
            bool applied;
            try { applied = Tweak.IsApplied(); }
            catch (Exception) { applied = false; }
            StatusText = applied ? "On" : "Off";
            StatusBrush = applied ? Green : Grey;
            Note = Tweak.Note;
            CanApply = !applied;
            CanRevert = Tweak.HasBackup(state);
        }
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
