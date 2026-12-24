using System.Windows;

namespace MultiSong.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var settings = SettingsStore.Load();
        Localizer.SetLanguage(settings.Language);
        MainWindow = new MainWindow(settings);
        MainWindow.Show();
    }
}
