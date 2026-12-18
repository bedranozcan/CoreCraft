using CoreCraft.Core;
using CoreCraft.Core.Models;
using CoreCraft.TemplateEngine;

namespace CoreCraft.Tests;

public class GenerationContractsTests
{
    [Fact]
    public void RenderedFile_PreservesRelativeFilePathAndContent()
    {
        var file = new RenderedFile
        {
            RelativeFilePath = "src/SampleApp.Api/Program.cs",
            Content = "// generated"
        };

        Assert.Equal("src/SampleApp.Api/Program.cs", file.RelativeFilePath);
        Assert.Equal("// generated", file.Content);
    }

    [Fact]
    public void GenerationResult_PreservesTargetDirectoryAndCreatedItems()
    {
        var result = new GenerationResult
        {
            TargetDirectory = @"C:\Output\SampleApp",
            CreatedDirectories = ["src", "src/SampleApp.Api"],
            CreatedFiles = ["SampleApp.slnx", "src/SampleApp.Api/Program.cs"]
        };

        Assert.Equal(@"C:\Output\SampleApp", result.TargetDirectory);
        Assert.Equal(["src", "src/SampleApp.Api"], result.CreatedDirectories);
        Assert.Equal(["SampleApp.slnx", "src/SampleApp.Api/Program.cs"], result.CreatedFiles);
    }

    [Fact]
    public void Contracts_ComposeCleanlyWithGenerationPlanner()
    {
        var configuration = new ProjectConfiguration
        {
            ProjectName = "SampleApp",
            OutputDirectory = @"C:\Output",
            ProjectType = ProjectType.WebApi,
            Architecture = ArchitectureType.CleanArchitecture,
            ApiStyle = ApiStyle.Controller,
            DatabaseProvider = DatabaseProvider.PostgreSQL,
            Orm = OrmType.EntityFrameworkCore,
            UseAuthentication = true
        };

        IGenerationPlanner planner = new GenerationPlanner();
        ITemplateRenderer renderer = new StubTemplateRenderer();
        IProjectWriter writer = new StubProjectWriter();
        IProjectGenerator generator = new StubProjectGenerator(planner, renderer, writer);

        var result = generator.Generate(configuration);

        Assert.Equal(Path.Combine(@"C:\Output", "SampleApp"), result.TargetDirectory);
        Assert.Equal(9, result.CreatedDirectories.Count);
        Assert.Equal(11, result.CreatedFiles.Count);
        Assert.Contains("SampleApp.slnx", result.CreatedFiles);
    }

    private sealed class StubTemplateRenderer : ITemplateRenderer
    {
        public IReadOnlyList<RenderedFile> Render(GenerationPlan plan)
        {
            return plan.Files
                .Select(file => new RenderedFile
                {
                    RelativeFilePath = file.RelativeFilePath,
                    Content = file.TemplateKey
                })
                .ToArray();
        }
    }

    private sealed class StubProjectWriter : IProjectWriter
    {
        public GenerationResult Write(
            string targetDirectory,
            IReadOnlyList<PlannedFolder> folders,
            IReadOnlyList<RenderedFile> files)
        {
            return new GenerationResult
            {
                TargetDirectory = targetDirectory,
                CreatedDirectories = folders.Select(folder => folder.RelativePath).ToArray(),
                CreatedFiles = files.Select(file => file.RelativeFilePath).ToArray()
            };
        }
    }

    private sealed class StubProjectGenerator(
        IGenerationPlanner planner,
        ITemplateRenderer renderer,
        IProjectWriter writer) : IProjectGenerator
    {
        public GenerationResult Generate(ProjectConfiguration configuration)
        {
            var plan = planner.CreatePlan(configuration);
            var targetDirectory = Path.Combine(plan.Configuration.OutputDirectory, plan.SolutionName);
            var renderedFiles = renderer.Render(plan);
            return writer.Write(targetDirectory, plan.Folders, renderedFiles);
        }
    }
}
