using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PennCraft.Desktop.Windows;

namespace PennCraft.Desktop;

internal sealed class SettingsDialog : Window
{
    internal readonly CheckBox Startup = new() { Content = "Start PennCraft when Windows starts", Margin = new Thickness(0, 10, 0, 6) };
    internal readonly CheckBox Creation = new() { Content = "Create Pens by drawing a rectangle on the desktop", Margin = new Thickness(0, 6, 0, 10) };
    internal readonly Button Apply = new() { Content = "Apply", MinWidth = 80, Margin = new Thickness(6) };
    internal readonly TextBlock Status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    internal SettingsDialog(StartupPreference startup, bool creationEnabled, Func<bool, bool> saveCreation, Window? owner = null, Updates.UpdateManager? updates = null, Action<Updates.DownloadedUpdate>? installUpdate = null)
    {
        Title = "PennCraft Settings";
        Icon = AppInfo.CreateWindowIcon();
        Owner = owner;
        Width = 540; Height = updates is null ? 350 : 650; MinWidth = 360; MinHeight = 280;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        Creation.IsChecked = creationEnabled;
        var startupLoaded = false;
        var startupEnabled = false;
        try
        {
            startupEnabled = startup.Enabled;
            Startup.IsChecked = startupEnabled;
            startupLoaded = true;
            if (startupEnabled && !startup.UsesCurrentExecutable)
                Status.Text = "Startup points to another copy. Apply to use this copy.";
        }
        catch (Exception exception) when (SettingsError(exception))
        {
            Startup.IsEnabled = false;
            Status.Text = "Windows startup settings could not be read. " + exception.Message;
        }
        AutomationProperties.SetName(Startup, "Start PennCraft when Windows starts");
        AutomationProperties.SetName(Creation, "Desktop rectangle creation");
        var close = new Button { Content = "Close", IsCancel = true, MinWidth = 80, Margin = new Thickness(6) };
        close.Click += (_, _) => Close();
        var updatePanel = updates is null ? null : new UpdateSettingsPanel(updates, installUpdate ?? (_ => { }));
        Closed += (_, _) => updatePanel?.Dispose();
        Apply.Click += (_, _) =>
        {
            try
            {
                if (startupLoaded)
                {
                    var enabled = Startup.IsChecked == true;
                    // Explicit Apply also repairs a moved portable app's startup path.
                    if (enabled || enabled != startupEnabled) startup.SetEnabled(enabled);
                    startupEnabled = enabled;
                }
                if (!saveCreation(Creation.IsChecked == true))
                {
                    Status.Text = "Desktop creation could not be saved. The startup choice was applied.";
                    return;
                }
                if (updatePanel is not null && !updatePanel.SaveOptions())
                { Status.Text = "Startup/desktop choices applied. Update preferences could not be saved; finish any update check or download first."; return; }
                Status.Text = "Settings saved.";
            }
            catch (Exception exception) when (SettingsError(exception))
            { Status.Text = "Settings could not be fully applied. " + exception.Message; }
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(Apply); buttons.Children.Add(close);
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Settings apply to all Pens and Folder Portals.", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(Startup);
        panel.Children.Add(new TextBlock { Text = "Starts at sign-in for your Windows account. Windows Startup Apps can disable it. Keep a portable copy in a permanent folder.", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(Creation);
        if (updatePanel is not null) panel.Children.Add(updatePanel);
        panel.Children.Add(buttons); panel.Children.Add(Status);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private static bool SettingsError(Exception exception) => exception is IOException or UnauthorizedAccessException
        or SecurityException or InvalidOperationException or ArgumentException;
}
