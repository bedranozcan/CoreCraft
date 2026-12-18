using System.Text;
using CoreCraft.Core;
using CoreCraft.Core.Models;
using CoreCraft.Infrastructure;

namespace CoreCraft.Tests;

public sealed class FileSystemProjectWriterTests : IDisposable
{
    private readonly string _testRoot;
    private readonly IProjectWriter _writer = new FileSystemProjectWriter();

    public FileSystemProjectWriterTests()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), "CoreCraft.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
    }

    [Fact]
    public void Write_CreatesPlannedDirectoriesAndFilesInTargetDirectory()
    {
        var targetDirectory = Path.Combine(_testRoot, "SampleApp");
        var folders = new[]
        {
            new PlannedFolder { RelativePath = "src" },
            new PlannedFolder { RelativePath = "src/SampleApp.Domain" },
            new PlannedFolder { RelativePath = "src/SampleApp.Api" }
        };
        var files = new[]
        {
            new RenderedFile { RelativeFilePath = "SampleApp.slnx", Content = "<Solution />" },
            new RenderedFile { RelativeFilePath = "src/SampleApp.Api/Program.cs", Content = "// entry" }
        };

        var result = _writer.Write(targetDirectory, folders, files);

        Assert.Equal(Path.GetFullPath(targetDirectory), result.TargetDirectory);
        Assert.Equal(["src", "src/SampleApp.Domain", "src/SampleApp.Api"], result.CreatedDirectories);
        Assert.Equal(["SampleApp.slnx", "src/SampleApp.Api/Program.cs"], result.CreatedFiles);

        Assert.True(Directory.Exists(Path.Combine(targetDirectory, "src", "SampleApp.Domain")));
        Assert.True(Directory.Exists(Path.Combine(targetDirectory, "src", "SampleApp.Api")));
        Assert.Equal("<Solution />", File.ReadAllText(Path.Combine(targetDirectory, "SampleApp.slnx")));
        Assert.Equal("// entry", File.ReadAllText(Path.Combine(targetDirectory, "src", "SampleApp.Api", "Program.cs")));
    }

    [Fact]
    public void Write_PreservesUtf8CharactersWithoutBom()
    {
        var targetDirectory = Path.Combine(_testRoot, "Utf8App");
        const string expectedContent = "Merhaba dünya! ğüşiöçİĞÜŞÖÇ — € ✓";
        var files = new[]
        {
            new RenderedFile { RelativeFilePath = "notes.txt", Content = expectedContent }
        };

        _writer.Write(targetDirectory, [], files);

        var filePath = Path.Combine(targetDirectory, "notes.txt");
        var rawBytes = File.ReadAllBytes(filePath);

        Assert.False(
            rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF,
            "File should be written as UTF-8 without BOM.");
        Assert.Equal(expectedContent, Encoding.UTF8.GetString(rawBytes));
    }

    [Fact]
    public void Write_WhenTargetDirectoryAlreadyExists_ThrowsAndLeavesExistingFilesUntouched()
    {
        var targetDirectory = Path.Combine(_testRoot, "ExistingApp");
        Directory.CreateDirectory(targetDirectory);
        var sentinelFile = Path.Combine(targetDirectory, "existing.txt");
        File.WriteAllText(sentinelFile, "keep-me");

        var files = new[]
        {
            new RenderedFile { RelativeFilePath = "new.txt", Content = "should-not-exist" }
        };

        Assert.Throws<IOException>(() => _writer.Write(targetDirectory, [], files));

        Assert.Equal("keep-me", File.ReadAllText(sentinelFile));
        Assert.False(File.Exists(Path.Combine(targetDirectory, "new.txt")));
    }

    [Fact]
    public void Write_WhenTargetPathIsExistingFile_ThrowsAndLeavesFileUntouched()
    {
        var targetPath = Path.Combine(_testRoot, "occupied");
        File.WriteAllText(targetPath, "original");

        Assert.Throws<IOException>(() => _writer.Write(targetPath, [], []));

        Assert.Equal("original", File.ReadAllText(targetPath));
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("src/../../outside.txt")]
    [InlineData("src/../safe.txt")]
    [InlineData(@"..\outside.txt")]
    public void Write_WhenFilePathContainsTraversal_ThrowsAndCreatesNoOutput(string maliciousPath)
    {
        var targetDirectory = Path.Combine(_testRoot, "TraversalApp");
        var files = new[]
        {
            new RenderedFile { RelativeFilePath = "valid.txt", Content = "ok" },
            new RenderedFile { RelativeFilePath = maliciousPath, Content = "bad" }
        };

        Assert.Throws<InvalidOperationException>(() => _writer.Write(targetDirectory, [], files));

        Assert.False(Directory.Exists(targetDirectory));
        Assert.False(File.Exists(Path.Combine(_testRoot, "outside.txt")));
    }

    [Fact]
    public void Write_WhenFolderPathContainsTraversal_ThrowsAndCreatesNoOutput()
    {
        var targetDirectory = Path.Combine(_testRoot, "TraversalFolderApp");
        var folders = new[]
        {
            new PlannedFolder { RelativePath = "../escaped" }
        };

        Assert.Throws<InvalidOperationException>(() => _writer.Write(targetDirectory, folders, []));

        Assert.False(Directory.Exists(targetDirectory));
        Assert.False(Directory.Exists(Path.Combine(_testRoot, "escaped")));
    }

    [Theory]
    [InlineData("/etc/passwd")]
    [InlineData(@"\Windows\Temp\evil.txt")]
    [InlineData(@"C:\Temp\evil.txt")]
    [InlineData("C:relative.txt")]
    public void Write_WhenPathIsAbsolute_ThrowsAndCreatesNoOutput(string absolutePath)
    {
        var targetDirectory = Path.Combine(_testRoot, "AbsolutePathApp");
        var files = new[]
        {
            new RenderedFile { RelativeFilePath = absolutePath, Content = "bad" }
        };

        Assert.Throws<InvalidOperationException>(() => _writer.Write(targetDirectory, [], files));

        Assert.False(Directory.Exists(targetDirectory));
    }

    [Theory]
    [InlineData("src/Program.cs", "src/Program.cs")]
    [InlineData("src/Program.cs", @"src\Program.cs")]
    public void Write_WhenDuplicateFilePathIsProvided_ThrowsAndCreatesNoOutput(string firstPath, string secondPath)
    {
        var targetDirectory = Path.Combine(_testRoot, "DuplicateApp");
        var files = new[]
        {
            new RenderedFile { RelativeFilePath = firstPath, Content = "first" },
            new RenderedFile { RelativeFilePath = secondPath, Content = "second" }
        };

        var exception = Assert.Throws<InvalidOperationException>(() => _writer.Write(targetDirectory, [], files));

        Assert.Contains("Duplicate", exception.Message);
        Assert.False(Directory.Exists(targetDirectory));
    }

    [Fact]
    public void Write_WhenFileConflictsWithPlannedFolder_ThrowsAndCreatesNoOutput()
    {
        var targetDirectory = Path.Combine(_testRoot, "ConflictApp");
        var folders = new[]
        {
            new PlannedFolder { RelativePath = "src" }
        };
        var files = new[]
        {
            new RenderedFile { RelativeFilePath = "src", Content = "conflict" }
        };

        Assert.Throws<InvalidOperationException>(() => _writer.Write(targetDirectory, folders, files));

        Assert.False(Directory.Exists(targetDirectory));
    }

    [Fact]
    public void Write_WithEmptyFoldersAndFiles_CreatesEmptyTargetDirectory()
    {
        var targetDirectory = Path.Combine(_testRoot, "EmptyApp");

        var result = _writer.Write(targetDirectory, [], []);

        Assert.Equal(Path.GetFullPath(targetDirectory), result.TargetDirectory);
        Assert.Empty(result.CreatedDirectories);
        Assert.Empty(result.CreatedFiles);
        Assert.True(Directory.Exists(targetDirectory));
        Assert.Empty(Directory.EnumerateFileSystemEntries(targetDirectory));
    }

    [Fact]
    public void Write_WithFileInUnlistedParentFolder_CreatesParentDirectoryAndReportsIt()
    {
        var targetDirectory = Path.Combine(_testRoot, "ImplicitDirApp");
        var files = new[]
        {
            new RenderedFile { RelativeFilePath = "src/Nested/Item.cs", Content = "// nested" }
        };

        var result = _writer.Write(targetDirectory, [], files);

        Assert.Equal(["src", "src/Nested"], result.CreatedDirectories);
        Assert.Equal(["src/Nested/Item.cs"], result.CreatedFiles);
        Assert.True(File.Exists(Path.Combine(targetDirectory, "src", "Nested", "Item.cs")));
    }

    [Fact]
    public void Write_WhenWriteFailsMidway_RemovesPartialTargetDirectory()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var targetDirectory = Path.Combine(_testRoot, "RollbackApp");
        var folders = new[]
        {
            new PlannedFolder { RelativePath = "src" }
        };
        var files = new[]
        {
            new RenderedFile { RelativeFilePath = "src/valid.cs", Content = "// created first" },
            new RenderedFile { RelativeFilePath = "src/invalid|name.cs", Content = "// fails on Windows" }
        };

        Assert.ThrowsAny<Exception>(() => _writer.Write(targetDirectory, folders, files));

        Assert.False(Directory.Exists(targetDirectory));
    }

    public void Dispose()
    {
        if (Directory.Exists(_testRoot))
        {
            Directory.Delete(_testRoot, recursive: true);
        }
    }
}
