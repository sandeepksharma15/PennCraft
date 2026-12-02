using System.Windows;
using System.Windows.Threading;
using PennCraft.Desktop.Windows;

namespace PennCraft.Desktop;

internal sealed partial class WorkspaceController
{
    private readonly DispatcherTimer displayTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DisplayChangeTracker displayChanges = new();
    private readonly MonitorProfileStore monitorProfiles;
    private bool displayReadFailureReported;

    private void StartDisplayMonitoring()
    {
        displayTimer.Tick += CheckDisplayConfiguration;
        displayTimer.Start();
    }

    private void CheckDisplayConfiguration(object? sender, EventArgs e)
    {
        if (disposed) return;
        DisplayConfiguration display;
        try
        {
            display = DesktopGeometry.CaptureDisplay();
            displayReadFailureReported = false;
        }
        catch (Exception exception) when (SavedLayoutTransaction.Expected(exception))
        {
            displayChanges.Unavailable();
            if (!displayReadFailureReported) Diagnostics.Write("Display configuration unavailable: " + exception.Message);
            displayReadFailureReported = true;
            return;
        }
        if (!displayChanges.Observe(display.Stamp) || !ReadyForSavedLayout()
            || System.Windows.Interop.ComponentDispatcher.IsThreadModal) return;

        // Complete before showing any modal UI: the dispatcher can reenter while a prompt is open.
        var offerProfile = displayChanges.IsNewSetup;
        displayChanges.Complete(display.Stamp);
        SavedLayout? offered = null;
        layoutBusy = true;
        try
        {
            DismissPreview();
            var current = pens.ToDictionary(pen => pen.PenId, pen => pen.CapturePresentation());
            var recovery = DisplayRecoveryPlanner.Plan(current, display);
            if (recovery.Count != 0)
            {
                if (ApplySavedLayout(recovery, display.Stamp) is null) return;
                undoLayout = null;
                undoSavedLayout = null;
                current = pens.ToDictionary(pen => pen.PenId, pen => pen.CapturePresentation());
            }
            if (!offerProfile) return; // A query retry must not repeat a declined offer for an unchanged setup.
            var binding = monitorProfiles.Load().SingleOrDefault(profile => profile.DisplayStamp == display.Stamp);
            if (binding is null) return;
            offered = savedLayouts.Load().SingleOrDefault(layout => layout.Id == binding.LayoutId
                && layout.DisplayStamp == display.Stamp);
            if (offered is null)
            {
                foreach (var pen in pens) pen.SetTransferStatus("The monitor profile's saved layout is missing. Re-link it in Monitor profiles.");
                return;
            }
            if (!DisplayRecoveryPlanner.NeedsRestore(offered, current)) return;
            var choice = MessageBox.Show(
                $"Use saved layout “{offered.Name}” for this monitor setup?{Environment.NewLine}{Environment.NewLine}This restores container presentation; files and folder connections stay unchanged.",
                "Monitor profile", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (choice != MessageBoxResult.Yes || disposed || DesktopGeometry.DisplayLayoutStamp() != display.Stamp)
                offered = null;
        }
        catch (Exception exception) when (SavedLayoutTransaction.Expected(exception))
        {
            offered = null;
            MessageBox.Show("The display change could not be fully processed. Saved layouts and profile records were retained. "
                + exception.Message, "PennCraft");
        }
        finally { layoutBusy = false; }
        if (offered is not null) RestoreSavedLayout(offered.Id);
    }

    private void ManageMonitorProfiles()
    {
        if (!ReadyForSavedLayout()) { MessageBox.Show("Finish current operations before opening monitor profiles.", "PennCraft"); return; }
        layoutBusy = true;
        try
        {
            DismissPreview();
            var display = DesktopGeometry.CaptureDisplay();
            new MonitorProfilesDialog(monitorProfiles, savedLayouts, display, DesktopGeometry.DisplayLayoutStamp, LayoutDialogOwner).ShowDialog();
        }
        catch (Exception exception) when (SavedLayoutTransaction.Expected(exception))
        {
            MessageBox.Show("Monitor profiles could not be opened. Records were retained. " + exception.Message, "PennCraft");
        }
        finally { layoutBusy = false; }
    }

    private void RecoverPensToScreen()
    {
        if (!ReadyForSavedLayout()) { MessageBox.Show("Finish current operations before recovering Pens.", "PennCraft"); return; }
        layoutBusy = true;
        try
        {
            var display = DesktopGeometry.CaptureDisplay();
            var changes = DisplayRecoveryPlanner.Plan(pens.ToDictionary(pen => pen.PenId, pen => pen.CapturePresentation()), display);
            if (changes.Count != 0 && ApplySavedLayout(changes, display.Stamp) is not null)
            {
                undoLayout = null;
                undoSavedLayout = null;
            }
        }
        catch (Exception exception) when (SavedLayoutTransaction.Expected(exception))
        {
            MessageBox.Show("Pens could not be recovered to the screen. " + exception.Message, "PennCraft");
        }
        finally { layoutBusy = false; }
    }
}
