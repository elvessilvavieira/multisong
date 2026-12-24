using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace MultiSong.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel model;
    private Task? probeTask;
    private bool closingAfterProbe;

    internal MainWindow(AppSettings settings)
    {
        InitializeComponent();
        model = new MainViewModel(settings);
        DataContext = model;
        Loaded += (_, _) => model.Initialize();
        Closing += OnClosing;
        Closed += (_, _) => model.Dispose();
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        var pending = probeTask is { IsCompleted: false } ? probeTask : model.AutomaticProbeTask;
        if (closingAfterProbe || pending is not { IsCompleted: false })
            return;

        e.Cancel = true;
        model.CancelProbe();
        await pending;
        if (!closingAfterProbe)
        {
            closingAfterProbe = true;
            Close();
        }
    }

    private void OpenMixer(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:apps-volume") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            Debug.WriteLine(exception);
            model.SetStatus("MixerFailed");
        }
    }

    private void ToggleRouting(object sender, RoutedEventArgs e) => model.ToggleRouting();
    private void RefreshDevices(object sender, RoutedEventArgs e) => model.RefreshDevices(force: true);
    private void CancelProbe(object sender, RoutedEventArgs e) => model.CancelProbe();
    private void ResetPreset(object sender, RoutedEventArgs e) => model.ResetPreset();
    private async void Calibrate(object sender, RoutedEventArgs e) => await StartProbeAsync(calibrate: true);
    private async void ListenTest(object sender, RoutedEventArgs e) => await StartProbeAsync(calibrate: false);
    private void ChooseWave(object sender, RoutedEventArgs e) => TryChooseWave();

    private async Task StartProbeAsync(bool calibrate)
    {
        if (probeTask is { IsCompleted: false })
            return;
        if (model.NeedsTestWave && !model.HasAlternateProbe && !TryChooseWave())
        {
            model.SetStatus("ProbeMissing");
            return;
        }
        probeTask = model.RunProbeAsync(calibrate);
        await probeTask;
    }

    private bool TryChooseWave()
    {
        var dialog = new OpenFileDialog
        {
            Title = Localizer.Format("ChooseWave"),
            Filter = $"{Localizer.Format("WaveAudio")} (*.wav)|*.wav",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true)
            return false;

        model.SetAlternateProbe(dialog.FileName);
        model.SetStatus("TestWaveSelected");
        return true;
    }

    private void Earlier(object sender, RoutedEventArgs e) => ChangeTrim(sender, -1);
    private void Later(object sender, RoutedEventArgs e) => ChangeTrim(sender, 1);

    private static void ChangeTrim(object sender, int milliseconds)
    {
        if (sender is Button { DataContext: OutputViewModel output })
            output.ManualTrim += milliseconds;
    }

    private void ImportPreset(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Localizer.Format("Import"),
            Filter = PresetFilter(),
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            if (new FileInfo(dialog.FileName).Length > 128 * 1024)
                throw new InvalidDataException();
            model.ImportPreset(File.ReadAllText(dialog.FileName));
            model.SetStatus("PresetImported");
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or
            FormatException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            Debug.WriteLine(exception);
            model.SetStatus("ImportFailed");
        }
    }

    private void ExportPreset(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = Localizer.Format("Export"),
            Filter = PresetFilter(),
            DefaultExt = ".json",
            FileName = "multisong-equalizer.json",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            File.WriteAllText(dialog.FileName, model.ExportPreset());
            model.SetStatus("PresetExported");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(exception);
            model.SetStatus("ExportFailed");
        }
    }

    private static string PresetFilter() => $"{Localizer.Format("PresetDialogName")} (*.json)|*.json";
}
