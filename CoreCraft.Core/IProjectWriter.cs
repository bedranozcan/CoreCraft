using CoreCraft.Core.Models;

namespace CoreCraft.Core;

public interface IProjectWriter
{
    GenerationResult Write(
        string targetDirectory,
        IReadOnlyList<PlannedFolder> folders,
        IReadOnlyList<RenderedFile> files);
}
