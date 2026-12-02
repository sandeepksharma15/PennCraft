using System.Windows;
using System.Windows.Controls;

namespace PennCraft.Desktop;

internal sealed record MonitorProfileRow(string Stamp, string Label);

internal sealed class MonitorProfilesDialog : Window
{
    private readonly MonitorProfileStore profiles;
    private readonly SavedLayoutStore layouts;
    private readonly DisplayConfiguration display;
    private readonly Func<string> currentStamp;
    private readonly ComboBox choices = new() { DisplayMemberPath = nameof(SavedLayout.Name), MinWidth = 240 };
    private readonly ListBox bindings = new() { DisplayMemberPath = nameof(MonitorProfileRow.Label), MinHeight = 100, MaxHeight = 160 };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
    private readonly Button link;
    private readonly Button remove;

    internal MonitorProfilesDialog(MonitorProfileStore profiles, SavedLayoutStore layouts,
        DisplayConfiguration display, Func<string> currentStamp, Window? owner)
    {
        this.profiles = profiles;
        this.layouts = layouts;
        this.display = display;
        this.currentStamp = currentStamp;
        Title = "Monitor profiles";
        Icon = AppInfo.CreateWindowIcon();
        System.Windows.Automation.AutomationProperties.SetName(choices, "Saved layout for current monitor setup");
        System.Windows.Automation.AutomationProperties.SetName(bindings, "Linked monitor profiles");
        if (owner is not null) Owner = owner;
        Width = 560;
        Height = 480;
        MinHeight = 320;
        MinWidth = 420;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = false;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = $"Current setup: {display.Monitors.Length} display(s). Link a saved layout for this setup.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        });
        panel.Children.Add(choices);
        link = new Button { Content = "Link selected layout to this setup", Margin = new Thickness(0, 8, 0, 12), Padding = new Thickness(8) };
        link.Click += (_, _) => Link();
        panel.Children.Add(link);
        panel.Children.Add(new TextBlock { Text = "Linked profiles", Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(bindings);
        remove = new Button { Content = "Remove selected link", Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(8) };
        remove.Click += (_, _) => Remove();
        panel.Children.Add(remove);
        panel.Children.Add(status);
        panel.Children.Add(new TextBlock
        {
            Text = "Save a named layout first. A matching profile is offered when a setup returns; it never switches without asking. Off-screen recovery is automatic and does not unhide containers.",
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(new Button { Content = "Close", IsCancel = true, IsDefault = true, Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(8) });
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        choices.SelectionChanged += (_, _) => link.IsEnabled = choices.SelectedItem is SavedLayout;
        bindings.SelectionChanged += (_, _) => remove.IsEnabled = bindings.SelectedItem is MonitorProfileRow;
        Reload();
    }

    private void Reload()
    {
        var saved = layouts.Load();
        var linked = profiles.Load();
        choices.ItemsSource = saved.Where(layout => layout.DisplayStamp == display.Stamp).ToArray();
        var existing = linked.SingleOrDefault(profile => profile.DisplayStamp == display.Stamp);
        choices.SelectedItem = saved.FirstOrDefault(layout => layout.Id == existing?.LayoutId && layout.DisplayStamp == display.Stamp)
            ?? choices.Items.OfType<SavedLayout>().FirstOrDefault();
        bindings.ItemsSource = linked.Select(profile => new MonitorProfileRow(profile.DisplayStamp,
            (saved.FirstOrDefault(layout => layout.Id == profile.LayoutId)?.Name ?? "(deleted saved layout)")
            + (profile.DisplayStamp == display.Stamp ? " — current setup" : " — other setup"))).ToArray();
        bindings.SelectedIndex = bindings.Items.Count > 0 ? 0 : -1;
        link.IsEnabled = choices.SelectedItem is SavedLayout;
        remove.IsEnabled = bindings.SelectedItem is MonitorProfileRow;
        status.Text = choices.Items.Count == 0 ? "No saved layout matches this setup. Save the current layout, then reopen Monitor profiles." : string.Empty;
    }

    private void Link()
    {
        if (choices.SelectedItem is not SavedLayout selected) return;
        try
        {
            if (currentStamp() != display.Stamp) { status.Text = "The display setup changed. Close and reopen this window."; return; }
            var fresh = layouts.Load().SingleOrDefault(layout => layout.Id == selected.Id)
                ?? throw new InvalidOperationException("The selected saved layout was deleted.");
            profiles.Bind(display.Stamp, fresh);
            Reload();
            status.Text = "Linked. PennCraft will offer this layout when the setup returns or on a future startup.";
        }
        catch (Exception exception) when (SavedLayoutTransaction.Expected(exception)) { status.Text = exception.Message; }
    }

    private void Remove()
    {
        if (bindings.SelectedItem is not MonitorProfileRow selected) return;
        try { profiles.Remove(selected.Stamp); Reload(); status.Text = "Removed the link. The saved layout and containers are unchanged."; }
        catch (Exception exception) when (SavedLayoutTransaction.Expected(exception)) { status.Text = exception.Message; }
    }
}
