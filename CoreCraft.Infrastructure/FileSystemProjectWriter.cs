using System.Text;
using CoreCraft.Core;
using CoreCraft.Core.Models;

namespace CoreCraft.Infrastructure;

public class FileSystemProjectWriter : IProjectWriter
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    public GenerationResult Write(
        string targetDirectory,
        IReadOnlyList<PlannedFolder> folders,
        IReadOnlyList<RenderedFile> files)
    {
        if (string.IsNullOrWhiteSpace(targetDirectory))
        {
            throw new ArgumentException("Target directory is required.", nameof(targetDirectory));
        }

        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(files);

        var fullTargetDirectory = NormalizeTargetDirectory(targetDirectory);

        if (Directory.Exists(fullTargetDirectory) || File.Exists(fullTargetDirectory))
        {
            throw new IOException($"Target directory already exists: '{fullTargetDirectory}'.");
        }

        var validatedFolders = ValidateFolders(fullTargetDirectory, folders);
        var validatedFiles = ValidateFiles(fullTargetDirectory, files, validatedFolders);

        var createdDirectories = new List<string>(validatedFolders.Count);
        var createdDirectoryPaths = new HashSet<string>(PathComparer);
        var createdFiles = new List<string>(validatedFiles.Count);
        var targetCreated = false;

        try
        {
            Directory.CreateDirectory(fullTargetDirectory);
            targetCreated = true;

            foreach (var folder in validatedFolders)
            {
                if (!createdDirectoryPaths.Add(folder.FullPath))
                {
                    continue;
                }

                Directory.CreateDirectory(folder.FullPath);
                createdDirectories.Add(folder.RelativePath);
            }

            foreach (var file in validatedFiles)
            {
                EnsureParentDirectories(
                    fullTargetDirectory,
                    file.FullPath,
                    createdDirectoryPaths,
                    createdDirectories);

                using var stream = new FileStream(
                    file.FullPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None);
                using var writer = new StreamWriter(stream, Utf8NoBom);
                writer.Write(file.Content);

                createdFiles.Add(file.RelativePath);
            }

            return new GenerationResult
            {
                TargetDirectory = fullTargetDirectory,
                CreatedDirectories = createdDirectories,
                CreatedFiles = createdFiles
            };
        }
        catch
        {
            if (targetCreated)
            {
                TryCleanupDirectory(fullTargetDirectory);
            }

            throw;
        }
    }

    private static List<ValidatedPath> ValidateFolders(
        string fullTargetDirectory,
        IReadOnlyList<PlannedFolder> folders)
    {
        var validated = new List<ValidatedPath>(folders.Count);
        var seen = new HashSet<string>(PathComparer);

        foreach (var folder in folders)
        {
            if (folder is null)
            {
                throw new ArgumentException("Folder entry cannot be null.", nameof(folders));
            }

            var resolved = ResolveSafeRelativePath(fullTargetDirectory, folder.RelativePath, "folder path");
            if (seen.Add(resolved.FullPath))
            {
                validated.Add(resolved);
            }
        }

        return validated;
    }

    private static List<ValidatedFile> ValidateFiles(
        string fullTargetDirectory,
        IReadOnlyList<RenderedFile> files,
        IReadOnlyList<ValidatedPath> validatedFolders)
    {
        var folderPaths = new HashSet<string>(
            validatedFolders.Select(folder => folder.FullPath),
            PathComparer);
        var seenFiles = new HashSet<string>(PathComparer);
        var validated = new List<ValidatedFile>(files.Count);

        foreach (var file in files)
        {
            if (file is null)
            {
                throw new ArgumentException("File entry cannot be null.", nameof(files));
            }

            if (file.Content is null)
            {
                throw new ArgumentException(
                    $"Content for file '{file.RelativeFilePath}' cannot be null.",
                    nameof(files));
            }

            var resolved = ResolveSafeRelativePath(fullTargetDirectory, file.RelativeFilePath, "file path");

            if (!seenFiles.Add(resolved.FullPath))
            {
                throw new InvalidOperationException($"Duplicate file path detected: '{file.RelativeFilePath}'.");
            }

            if (folderPaths.Contains(resolved.FullPath))
            {
                throw new InvalidOperationException(
                    $"File path '{file.RelativeFilePath}' conflicts with a planned directory.");
            }

            validated.Add(new ValidatedFile(resolved.FullPath, resolved.RelativePath, file.Content));
        }

        return validated;
    }

    private static ValidatedPath ResolveSafeRelativePath(
        string fullTargetDirectory,
        string relativePath,
        string pathDescription)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new ArgumentException($"The {pathDescription} cannot be empty.");
        }

        if (relativePath.Contains('\0'))
        {
            throw new InvalidOperationException($"Invalid character in {pathDescription}: '{relativePath}'.");
        }

        if (IsAbsoluteOrRooted(relativePath))
        {
            throw new InvalidOperationException($"Absolute paths are not allowed for {pathDescription}: '{relativePath}'.");
        }

        var rawSegments = relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (rawSegments.Length == 0)
        {
            throw new ArgumentException($"The {pathDescription} '{relativePath}' does not contain any valid segments.");
        }

        var normalizedSegments = new List<string>(rawSegments.Length);

        foreach (var segment in rawSegments)
        {
            if (segment == "..")
            {
                throw new InvalidOperationException($"Path traversal is not allowed in {pathDescription}: '{relativePath}'.");
            }

            if (segment == ".")
            {
                continue;
            }

            normalizedSegments.Add(segment);
        }

        if (normalizedSegments.Count == 0)
        {
            throw new InvalidOperationException($"The {pathDescription} '{relativePath}' must point inside the target directory.");
        }

        var combinedPath = Path.Combine([fullTargetDirectory, .. normalizedSegments]);
        var fullPath = Path.GetFullPath(combinedPath);
        var normalizedRoot = EnsureTrailingSeparator(fullTargetDirectory);

        if (!fullPath.StartsWith(normalizedRoot, PathComparison))
        {
            throw new InvalidOperationException(
                $"The {pathDescription} '{relativePath}' escapes the target directory.");
        }

        return new ValidatedPath(fullPath, string.Join('/', normalizedSegments));
    }

    private static void EnsureParentDirectories(
        string fullTargetDirectory,
        string fullFilePath,
        HashSet<string> createdDirectoryPaths,
        List<string> createdDirectories)
    {
        var parentDirectory = Path.GetDirectoryName(fullFilePath);
        if (string.IsNullOrEmpty(parentDirectory) ||
            string.Equals(parentDirectory, fullTargetDirectory, PathComparison))
        {
            return;
        }

        var missingDirectories = new Stack<string>();
        var current = parentDirectory;

        while (!string.IsNullOrEmpty(current) &&
               !string.Equals(current, fullTargetDirectory, PathComparison) &&
               !createdDirectoryPaths.Contains(current))
        {
            missingDirectories.Push(current);
            current = Path.GetDirectoryName(current);
        }

        Directory.CreateDirectory(parentDirectory);

        while (missingDirectories.Count > 0)
        {
            var createdPath = missingDirectories.Pop();
            if (createdDirectoryPaths.Add(createdPath))
            {
                var relativePath = Path.GetRelativePath(fullTargetDirectory, createdPath)
                    .Replace(Path.DirectorySeparatorChar, '/')
                    .Replace(Path.AltDirectorySeparatorChar, '/');
                createdDirectories.Add(relativePath);
            }
        }
    }

    private static string NormalizeTargetDirectory(string targetDirectory)
    {
        var fullPath = Path.GetFullPath(targetDirectory);
        var root = Path.GetPathRoot(fullPath);

        if (!string.IsNullOrEmpty(root) && string.Equals(fullPath, root, PathComparison))
        {
            return fullPath;
        }

        return Path.TrimEndingDirectorySeparator(fullPath);
    }

    private static string EnsureTrailingSeparator(string directoryPath)
    {
        return Path.EndsInDirectorySeparator(directoryPath)
            ? directoryPath
            : directoryPath + Path.DirectorySeparatorChar;
    }

    private static bool IsAbsoluteOrRooted(string path)
    {
        if (Path.IsPathRooted(path))
        {
            return true;
        }

        if (path.StartsWith('/') || path.StartsWith('\\'))
        {
            return true;
        }

        return path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':';
    }

    private static void TryCleanupDirectory(string directoryPath)
    {
        try
        {
            if (Directory.Exists(directoryPath))
            {
                Directory.Delete(directoryPath, recursive: true);
            }
        }
        catch
        {
            // Preserve the original failure exception if best-effort cleanup cannot finish.
        }
    }

    private sealed record ValidatedPath(string FullPath, string RelativePath);

    private sealed record ValidatedFile(string FullPath, string RelativePath, string Content);
}
