using System.IO;
using PennCraft.Desktop.Windows;
using Microsoft.Win32;

namespace PennCraft.Desktop.Updates;

internal static class InstallationKind
{
    internal const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{C904B0DD-C743-4B66-8235-8A0AC163770B}_is1";

    internal static UpdatePackageKind Current()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return Matches(AppContext.BaseDirectory, key?.GetValue("InstallLocation") as string)
                ? UpdatePackageKind.Installer : UpdatePackageKind.Portable;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
        {
            Diagnostics.Write("Installation type unavailable: " + exception.GetType().Name);
            return UpdatePackageKind.Portable;
        }
    }

    internal static bool Matches(string applicationDirectory, string? registeredDirectory)
    {
        if (string.IsNullOrWhiteSpace(registeredDirectory) || !Path.IsPathFullyQualified(registeredDirectory)) return false;
        return string.Equals(Path.GetFullPath(applicationDirectory).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(registeredDirectory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    }
}
