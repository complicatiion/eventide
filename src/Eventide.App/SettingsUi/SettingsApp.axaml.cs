using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Eventide.App.Theme;
using Eventide.Core.Settings;

namespace Eventide.App.SettingsUi;

public partial class SettingsApp : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Theme before the first window, so nothing flashes in the wrong colours.
            ThemeManager.Apply(new SettingsStore().Load());
            var viewModel = new SettingsViewModel();
            var window = new MainWindow { DataContext = viewModel };
            ThemeManager.Attach(window);
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
