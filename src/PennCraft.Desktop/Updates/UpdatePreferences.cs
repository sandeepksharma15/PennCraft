using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using PennCraft.Desktop.Infrastructure;

namespace PennCraft.Desktop.Updates;

internal sealed record UpdatePreferences
{
    [JsonRequired] public int Version { get; init; } = 1;
    [JsonRequired] public bool AutomaticChecks { get; init; } = true;
    [JsonRequired] public bool IncludePrereleases { get; init; }
    public DateTimeOffset? LastAttemptUtc { get; init; }
    public DateTimeOffset? RemindAfterUtc { get; init; }
    public string? SkippedVersion { get; init; }

    internal bool IsDue(DateTimeOffset now) => AutomaticChecks
        && (LastAttemptUtc is null || LastAttemptUtc > now || now - LastAttemptUtc >= TimeSpan.FromDays(1));
}

internal sealed class UpdatePreferencesStore(string path, bool includePrereleases)
{
    internal UpdatePreferences Load()
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { return new() { IncludePrereleases = includePrereleases }; }
        catch (DirectoryNotFoundException) { return new() { IncludePrereleases = includePrereleases }; }
        if ((attributes & FileAttributes.ReparsePoint) != 0 || new FileInfo(path).Length > 16384)
            throw new InvalidDataException("Update settings are invalid. The file was retained.");
        var value = JsonSerializer.Deserialize<UpdatePreferences>(File.ReadAllText(path));
        if (value is not { Version: 1 } || (value.SkippedVersion is not null && ReleaseVersion.Parse(value.SkippedVersion) is null))
            throw new InvalidDataException("Update settings are invalid. The file was retained.");
        return value;
    }

    internal void Save(UpdatePreferences value)
    {
        // A corrupt/unreadable existing file must never be silently replaced by defaults.
        _ = Load();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        AtomicJsonFile.Write(path, value);
    }
}
