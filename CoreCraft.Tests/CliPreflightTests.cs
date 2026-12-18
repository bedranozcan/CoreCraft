using CoreCraft.Cli;
using CoreCraft.Core.Models;

namespace CoreCraft.Tests;

public sealed class CliPreflightTests : IDisposable
{
    private readonly string _testRoot;

    public CliPreflightTests()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), "CoreCraft.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
    }

    [Theory]
    [InlineData(ProjectType.WebApi, true)]
    [InlineData(ProjectType.WorkerService, false)]
    [InlineData(ProjectType.ClassLibrary, false)]
    public void IsSupportedProjectType_ReturnsExpectedResult(ProjectType projectType, bool expected)
    {
        Assert.Equal(expected, CliPreflight.IsSupportedProjectType(projectType));
    }

    [Theory]
    [InlineData(ArchitectureType.CleanArchitecture, true)]
    [InlineData(ArchitectureType.NLayer, false)]
    [InlineData(ArchitectureType.VerticalSlice, false)]
    public void IsSupportedArchitecture_ReturnsExpectedResult(ArchitectureType architecture, bool expected)
    {
        Assert.Equal(expected, CliPreflight.IsSupportedArchitecture(architecture));
    }

    [Fact]
    public void ResolveTargetDirectory_TrimsOutputDirectoryAndCombinesProjectName()
    {
        var outputWithWhitespace = $"  {_testRoot}  ";

        var resolved = CliPreflight.ResolveTargetDirectory(outputWithWhitespace, "BillingApi");

        Assert.Equal(Path.GetFullPath(Path.Combine(_testRoot, "BillingApi")), resolved);
    }

    [Fact]
    public void TargetExists_DetectsExistingDirectoryAndExistingFile()
    {
        var missingPath = Path.Combine(_testRoot, "MissingApp");
        var existingDirectory = Path.Combine(_testRoot, "ExistingDir");
        var existingFile = Path.Combine(_testRoot, "ExistingFile");

        Directory.CreateDirectory(existingDirectory);
        File.WriteAllText(existingFile, "occupied");

        Assert.False(CliPreflight.TargetExists(missingPath));
        Assert.True(CliPreflight.TargetExists(existingDirectory));
        Assert.True(CliPreflight.TargetExists(existingFile));
    }

    [Fact]
    public void GetWindowsLongPathWarning_WhenPathIsShort_ReturnsNull()
    {
        var targetDirectory = @"C:\src\ShortApp";

        var warning = CliPreflight.GetWindowsLongPathWarning(targetDirectory, "ShortApp", isWindows: true);

        Assert.Null(warning);
    }

    [Fact]
    public void GetWindowsLongPathWarning_WhenWindowsPathApproachesLimit_ReturnsWarning()
    {
        var projectName = "VeryLongEnterpriseOrderManagementService";
        var targetDirectory = Path.Combine(@"C:\Users\Developer\source\repos\nested\folder\structure", projectName);

        var warning = CliPreflight.GetWindowsLongPathWarning(targetDirectory, projectName, isWindows: true);

        Assert.NotNull(warning);
        Assert.Contains("MAX_PATH", warning);
        Assert.Contains("260", warning);
    }

    [Fact]
    public void GetWindowsLongPathWarning_WhenNotWindows_ReturnsNullEvenForLongPath()
    {
        var projectName = "VeryLongEnterpriseOrderManagementService";
        var targetDirectory = Path.Combine(@"C:\Users\Developer\source\repos\nested\folder\structure", projectName);

        var warning = CliPreflight.GetWindowsLongPathWarning(targetDirectory, projectName, isWindows: false);

        Assert.Null(warning);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testRoot))
        {
            Directory.Delete(_testRoot, recursive: true);
        }
    }
}
