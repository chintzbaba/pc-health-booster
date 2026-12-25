using PCHealthBooster.Services;

namespace PCHealthBooster.Tests;

public class StartupAndPageFileTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --tray", @"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\Program Files\App\app.exe -min", @"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\my.exe.files\app.EXE", @"C:\my.exe.files\app.EXE")]
    [InlineData("rundll32.exe shell32.dll,Run", "rundll32.exe")]
    [InlineData("\"broken", null)]
    [InlineData("", null)]
    public void ExtractExecutable(string command, string? expected) => Assert.Equal(expected, StartupService.ExtractExecutable(command));

    [Theory]
    [InlineData("com.todesktop.25020447d4kq915", @"C:\a\p.exe", "Perplexity", "Perplexity")]
    [InlineData("Tool.lnk", null, null, "Tool")]
    [InlineData("MyScript", @"C:\Windows\System32\cmd.exe", "Windows Command Processor", "MyScript")]
    [InlineData("Discord", @"C:\a\Update.exe", "Some updater", "Discord")]
    public void FriendlyName(string name, string? exe, string? description, string expected) =>
        Assert.Equal(expected, new StartupEntry(name, "x", StartupSource.UserRun, true, "", false, exe, description).FriendlyName);

    [Fact]
    public void ApprovedState_MatchesTaskManagerFormat()
    {
        Assert.True(StartupService.IsApproved(null));
        Assert.True(StartupService.IsApproved([2, 0, 0, 0]));
        Assert.True(StartupService.IsApproved([6, 0, 0, 0]));
        Assert.False(StartupService.IsApproved([3, 0, 0, 0]));
        Assert.True(StartupService.IsApproved(StartupService.BuildState(true, DateTime.UtcNow)));
        Assert.False(StartupService.IsApproved(StartupService.BuildState(false, DateTime.UtcNow)));
        Assert.Equal(12, StartupService.BuildState(false, DateTime.UtcNow).Length);
    }

    [Fact]
    public void PageFile_ParsesWindowsFormats()
    {
        Assert.True(PageFileService.IsAutomatic([@"?:\pagefile.sys"]));
        Assert.Null(PageFileService.ParseCustom([@"?:\pagefile.sys"], @"C:\"));
        Assert.Null(PageFileService.ParseCustom([@"c:\pagefile.sys 0 0"], @"C:\"));
        Assert.Equal((4096, 8192), PageFileService.ParseCustom([@"d:\pagefile.sys 1 2", @"c:\pagefile.sys 4096 8192"], @"C:\"));
    }

    [Fact]
    public void PageFile_CustomKeepsOtherDrives() =>
        Assert.Equal([@"C:\pagefile.sys 2048 4096", @"D:\pagefile.sys 1024 1024"],
            PageFileService.WithCustom([@"?:\pagefile.sys", @"c:\pagefile.sys 1 2", @"D:\pagefile.sys 1024 1024"], @"C:\", 2048, 4096));

    [Theory]
    [InlineData(4096, 8192, true)]
    [InlineData(512, 8192, false)]     // too small
    [InlineData(8192, 4096, false)]    // reversed
    [InlineData(4096, 30000, false)]   // more than 3x RAM
    [InlineData(4096, 17000, false)]   // not enough disk
    public void PageFile_Validation(int initial, int maximum, bool valid)
    {
        var state = new PageFileState(true, null, null, AllocatedMb: 1000, 0, TotalRamMb: 8192, FreeDiskMb: 20000);
        Assert.Equal(valid, PageFileService.Validate(initial, maximum, state) is null);
    }
}
