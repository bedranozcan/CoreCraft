using CoreCraft.Core.Models;

namespace CoreCraft.Cli;

public static class CliPreflight
{
    public const int WindowsLongPathWarningThreshold = 240;

    public static bool IsSupportedProjectType(ProjectType projectType)
    {
        return projectType == ProjectType.WebApi;
    }

    public static bool IsSupportedArchitecture(ArchitectureType architecture)
    {
        return architecture == ArchitectureType.CleanArchitecture;
    }

    public static string ResolveTargetDirectory(string outputDirectory, string projectName)
    {
        return Path.GetFullPath(Path.Combine(outputDirectory.Trim(), projectName));
    }

    public static bool TargetExists(string targetDirectory)
    {
        return Directory.Exists(targetDirectory) || File.Exists(targetDirectory);
    }

    public static int EstimateLongestBuildPathLength(string targetDirectory, string projectName)
    {
        var longestProjectName = $"{projectName}.Infrastructure";
        var longestArtifactPath = Path.Combine(
            targetDirectory,
            "src",
            longestProjectName,
            "obj",
            "Debug",
            "net10.0",
            $"{longestProjectName}.AssemblyInfo.cs");

        return longestArtifactPath.Length;
    }

    public static string? GetWindowsLongPathWarning(
        string targetDirectory,
        string projectName,
        bool isWindows)
    {
        if (!isWindows)
        {
            return null;
        }

        var estimatedLength = EstimateLongestBuildPathLength(targetDirectory, projectName);
        if (estimatedLength < WindowsLongPathWarningThreshold)
        {
            return null;
        }

        return $"Estimated build path length is {estimatedLength} characters, which is close to or exceeds the Windows 260-character MAX_PATH limit. Consider using a shorter project name or output directory.";
    }
}
