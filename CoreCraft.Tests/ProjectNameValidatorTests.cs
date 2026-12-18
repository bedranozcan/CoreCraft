using System.Diagnostics;
using CoreCraft.Core;
using CoreCraft.Core.Models;
using CoreCraft.TemplateEngine;

namespace CoreCraft.Tests;

public class ProjectNameValidatorTests
{
    [Theory]
    [InlineData("SampleApp")]
    [InlineData("Order_Service_2")]
    [InlineData("A")]
    [InlineData("InventoryApi")]
    public void TryValidate_WithValidNames_ReturnsTrue(string projectName)
    {
        var isValid = ProjectNameValidator.TryValidate(projectName, out var errorMessage);

        Assert.True(isValid);
        Assert.Equal(string.Empty, errorMessage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" SampleApp")]
    [InlineData("SampleApp ")]
    [InlineData("Sample App")]
    [InlineData("Sample-App")]
    [InlineData("Sample.App")]
    [InlineData("1SampleApp")]
    [InlineData("_SampleApp")]
    [InlineData("ÖrnekProje")]
    [InlineData("../escape")]
    [InlineData(@"..\escape")]
    [InlineData("sub/project")]
    [InlineData(@"sub\project")]
    [InlineData("C:project")]
    [InlineData("Sample\0App")]
    [InlineData("CON")]
    [InlineData("nul")]
    [InlineData("COM1")]
    [InlineData("lpt9")]
    [InlineData("class")]
    [InlineData("namespace")]
    [InlineData("int")]
    public void TryValidate_WithInvalidNames_ReturnsFalse(string? projectName)
    {
        var isValid = ProjectNameValidator.TryValidate(projectName, out var errorMessage);

        Assert.False(isValid);
        Assert.False(string.IsNullOrWhiteSpace(errorMessage));
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData(@"..\escape")]
    [InlineData("My App")]
    [InlineData("CON")]
    [InlineData("namespace")]
    public void GenerationPlanner_WhenProjectNameIsInvalid_ThrowsArgumentException(string projectName)
    {
        var planner = new GenerationPlanner();
        var configuration = CreateConfiguration(projectName);

        Assert.Throws<ArgumentException>(() => planner.CreatePlan(configuration));
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData(@"..\escape")]
    [InlineData("My App")]
    [InlineData("AUX")]
    [InlineData("class")]
    public void ProjectGenerator_WhenProjectNameIsInvalid_ThrowsWithoutCallingDependencies(string projectName)
    {
        var configuration = CreateConfiguration(projectName);
        var plannerCalled = false;
        var rendererCalled = false;
        var writerCalled = false;

        var generator = new ProjectGenerator(
            new CallbackPlanner(() => plannerCalled = true),
            new CallbackRenderer(() => rendererCalled = true),
            new CallbackWriter(() => writerCalled = true));

        Assert.Throws<ArgumentException>(() => generator.Generate(configuration));

        Assert.False(plannerCalled);
        Assert.False(rendererCalled);
        Assert.False(writerCalled);
    }

    [Fact]
    public void GenerationPlanner_WhenConfigurationIsNull_ThrowsArgumentNullException()
    {
        var planner = new GenerationPlanner();

        Assert.Throws<ArgumentNullException>(() => planner.CreatePlan(null!));
    }

    private static ProjectConfiguration CreateConfiguration(string projectName)
    {
        return new ProjectConfiguration
        {
            ProjectName = projectName,
            OutputDirectory = @"C:\Output",
            ProjectType = ProjectType.WebApi,
            Architecture = ArchitectureType.CleanArchitecture,
            ApiStyle = ApiStyle.Controller,
            DatabaseProvider = DatabaseProvider.PostgreSQL,
            Orm = OrmType.EntityFrameworkCore,
            UseAuthentication = true
        };
    }

    private sealed class CallbackPlanner(Action onCall) : IGenerationPlanner
    {
        public GenerationPlan CreatePlan(ProjectConfiguration configuration)
        {
            onCall();
            throw new UnreachableException();
        }
    }

    private sealed class CallbackRenderer(Action onCall) : ITemplateRenderer
    {
        public IReadOnlyList<RenderedFile> Render(GenerationPlan plan)
        {
            onCall();
            throw new UnreachableException();
        }
    }

    private sealed class CallbackWriter(Action onCall) : IProjectWriter
    {
        public GenerationResult Write(
            string targetDirectory,
            IReadOnlyList<PlannedFolder> folders,
            IReadOnlyList<RenderedFile> files)
        {
            onCall();
            throw new UnreachableException();
        }
    }
}
