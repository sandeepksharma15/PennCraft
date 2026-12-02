using System.IO;
using Microsoft.Win32;

namespace PennCraft.Desktop.Windows;

internal interface IStartupRegistration
{
    string? Read();
    void Write(string? command);
}

/// <summary>Only PennCraft's opt-in, current-user Run entry is owned here.</summary>
internal sealed class StartupRegistration : IStartupRegistration
{
    internal const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string ValueName = "PennCraft";
    public string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    }
    public void Write(string? command)
    {
        if (command is null)
        {
            using var existing = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            existing?.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }
}

internal sealed class StartupPreference(IStartupRegistration registration, string executable)
{
    internal bool Enabled => registration.Read() is not null;
    internal bool UsesCurrentExecutable => string.Equals(registration.Read(), Command(executable), StringComparison.OrdinalIgnoreCase);

    internal void SetEnabled(bool enabled) => registration.Write(enabled ? Command(executable) : null);

    internal static string Command(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.Contains('"')
            || !string.Equals(Path.GetFileName(executable), "PennCraft.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Enable startup from the installed app or extracted PennCraft.exe.");
        var command = $"\"{executable}\" --startup";
        if (command.Length > 260)
            throw new InvalidOperationException("The app path is too long for Windows startup. Move the portable app to a shorter path.");
        return command;
    }
}
