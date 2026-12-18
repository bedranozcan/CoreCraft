namespace CoreCraft.Core.Models;

public class GenerationPlan
{
    public required ProjectConfiguration Configuration { get; set; }

    public required string SolutionName { get; set; }

    public required IReadOnlyList<PlannedProject> Projects { get; set; }

    public required IReadOnlyList<PlannedFolder> Folders { get; set; }

    public required IReadOnlyList<PlannedFile> Files { get; set; }
}
