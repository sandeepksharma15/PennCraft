using System.IO;
using System.Windows;
using PennCraft.Desktop.Windows;

namespace PennCraft.Desktop;

internal sealed partial class WorkspaceController
{
    private SettingsDialog? settingsDialog;

    internal bool CanHandleActivation => settingsDialog is not null || (!disposed && !WorkspaceBusy && pens.All(pen => pen.CanExit)
        && !System.Windows.Interop.ComponentDispatcher.IsThreadModal);

    internal void OpenSettings()
    {
        if (disposed) return;
        if (settingsDialog is not null) { settingsDialog.Activate(); return; }
        if (WorkspaceBusy || pens.Any(pen => !pen.CanExit))
        {
            MessageBox.Show("Finish the current operation before opening Settings.", "PennCraft");
            return;
        }
        layoutBusy = true;
        try
        {
            DismissPreview();
            settingsDialog = new SettingsDialog(new StartupPreference(new StartupRegistration(), Environment.ProcessPath ?? string.Empty),
                settings.CreationEnabled, SaveCreationPreference, LayoutDialogOwner, updates, InstallUpdate);
            settingsDialog.ShowDialog();
        }
        finally { settingsDialog = null; layoutBusy = false; }
    }

    private bool SaveCreationPreference(bool enabled)
    {
        var next = settings with { CreationEnabled = enabled };
        try { store.Save(next); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { Diagnostics.Write("Desktop creation preference could not be saved: " + exception.Message); return false; }
        settings = next;
        gesture.Enabled = enabled;
        DismissPreview();
        return true;
    }
}
