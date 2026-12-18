using CoreCraft.Core;
using CoreCraft.Core.Models;
using CoreCraft.TemplateEngine;

namespace CoreCraft.Tests;

public class GenerationPlannerTests
{
    private readonly IGenerationPlanner _planner = new GenerationPlanner();

    [Fact]
    public void CreatePlan_WhenWebApiCleanArchitecture_PlansFourExpectedProjects()
    {
        var configuration = CreateValidConfiguration();

        var plan = _planner.CreatePlan(configuration);

        Assert.Equal(4, plan.Projects.Count);

        var domain = plan.Projects[0];
        Assert.Equal("SampleApp.Domain", domain.Name);
        Assert.Equal("src/SampleApp.Domain", domain.RelativeDirectoryPath);
        Assert.Equal(GeneratedProjectKind.ClassLibrary, domain.Kind);
        Assert.Empty(domain.ProjectReferences);

        var application = plan.Projects[1];
        Assert.Equal("SampleApp.Application", application.Name);
        Assert.Equal("src/SampleApp.Application", application.RelativeDirectoryPath);
        Assert.Equal(GeneratedProjectKind.ClassLibrary, application.Kind);
        Assert.Equal(["SampleApp.Domain"], application.ProjectReferences);

        var infrastructure = plan.Projects[2];
        Assert.Equal("SampleApp.Infrastructure", infrastructure.Name);
        Assert.Equal("src/SampleApp.Infrastructure", infrastructure.RelativeDirectoryPath);
        Assert.Equal(GeneratedProjectKind.ClassLibrary, infrastructure.Kind);
        Assert.Equal(["SampleApp.Application"], infrastructure.ProjectReferences);

        var api = plan.Projects[3];
        Assert.Equal("SampleApp.Api", api.Name);
        Assert.Equal("src/SampleApp.Api", api.RelativeDirectoryPath);
        Assert.Equal(GeneratedProjectKind.Web, api.Kind);
        Assert.Equal(["SampleApp.Application", "SampleApp.Infrastructure"], api.ProjectReferences);
    }

    [Fact]
    public void CreatePlan_WhenWebApiCleanArchitecture_PreservesConfigurationAndSolutionName()
    {
        var configuration = CreateValidConfiguration(
            projectName: "BillingApi",
            outputDirectory: @"C:\Projects\BillingApi");

        var plan = _planner.CreatePlan(configuration);

        Assert.Same(configuration, plan.Configuration);
        Assert.Equal("BillingApi", plan.SolutionName);
        Assert.Equal(@"C:\Projects\BillingApi", plan.Configuration.OutputDirectory);
    }

    [Theory]
    [InlineData("OrderService", @"C:\output\orders")]
    [InlineData("Inventory_Api", "./generated/inventory")]
    public void CreatePlan_UsesProjectNameForAllNamesAndRelativeOutputPaths(
        string projectName,
        string outputDirectory)
    {
        var configuration = CreateValidConfiguration(projectName, outputDirectory);

        var plan = _planner.CreatePlan(configuration);

        Assert.Equal(projectName, plan.SolutionName);
        Assert.Equal(outputDirectory, plan.Configuration.OutputDirectory);

        var expectedProjectNames = new[]
        {
            $"{projectName}.Domain",
            $"{projectName}.Application",
            $"{projectName}.Infrastructure",
            $"{projectName}.Api"
        };

        Assert.Equal(expectedProjectNames, plan.Projects.Select(project => project.Name));
        Assert.Equal(
            expectedProjectNames.Select(name => $"src/{name}"),
            plan.Projects.Select(project => project.RelativeDirectoryPath));

        Assert.Contains(plan.Files, file => file.RelativeFilePath == $"{projectName}.slnx");

        foreach (var project in plan.Projects)
        {
            var expectedCsprojPath = $"{project.RelativeDirectoryPath}/{project.Name}.csproj";
            Assert.Contains(plan.Files, file => file.RelativeFilePath == expectedCsprojPath);
        }
    }

    [Fact]
    public void CreatePlan_WhenWebApiCleanArchitecture_PlansExpectedFolders()
    {
        var configuration = CreateValidConfiguration();

        var plan = _planner.CreatePlan(configuration);

        var expectedFolders = new[]
        {
            "src",
            "src/SampleApp.Domain",
            "src/SampleApp.Domain/Entities",
            "src/SampleApp.Application",
            "src/SampleApp.Application/Abstractions",
            "src/SampleApp.Infrastructure",
            "src/SampleApp.Infrastructure/Persistence",
            "src/SampleApp.Api",
            "src/SampleApp.Api/Controllers"
        };

        Assert.Equal(expectedFolders, plan.Folders.Select(folder => folder.RelativePath));
    }

    [Fact]
    public void CreatePlan_WhenWebApiCleanArchitecture_PlansExpectedFilesAndTemplateKeys()
    {
        var configuration = CreateValidConfiguration();

        var plan = _planner.CreatePlan(configuration);

        var expectedFiles = new (string Path, string TemplateKey)[]
        {
            ("SampleApp.slnx", "clean-architecture/solution"),
            (".gitignore", "clean-architecture/gitignore"),
            ("src/SampleApp.Domain/SampleApp.Domain.csproj", "clean-architecture/domain/csproj"),
            ("src/SampleApp.Application/SampleApp.Application.csproj", "clean-architecture/application/csproj"),
            ("src/SampleApp.Infrastructure/SampleApp.Infrastructure.csproj", "clean-architecture/infrastructure/csproj"),
            ("src/SampleApp.Api/SampleApp.Api.csproj", "clean-architecture/api/csproj"),
            ("src/SampleApp.Api/Program.cs", "clean-architecture/api/program"),
            ("src/SampleApp.Api/appsettings.json", "clean-architecture/api/appsettings"),
            ("src/SampleApp.Api/appsettings.Development.json", "clean-architecture/api/appsettings-development"),
            ("src/SampleApp.Infrastructure/Persistence/ApplicationDbContext.cs", "clean-architecture/infrastructure/dbcontext"),
            ("src/SampleApp.Api/Controllers/StatusController.cs", "clean-architecture/api/status-controller")
        };

        Assert.Equal(
            expectedFiles,
            plan.Files.Select(file => (file.RelativeFilePath, file.TemplateKey)));
    }

    [Theory]
    [InlineData(ApiStyle.Controller, DatabaseProvider.PostgreSQL, OrmType.EntityFrameworkCore, true)]
    [InlineData(ApiStyle.MinimalApi, DatabaseProvider.SqlServer, OrmType.Dapper, false)]
    [InlineData(ApiStyle.MinimalApi, DatabaseProvider.PostgreSQL, OrmType.Dapper, true)]
    [InlineData(ApiStyle.Controller, DatabaseProvider.SqlServer, OrmType.EntityFrameworkCore, false)]
    public void CreatePlan_WithSupportedOptionCombinations_ReturnsFourProjectPlan(
        ApiStyle apiStyle,
        DatabaseProvider databaseProvider,
        OrmType orm,
        bool useAuthentication)
    {
        var configuration = CreateValidConfiguration(
            apiStyle: apiStyle,
            databaseProvider: databaseProvider,
            orm: orm,
            useAuthentication: useAuthentication);

        var plan = _planner.CreatePlan(configuration);

        Assert.Equal(4, plan.Projects.Count);
        Assert.Equal(apiStyle, plan.Configuration.ApiStyle);
        Assert.Equal(databaseProvider, plan.Configuration.DatabaseProvider);
        Assert.Equal(orm, plan.Configuration.Orm);
        Assert.Equal(useAuthentication, plan.Configuration.UseAuthentication);
    }

    [Theory]
    [InlineData(ProjectType.WebApi, null, "WebApi with no architecture")]
    [InlineData(ProjectType.WebApi, ArchitectureType.NLayer, "WebApi with NLayer")]
    [InlineData(ProjectType.WebApi, ArchitectureType.VerticalSlice, "WebApi with VerticalSlice")]
    [InlineData(ProjectType.WorkerService, null, "WorkerService with no architecture")]
    [InlineData(ProjectType.WorkerService, ArchitectureType.CleanArchitecture, "WorkerService with CleanArchitecture")]
    [InlineData(ProjectType.ClassLibrary, null, "ClassLibrary with no architecture")]
    [InlineData(ProjectType.ClassLibrary, ArchitectureType.CleanArchitecture, "ClassLibrary with CleanArchitecture")]
    public void CreatePlan_WhenProjectTypeOrArchitectureIsUnsupported_ThrowsInvalidOperationException(
        ProjectType projectType,
        ArchitectureType? architecture,
        string expectedFragment)
    {
        var configuration = CreateValidConfiguration(
            projectType: projectType,
            architecture: architecture);

        var exception = Assert.Throws<InvalidOperationException>(() => _planner.CreatePlan(configuration));

        Assert.Contains(expectedFragment, exception.Message);
    }

    [Theory]
    [InlineData(null, DatabaseProvider.PostgreSQL, OrmType.EntityFrameworkCore)]
    [InlineData(ApiStyle.Controller, null, OrmType.EntityFrameworkCore)]
    [InlineData(ApiStyle.Controller, DatabaseProvider.PostgreSQL, null)]
    [InlineData(null, null, null)]
    public void CreatePlan_WhenRequiredWebApiOptionIsMissing_ThrowsInvalidOperationException(
        ApiStyle? apiStyle,
        DatabaseProvider? databaseProvider,
        OrmType? orm)
    {
        var configuration = CreateValidConfiguration(
            apiStyle: apiStyle,
            databaseProvider: databaseProvider,
            orm: orm);

        var exception = Assert.Throws<InvalidOperationException>(() => _planner.CreatePlan(configuration));

        Assert.Equal(
            "Web API with Clean Architecture requires an API style, database provider, and ORM.",
            exception.Message);
    }

    private static ProjectConfiguration CreateValidConfiguration(
        string projectName = "SampleApp",
        string outputDirectory = @"C:\Temp\SampleApp",
        ProjectType projectType = ProjectType.WebApi,
        ArchitectureType? architecture = ArchitectureType.CleanArchitecture,
        ApiStyle? apiStyle = ApiStyle.Controller,
        DatabaseProvider? databaseProvider = DatabaseProvider.PostgreSQL,
        OrmType? orm = OrmType.EntityFrameworkCore,
        bool useAuthentication = true)
    {
        return new ProjectConfiguration
        {
            ProjectName = projectName,
            OutputDirectory = outputDirectory,
            ProjectType = projectType,
            Architecture = architecture,
            ApiStyle = apiStyle,
            DatabaseProvider = databaseProvider,
            Orm = orm,
            UseAuthentication = useAuthentication
        };
    }
}
