using System.IO;
using PennCraft.Desktop.Windows;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using PennCraft.Desktop.Updates;

namespace PennCraft.Desktop;

internal sealed partial class WorkspaceController
{
    private readonly HttpClient updateHttp = UpdateClient.CreateHttpClient();
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private UpdateManager? updates;
    private bool installingUpdate;

    private void StartUpdates()
    {
        var version = ReleaseVersion.Parse(AppInfo.Version);
        if (version is null) { Diagnostics.Write("Update checks disabled for an unrecognized development version."); return; }
        updates = new UpdateManager(new UpdatePreferencesStore(Path.Combine(AppInfo.DataDirectory, "updates.json"), version.IsPrerelease),
            new UpdateClient(updateHttp), version, InstallationKind.Current(), Path.Combine(AppInfo.DataDirectory, "Updates"));
        updateTimer.Tick += CheckUpdates;
        updateTimer.Start();
    }

    private async void CheckUpdates(object? sender, EventArgs e)
    {
        try { await CheckUpdatesAsync(); }
        catch (Exception exception)
        {
            updateTimer.Stop();
            Diagnostics.Write("Automatic update checking stopped: " + exception);
            if (!disposed) updates?.Report("Automatic update checking stopped after an error. Check now or review desktop.log.");
        }
    }

    private async Task CheckUpdatesAsync()
    {
        if (disposed || installingUpdate || updates is null || !CanHandleActivation
            || System.Windows.Interop.ComponentDispatcher.IsThreadModal) return;
        await updates.CheckAsync(false);
        if (!disposed && updates.ShouldNotify && !WorkspaceBusy && pens.All(pen => pen.CanExit)
            && !System.Windows.Interop.ComponentDispatcher.IsThreadModal)
        {
            tray.NotifyUpdate(updates.Available!.Version.ToString(), OpenSettings);
            updates.MarkNotified();
        }
    }

    private async void InstallUpdate(DownloadedUpdate download)
    {
        try { await InstallUpdateAsync(download); }
        catch (Exception exception)
        {
            ClearPendingInstaller();
            Diagnostics.Write("Update installation could not be prepared: " + exception);
            if (!disposed) updates?.Report("Setup could not be prepared. The current installation was retained. " + exception.Message);
        }
    }

    private void ClearPendingInstaller()
    {
        if (app is App pennCraft)
        {
            pennCraft.PendingInstaller?.Dispose();
            pennCraft.PendingInstaller = null;
        }
    }

    private async Task InstallUpdateAsync(DownloadedUpdate download)
    {
        if (disposed || installingUpdate || updates is null || updates.IsBusy
            || updates.Kind != UpdatePackageKind.Installer || !ReferenceEquals(updates.Downloaded, download)) return;
        if (pens.Any(pen => !pen.CanExit))
        { updates.Report("Finish the current file or window operation before installing."); return; }
        if (MessageBox.Show("Install this verified update? PennCraft will save your workspace and close. "
            + "Setup will guide you and offer to launch the updated app. You can cancel setup and reopen the current app.",
            "Update PennCraft", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        installingUpdate = true;
        PreparedInstaller? prepared = null;
        try
        {
            prepared = await PreparedInstaller.PrepareAsync(download, CancellationToken.None);
            if (disposed || pens.Any(pen => !pen.CanExit)) { updates.Report("Finish the current operation before installing."); return; }
            if (pens.Any(pen => !pen.FlushBeforeUpdate()))
            { updates.Report("The workspace could not be saved. The update was not started."); return; }
            store.Save(settings);
            if (app is not App pennCraft) { updates.Report("Setup can only be started by the PennCraft app."); return; }
            pennCraft.PendingInstaller = prepared;
            prepared = null; // App retains the verified lease until setup starts after its locks are released.
            settingsDialog?.Close();
            Dispose();
            foreach (var pen in pens) pen.ExitApplication();
            app.Shutdown();
        }
        catch (Exception exception) when (UpdateManager.Expected(exception))
        { ClearPendingInstaller(); updates.Report("The update could not be prepared. The current app is unchanged. " + exception.Message); }
        finally { prepared?.Dispose(); installingUpdate = false; }
    }
}
