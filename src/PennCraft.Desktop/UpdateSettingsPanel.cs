using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using PennCraft.Desktop.Updates;

namespace PennCraft.Desktop;

/// <summary>One view of the workspace's updater. Closing Settings does not discard a verified download.</summary>
internal sealed class UpdateSettingsPanel : StackPanel, IDisposable
{
    private readonly UpdateManager manager;
    private readonly Action<DownloadedUpdate> install;
    private bool disposed;
    internal readonly CheckBox Automatic = new() { Content = "Automatically check for updates", Margin = new Thickness(0, 8, 0, 4) };
    internal readonly CheckBox Betas = new() { Content = "Include beta releases", Margin = new Thickness(0, 4, 0, 8) };
    internal readonly Button Check = Button("Check now");
    internal readonly Button Download = Button("Download update");
    internal readonly Button Install = Button("Install update…");
    internal readonly Button Folder = Button("Open download folder");
    private readonly Button remind = Button("Remind me later");
    private readonly Button skip = Button("Skip this version");
    private readonly Button notes = Button("Release notes");
    private readonly Button cancel = Button("Cancel");
    private readonly Button releases = Button("All releases");
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBlock summary = new() { TextWrapping = TextWrapping.Wrap, MaxHeight = 90 };
    private readonly ProgressBar progress = new() { Height = 8, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 4, 0, 8) };

    internal UpdateSettingsPanel(UpdateManager manager, Action<DownloadedUpdate> install)
    {
        this.manager = manager; this.install = install;
        Automatic.IsChecked = manager.Preferences.AutomaticChecks;
        Betas.IsChecked = manager.Preferences.IncludePrereleases;
        Children.Add(new Separator { Margin = new Thickness(0, 12, 0, 8) });
        Children.Add(new TextBlock { Text = "Updates", FontWeight = FontWeights.Bold });
        Children.Add(new TextBlock { Text = $"Current version: {AppInfo.Version} · {(manager.Kind == UpdatePackageKind.Installer ? "Installed copy" : "Portable/development copy")}", TextWrapping = TextWrapping.Wrap });
        Children.Add(Automatic); Children.Add(Betas);
        Children.Add(new TextBlock { Text = "Apply saves these preferences. Checks run at most daily. Downloads and installation require your choice.", TextWrapping = TextWrapping.Wrap });
        var commands = new WrapPanel();
        foreach (var button in new[] { Check, Download, Install, Folder, notes, remind, skip, cancel, releases }) commands.Children.Add(button);
        Children.Add(commands); Children.Add(progress); Children.Add(status); Children.Add(summary);
        Automatic.Checked += (_, _) => Render(); Automatic.Unchecked += (_, _) => Render();
        Betas.Checked += (_, _) => Render(); Betas.Unchecked += (_, _) => Render();
        Check.Click += async (_, _) => { if (!Dirty) await manager.CheckAsync(true); };
        Download.Click += async (_, _) =>
        {
            progress.Value = 0;
            await manager.DownloadAsync(new Progress<int>(value => { if (!disposed) progress.Value = value; }));
        };
        Install.Click += (_, _) => { if (!Dirty && manager.Downloaded is { } downloaded) this.install(downloaded); };
        Folder.Click += async (_, _) =>
        {
            if (manager.Downloaded is not { } downloaded) return;
            try
            {
                using var verified = await UpdatePackage.OpenVerifiedAsync(downloaded, CancellationToken.None);
                using var process = Process.Start(new ProcessStartInfo(Path.GetDirectoryName(downloaded.Path)!) { UseShellExecute = true });
            }
            catch (Exception exception) when (UpdateManager.Expected(exception) || exception is System.ComponentModel.Win32Exception)
            { manager.Report("The download folder could not be opened. " + exception.Message); }
        };
        notes.Click += (_, _) =>
        {
            if (manager.Available is { } release && AppInfo.OpenWebsite(release.Page.AbsoluteUri) is { } error) manager.Report(error);
        };
        releases.Click += (_, _) => { if (AppInfo.OpenWebsite(AppInfo.RepositoryUrl + "/releases") is { } error) manager.Report(error); };
        remind.Click += (_, _) => manager.RemindLater();
        skip.Click += (_, _) => manager.SkipVersion();
        cancel.Click += (_, _) => manager.Cancel();
        manager.Changed += Changed;
        Render();
    }

    private bool Dirty => Automatic.IsChecked != manager.Preferences.AutomaticChecks || Betas.IsChecked != manager.Preferences.IncludePrereleases;
    internal bool SaveOptions() => manager.SaveOptions(Automatic.IsChecked == true, Betas.IsChecked == true);
    private void Changed(object? sender, EventArgs e) => Render();

    private void Render()
    {
        if (disposed) return;
        var ready = manager.PreferencesAvailable && !manager.IsBusy;
        Automatic.IsEnabled = ready; Betas.IsEnabled = ready;
        Check.IsEnabled = ready && !Dirty;
        Download.IsEnabled = ready && !Dirty && manager.Available is not null;
        Download.Content = manager.Downloaded is null ? "Download update" : "Download again";
        Install.Visibility = manager.Kind == UpdatePackageKind.Installer ? Visibility.Visible : Visibility.Collapsed;
        Install.IsEnabled = ready && !Dirty && manager.Downloaded is not null;
        Folder.Visibility = manager.Kind == UpdatePackageKind.Portable ? Visibility.Visible : Visibility.Collapsed;
        Folder.IsEnabled = ready && !Dirty && manager.Downloaded is not null;
        notes.IsEnabled = manager.Available is not null;
        remind.IsEnabled = ready && manager.Available is not null;
        skip.IsEnabled = ready && manager.Available is not null;
        cancel.IsEnabled = manager.IsBusy;
        status.Text = Dirty ? "Apply update preferences before checking or downloading." : manager.Status;
        summary.Text = manager.Available?.Notes ?? "";
    }

    private static Button Button(string title) => new() { Content = title, Margin = new Thickness(0, 6, 6, 0), Padding = new Thickness(8, 4, 8, 4) };
    public void Dispose() { disposed = true; manager.Changed -= Changed; }
}
