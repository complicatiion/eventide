using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Eventide.Core.Color;
using Eventide.Core.Settings;

namespace Eventide.App.SettingsUi;

/// <summary>v0.0.7: day filter (edited value, written with Save).</summary>
public sealed partial class SettingsViewModel
{
    [ObservableProperty]
    private bool _dayFilter;

    [ObservableProperty]
    private double _dayFilterKelvin = 5500;

    public int DayMinKelvin => EventideSettings.DayMinKelvin;

    public string DayKelvinText => $"{(int)Math.Round(DayFilterKelvin)} K";

    /// <summary>What a white area looks like with the day value.</summary>
    public IBrush DayPreviewBrush
    {
        get
        {
            var (r, g, b) = ColorTemperature.PreviewColor((int)Math.Round(DayFilterKelvin));
            return new SolidColorBrush(Color.FromRgb(r, g, b));
        }
    }

    partial void OnDayFilterChanged(bool value) => Changed();

    partial void OnDayFilterKelvinChanged(double value)
    {
        OnPropertyChanged(nameof(DayKelvinText));
        OnPropertyChanged(nameof(DayPreviewBrush));
        Changed();
    }

    /// <summary>The day value is never warmer than the night value: a cooler night value raises it.</summary>
    private void RaiseDayToNight()
    {
        if (DayFilterKelvin < NightKelvin)
        {
            DayFilterKelvin = Math.Min(NightKelvin, ColorTemperature.NeutralKelvin);
        }
    }
}
