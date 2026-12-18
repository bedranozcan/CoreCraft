namespace CoreCraft.Core.Models;

public class GenerationResult
{
    public required string TargetDirectory { get; set; }

    public required IReadOnlyList<string> CreatedDirectories { get; set; }

    public required IReadOnlyList<string> CreatedFiles { get; set; }
}
