using System.IO;
using PennCraft.Desktop.Windows;
using Xunit;

namespace PennCraft.Desktop.Tests;

public sealed class StartupPreferenceTests
{
    internal sealed class Registration : IStartupRegistration
    {
        internal string? Command;
        internal bool Fail;
        public string? Read() => Command;
        public void Write(string? command)
        {
            if (Fail) throw new UnauthorizedAccessException("Access denied");
            Command = command;
        }
    }

    [Fact]
    public void StartupIsOptInQuotesPathAndCanBeRepointedOrDisabled()
    {
        var registration = new Registration();
        var preference = new StartupPreference(registration, @"C:\Apps with spaces\PennCraft.exe");
        Assert.False(preference.Enabled);
        preference.SetEnabled(true);
        Assert.Equal("\"C:\\Apps with spaces\\PennCraft.exe\" --startup", registration.Command);
        Assert.True(preference.UsesCurrentExecutable);
        var relocated = new StartupPreference(registration, @"D:\Portable\PennCraft.exe");
        Assert.True(relocated.Enabled);
        Assert.False(relocated.UsesCurrentExecutable);
        relocated.SetEnabled(true);
        Assert.True(relocated.UsesCurrentExecutable);
        registration.Fail = true;
        Assert.Throws<UnauthorizedAccessException>(() => relocated.SetEnabled(false));
        Assert.True(relocated.Enabled);
        registration.Fail = false;
        relocated.SetEnabled(false);
        Assert.Null(registration.Command);
    }

    [Theory]
    [InlineData("PennCraft.exe")]
    [InlineData(@"C:\dotnet.exe")]
    [InlineData("C:\\Bad\"path\\PennCraft.exe")]
    public void InvalidCommandsAreRejected(string executable)
    {
        Assert.Throws<InvalidOperationException>(() => StartupPreference.Command(executable));
    }

    [Fact]
    public void LongRunCommandsAreRejected()
    {
        Assert.Throws<InvalidOperationException>(() => StartupPreference.Command("C:\\" + new string('a', 250) + "\\PennCraft.exe"));
    }
}
