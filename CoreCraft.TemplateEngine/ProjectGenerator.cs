using CoreCraft.Core;
using CoreCraft.Core.Models;

namespace CoreCraft.TemplateEngine;

public class ProjectGenerator : IProjectGenerator
{
    private readonly IGenerationPlanner _planner;
    private readonly ITemplateRenderer _renderer;
    private readonly IProjectWriter _writer;

    public ProjectGenerator(
        IGenerationPlanner planner,
        ITemplateRenderer renderer,
        IProjectWriter writer)
    {
        ArgumentNullException.ThrowIfNull(planner);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(writer);

        _planner = planner;
        _renderer = renderer;
        _writer = writer;
    }

    public GenerationResult Generate(ProjectConfiguration configuration)
    {
        ValidateConfiguration(configuration);

        var plan = _planner.CreatePlan(configuration);
        var targetDirectory = Path.Combine(plan.Configuration.OutputDirectory, plan.SolutionName);
        var renderedFiles = _renderer.Render(plan);

        return _writer.Write(targetDirectory, plan.Folders, renderedFiles);
    }

    private static void ValidateConfiguration(ProjectConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ProjectNameValidator.Validate(configuration.ProjectName, nameof(configuration));

        if (string.IsNullOrWhiteSpace(configuration.OutputDirectory))
        {
            throw new ArgumentException("Output directory is required.", nameof(configuration));
        }
    }
}
