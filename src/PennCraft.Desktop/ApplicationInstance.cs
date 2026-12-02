using System.IO;
using System.Security.Principal;

namespace PennCraft.Desktop;

/// <summary>The file lease protects workspace data; the per-user event requests UI in the existing process.</summary>
internal sealed class ApplicationInstance : IDisposable
{
    private readonly FileStream lease;
    private readonly EventWaitHandle activation;
    internal static string ActivationName => @"Local\PennCraft.Activate." + WindowsIdentity.GetCurrent().User!.Value;

    internal ApplicationInstance(string directory, string activationName)
    {
        Directory.CreateDirectory(directory);
        lease = new FileStream(Path.Combine(directory, "instance.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        try { activation = new EventWaitHandle(false, EventResetMode.AutoReset, activationName); }
        catch { lease.Dispose(); throw; }
    }

    internal bool TakeActivation() => activation.WaitOne(0);

    internal static bool IsSharingViolation(IOException exception) =>
        (exception.HResult & 0xffff) is 32 or 33;

    internal static async Task<bool> RequestActivationAsync(string name)
    {
        // The owner may still be starting. Keep the signal queued until it can open Settings.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try { using var signal = EventWaitHandle.OpenExisting(name); return signal.Set(); }
            catch (WaitHandleCannotBeOpenedException) { await Task.Delay(100); }
            catch (UnauthorizedAccessException) { return false; }
        }
        return false;
    }

    public void Dispose() { activation.Dispose(); lease.Dispose(); }
}
