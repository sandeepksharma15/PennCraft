using System.IO;
using Xunit;

namespace PennCraft.Desktop.Tests;

public sealed class ApplicationInstanceTests
{
    [Fact]
    public async Task DuplicateLeaseSignalsOwnerAndReleasedLockFileDoesNotBlockRestart()
    {
        var root = Path.Combine(Path.GetTempPath(), "PennCraft-instance-tests", Guid.NewGuid().ToString("N"));
        var name = @"Local\PennCraft.Tests." + Guid.NewGuid().ToString("N");
        try
        {
            using (var first = new ApplicationInstance(root, name))
            {
                var duplicate = Assert.Throws<IOException>(() => new ApplicationInstance(root, name));
                Assert.True(ApplicationInstance.IsSharingViolation(duplicate));
                Assert.True(await ApplicationInstance.RequestActivationAsync(name));
                Assert.True(first.TakeActivation());
                Assert.False(first.TakeActivation());
                Assert.False(ApplicationInstance.IsSharingViolation(new IOException("Disk failure")));
            }
            Assert.True(File.Exists(Path.Combine(root, "instance.lock")));
            using var restarted = new ApplicationInstance(root, name);
            Assert.False(restarted.TakeActivation());
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task ActivationCanArriveWhileOwnerIsStarting()
    {
        var root = Path.Combine(Path.GetTempPath(), "PennCraft-instance-tests", Guid.NewGuid().ToString("N"));
        var name = @"Local\PennCraft.Tests." + Guid.NewGuid().ToString("N");
        try
        {
            var requested = ApplicationInstance.RequestActivationAsync(name);
            using var first = new ApplicationInstance(root, name);
            Assert.True(await requested);
            Assert.True(first.TakeActivation());
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
