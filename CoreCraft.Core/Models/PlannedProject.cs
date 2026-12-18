namespace CoreCraft.Core.Models;

public class PlannedProject
{
    public required string Name { get; set; }

    public required string RelativeDirectoryPath { get; set; }

    public required GeneratedProjectKind Kind { get; set; }

    public required IReadOnlyList<string> ProjectReferences { get; set; }
}

public enum GeneratedProjectKind
{
    ClassLibrary,
    Web,
    Worker
}
