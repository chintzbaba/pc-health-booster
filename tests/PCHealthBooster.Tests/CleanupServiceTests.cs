using PCHealthBooster.Services;

namespace PCHealthBooster.Tests;

public sealed class CleanupServiceTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"pchb-{Guid.NewGuid():N}")).FullName;
    private readonly CleanupService _service = new();

    public void Dispose()
    {
        foreach (var f in new DirectoryInfo(_root).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })) f.IsReadOnly = false;
        Directory.Delete(_root, true);
    }

    private string Create(string relative, int bytes = 100, int ageDays = 5)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        File.SetCreationTimeUtc(path, DateTime.UtcNow.AddDays(-ageDays));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-ageDays));
        return path;
    }

    private CleanupCategory Category(string folder = "junk", string[]? excluded = null, string? process = null) =>
        new("test", "Test", "", true, [new(Path.Combine(_root, folder), TimeSpan.FromDays(1), excluded)], process);

    [Fact]
    public async Task ScanAndClean_AgreeAndLeaveOtherFoldersAlone()
    {
        string[] junk = [Create(@"junk\a.tmp"), Create(@"junk\deep\er\b.tmp", 300)];
        var keep = Create("keep.txt");

        Assert.Equal(new CleanupScan(400, 2), await _service.ScanAsync(Category()));
        var result = await _service.CleanAsync(Category());

        Assert.Equal((400, 2, 0), (result.BytesFreed, result.FilesDeleted, result.FilesSkipped));
        Assert.All(junk, f => Assert.False(File.Exists(f)));
        Assert.True(File.Exists(keep));
        Assert.True(Directory.Exists(Path.Combine(_root, "junk")));
    }

    [Fact]
    public async Task RecentFiles_AreKept_EvenWithAnOldWriteTime()
    {
        var recent = Create(@"junk\new.tmp", ageDays: 0);
        var extracted = Create(@"junk\extracted.tmp");
        File.SetCreationTimeUtc(extracted, DateTime.UtcNow);

        await _service.CleanAsync(Category());

        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(extracted));
    }

    [Fact]
    public async Task LockedFile_IsSkippedAndCounted()
    {
        var locked = Create(@"junk\locked.tmp");
        using (File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = await _service.CleanAsync(Category());
            Assert.Equal((0, 1), (result.FilesDeleted, result.FilesSkipped));
        }
        Assert.True(File.Exists(locked));
    }

    [Fact]
    public async Task ReadOnlyFile_IsRemoved()
    {
        var file = Create(@"junk\ro.tmp");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        await _service.CleanAsync(Category());
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task Links_AreNeverFollowed()
    {
        var precious = Create(@"documents\precious.docx");
        Directory.CreateDirectory(Path.Combine(_root, "junk"));
        Directory.CreateSymbolicLink(Path.Combine(_root, "junk", "link"), Path.Combine(_root, "documents"));
        Directory.CreateSymbolicLink(Path.Combine(_root, "linked-root"), Path.Combine(_root, "documents"));

        await _service.CleanAsync(Category());
        await _service.CleanAsync(Category("linked-root"));

        Assert.True(File.Exists(precious));
    }

    [Fact]
    public async Task ExcludedFolder_IsKept()
    {
        var kept = Create(@"junk\.net\app\lib.dll");
        await _service.CleanAsync(Category(excluded: [".net"]));
        Assert.True(File.Exists(kept));
    }

    [Fact]
    public async Task RunningBrowser_IsNotTouched()
    {
        var file = Create(@"junk\cache");
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var result = await _service.CleanAsync(Category(process: self.ProcessName));
        Assert.NotNull(result.Note);
        Assert.True(File.Exists(file));
    }

    public static TheoryData<string> UnsafeFolders => new()
    {
        @"C:\", @"C:\Users", @"relative\path",
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Temp"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", "..")
    };

    [Theory, MemberData(nameof(UnsafeFolders))]
    public void ImportantFolders_AreRefused(string path) => Assert.False(CleanupService.IsSafeRoot(path), path);

    [Fact]
    public void EveryBuiltInTarget_PassesTheSafetyCheck() =>
        Assert.All(_service.GetCategories().SelectMany(c => c.Targets), t => Assert.True(CleanupService.IsSafeRoot(t.Root), t.Root));
}
