using System.Text.Json;
using System.Xml.Linq;
using CoreCraft.Core;
using CoreCraft.Core.Models;
using CoreCraft.Infrastructure;
using CoreCraft.TemplateEngine;

namespace CoreCraft.Tests;

public sealed class ProjectGeneratorTests : IDisposable
{
    private readonly string _testRoot;

    public ProjectGeneratorTests()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), "CoreCraft.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
    }

    [Fact]
    public void Generate_EndToEnd_CreatesExpectedTargetDirectoryFoldersAndFiles()
    {
        var configuration = CreateValidConfiguration(projectName: "CommerceApi", outputDirectory: _testRoot);
        var generator = CreateRealGenerator();

        var result = generator.Generate(configuration);

        var expectedTargetDirectory = Path.GetFullPath(Path.Combine(_testRoot, "CommerceApi"));
        Assert.Equal(expectedTargetDirectory, result.TargetDirectory);
        Assert.Equal(9, result.CreatedDirectories.Count);
        Assert.Equal(11, result.CreatedFiles.Count);

        var expectedFolders = new[]
        {
            "src",
            "src/CommerceApi.Domain",
            "src/CommerceApi.Domain/Entities",
            "src/CommerceApi.Application",
            "src/CommerceApi.Application/Abstractions",
            "src/CommerceApi.Infrastructure",
            "src/CommerceApi.Infrastructure/Persistence",
            "src/CommerceApi.Api",
            "src/CommerceApi.Api/Controllers"
        };
        Assert.Equal(expectedFolders, result.CreatedDirectories);

        foreach (var folder in expectedFolders)
        {
            var fullFolderPath = Path.Combine([expectedTargetDirectory, .. folder.Split('/')]);
            Assert.True(Directory.Exists(fullFolderPath), $"Expected directory to exist: {fullFolderPath}");
        }

        var expectedFiles = new[]
        {
            "CommerceApi.slnx",
            ".gitignore",
            "src/CommerceApi.Domain/CommerceApi.Domain.csproj",
            "src/CommerceApi.Application/CommerceApi.Application.csproj",
            "src/CommerceApi.Infrastructure/CommerceApi.Infrastructure.csproj",
            "src/CommerceApi.Api/CommerceApi.Api.csproj",
            "src/CommerceApi.Api/Program.cs",
            "src/CommerceApi.Api/appsettings.json",
            "src/CommerceApi.Api/appsettings.Development.json",
            "src/CommerceApi.Infrastructure/Persistence/ApplicationDbContext.cs",
            "src/CommerceApi.Api/Controllers/StatusController.cs"
        };
        Assert.Equal(expectedFiles, result.CreatedFiles);

        var solutionXml = XDocument.Load(Path.Combine(expectedTargetDirectory, "CommerceApi.slnx"));
        Assert.Equal(4, solutionXml.Descendants("Project").Count());

        using var appSettingsJson = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(expectedTargetDirectory, "src", "CommerceApi.Api", "appsettings.json")));
        Assert.Equal("CommerceApi", appSettingsJson.RootElement.GetProperty("Jwt").GetProperty("Issuer").GetString());
    }

    [Fact]
    public void Generate_WhenTargetDirectoryAlreadyExists_ThrowsAndLeavesExistingFilesUntouched()
    {
        var existingTarget = Path.Combine(_testRoot, "ExistingService");
        Directory.CreateDirectory(existingTarget);
        var sentinelPath = Path.Combine(existingTarget, "keep.txt");
        File.WriteAllText(sentinelPath, "original-content");

        var configuration = CreateValidConfiguration(projectName: "ExistingService", outputDirectory: _testRoot);
        var generator = CreateRealGenerator();

        Assert.Throws<IOException>(() => generator.Generate(configuration));

        Assert.Equal("original-content", File.ReadAllText(sentinelPath));
        Assert.False(File.Exists(Path.Combine(existingTarget, "ExistingService.slnx")));
        Assert.False(Directory.Exists(Path.Combine(existingTarget, "src")));
    }

    [Fact]
    public void Generate_WhenConfigurationIsNull_ThrowsArgumentNullExceptionWithoutCallingDependencies()
    {
        var planner = new SpyPlanner();
        var renderer = new SpyRenderer();
        var writer = new SpyWriter();
        var generator = new ProjectGenerator(planner, renderer, writer);

        Assert.Throws<ArgumentNullException>(() => generator.Generate(null!));

        Assert.Equal(0, planner.CallCount);
        Assert.Equal(0, renderer.CallCount);
        Assert.Equal(0, writer.CallCount);
    }

    [Theory]
    [InlineData("", @"C:\Output")]
    [InlineData("   ", @"C:\Output")]
    [InlineData("SampleApp", "")]
    [InlineData("SampleApp", "   ")]
    public void Generate_WhenProjectNameOrOutputDirectoryIsMissing_ThrowsArgumentExceptionWithoutCallingDependencies(
        string projectName,
        string outputDirectory)
    {
        var configuration = CreateValidConfiguration(projectName, outputDirectory);
        var planner = new SpyPlanner();
        var renderer = new SpyRenderer();
        var writer = new SpyWriter();
        var generator = new ProjectGenerator(planner, renderer, writer);

        Assert.Throws<ArgumentException>(() => generator.Generate(configuration));

        Assert.Equal(0, planner.CallCount);
        Assert.Equal(0, renderer.CallCount);
        Assert.Equal(0, writer.CallCount);
    }

    [Theory]
    [InlineData(ProjectType.WorkerService, null, ApiStyle.Controller, DatabaseProvider.PostgreSQL, OrmType.EntityFrameworkCore)]
    [InlineData(ProjectType.WebApi, ArchitectureType.NLayer, ApiStyle.Controller, DatabaseProvider.PostgreSQL, OrmType.EntityFrameworkCore)]
    [InlineData(ProjectType.WebApi, ArchitectureType.CleanArchitecture, null, DatabaseProvider.PostgreSQL, OrmType.EntityFrameworkCore)]
    public void Generate_WhenPlannerRejectsConfiguration_PropagatesInvalidOperationExceptionAndStops(
        ProjectType projectType,
        ArchitectureType? architecture,
        ApiStyle? apiStyle,
        DatabaseProvider? databaseProvider,
        OrmType? orm)
    {
        var configuration = new ProjectConfiguration
        {
            ProjectName = "SampleApp",
            OutputDirectory = _testRoot,
            ProjectType = projectType,
            Architecture = architecture,
            ApiStyle = apiStyle,
            DatabaseProvider = databaseProvider,
            Orm = orm
        };

        var renderer = new SpyRenderer();
        var writer = new SpyWriter();
        var generator = new ProjectGenerator(new GenerationPlanner(), renderer, writer);

        Assert.Throws<InvalidOperationException>(() => generator.Generate(configuration));

        Assert.Equal(0, renderer.CallCount);
        Assert.Equal(0, writer.CallCount);
    }

    [Fact]
    public void Generate_WhenRendererThrows_PropagatesExceptionAndDoesNotCallWriter()
    {
        var expectedException = new NotSupportedException("Unsupported template key: 'bad/key'.");
        var configuration = CreateValidConfiguration(outputDirectory: _testRoot);
        var writer = new SpyWriter();
        var generator = new ProjectGenerator(
            new GenerationPlanner(),
            new SpyRenderer(exceptionToThrow: expectedException),
            writer);

        var actualException = Assert.Throws<NotSupportedException>(() => generator.Generate(configuration));

        Assert.Same(expectedException, actualException);
        Assert.Equal(0, writer.CallCount);
    }

    [Fact]
    public void Generate_WhenWriterThrows_PropagatesExactException()
    {
        var expectedException = new IOException("Target directory already exists.");
        var configuration = CreateValidConfiguration(outputDirectory: _testRoot);
        var generator = new ProjectGenerator(
            new GenerationPlanner(),
            new SpyRenderer(),
            new SpyWriter(exceptionToThrow: expectedException));

        var actualException = Assert.Throws<IOException>(() => generator.Generate(configuration));

        Assert.Same(expectedException, actualException);
    }

    [Fact]
    public void Generate_CallsPlannerRendererAndWriterInOrderWithTargetDirectory()
    {
        var callOrder = new List<string>();
        var configuration = CreateValidConfiguration(projectName: "OrdersApi", outputDirectory: _testRoot);
        var planner = new SpyPlanner(onCall: () => callOrder.Add("planner"));
        var renderer = new SpyRenderer(onCall: () => callOrder.Add("renderer"));
        var writer = new SpyWriter(onCall: () => callOrder.Add("writer"));
        var generator = new ProjectGenerator(planner, renderer, writer);

        var result = generator.Generate(configuration);

        Assert.Equal(["planner", "renderer", "writer"], callOrder);
        Assert.Equal(Path.Combine(_testRoot, "OrdersApi"), writer.ReceivedTargetDirectory);
        Assert.Equal(writer.ReturnedResult, result);
        Assert.Same(configuration, planner.ReceivedConfiguration);
        Assert.Same(planner.ReturnedPlan, renderer.ReceivedPlan);
        Assert.Same(planner.ReturnedPlan!.Folders, writer.ReceivedFolders);
        Assert.Same(renderer.ReturnedFiles, writer.ReceivedFiles);
    }

    [Fact]
    public void Constructor_WhenDependencyIsNull_ThrowsArgumentNullException()
    {
        IGenerationPlanner planner = new SpyPlanner();
        ITemplateRenderer renderer = new SpyRenderer();
        IProjectWriter writer = new SpyWriter();

        Assert.Throws<ArgumentNullException>(() => new ProjectGenerator(null!, renderer, writer));
        Assert.Throws<ArgumentNullException>(() => new ProjectGenerator(planner, null!, writer));
        Assert.Throws<ArgumentNullException>(() => new ProjectGenerator(planner, renderer, null!));
    }

    [Theory]
    [InlineData("PgEfCtrlAuth", ApiStyle.Controller, DatabaseProvider.PostgreSQL, OrmType.EntityFrameworkCore, true, 9, 11)]
    [InlineData("PgEfMinNoAuth", ApiStyle.MinimalApi, DatabaseProvider.PostgreSQL, OrmType.EntityFrameworkCore, false, 8, 10)]
    [InlineData("SqlDapCtrlAuth", ApiStyle.Controller, DatabaseProvider.SqlServer, OrmType.Dapper, true, 9, 12)]
    [InlineData("SqlDapMinNoAuth", ApiStyle.MinimalApi, DatabaseProvider.SqlServer, OrmType.Dapper, false, 8, 11)]
    public void Generate_RepresentativeConfigurations_CreateValidProjectsOnDisk(
        string projectName,
        ApiStyle apiStyle,
        DatabaseProvider databaseProvider,
        OrmType orm,
        bool useAuthentication,
        int expectedDirectoryCount,
        int expectedFileCount)
    {
        var configuration = new ProjectConfiguration
        {
            ProjectName = projectName,
            OutputDirectory = _testRoot,
            ProjectType = ProjectType.WebApi,
            Architecture = ArchitectureType.CleanArchitecture,
            ApiStyle = apiStyle,
            DatabaseProvider = databaseProvider,
            Orm = orm,
            UseAuthentication = useAuthentication
        };

        var result = CreateRealGenerator().Generate(configuration);
        var targetDirectory = Path.GetFullPath(Path.Combine(_testRoot, projectName));

        Assert.Equal(targetDirectory, result.TargetDirectory);
        Assert.Equal(expectedDirectoryCount, result.CreatedDirectories.Count);
        Assert.Equal(expectedFileCount, result.CreatedFiles.Count);

        foreach (var relativeDir in result.CreatedDirectories)
        {
            var fullDirPath = Path.Combine([targetDirectory, .. relativeDir.Split('/')]);
            Assert.True(Directory.Exists(fullDirPath), $"Expected directory to exist: {fullDirPath}");
        }

        foreach (var relativeFile in result.CreatedFiles)
        {
            var fullFilePath = Path.Combine([targetDirectory, .. relativeFile.Split('/')]);
            Assert.True(File.Exists(fullFilePath), $"Expected file to exist: {fullFilePath}");
        }

        var controllerPath = Path.Combine(targetDirectory, "src", $"{projectName}.Api", "Controllers", "StatusController.cs");
        var dbContextPath = Path.Combine(targetDirectory, "src", $"{projectName}.Infrastructure", "Persistence", "ApplicationDbContext.cs");
        var connectionFactoryInterfacePath = Path.Combine(targetDirectory, "src", $"{projectName}.Application", "Abstractions", "IDbConnectionFactory.cs");
        var connectionFactoryImplPath = Path.Combine(targetDirectory, "src", $"{projectName}.Infrastructure", "Persistence", "DbConnectionFactory.cs");

        Assert.Equal(apiStyle == ApiStyle.Controller, File.Exists(controllerPath));
        Assert.Equal(orm == OrmType.EntityFrameworkCore, File.Exists(dbContextPath));
        Assert.Equal(orm == OrmType.Dapper, File.Exists(connectionFactoryInterfacePath));
        Assert.Equal(orm == OrmType.Dapper, File.Exists(connectionFactoryImplPath));

        var solutionDoc = XDocument.Load(Path.Combine(targetDirectory, $"{projectName}.slnx"));
        Assert.Equal(4, solutionDoc.Descendants("Project").Count());

        foreach (var csprojFile in result.CreatedFiles.Where(file => file.EndsWith(".csproj")))
        {
            var csprojPath = Path.Combine([targetDirectory, .. csprojFile.Split('/')]);
            var csprojDoc = XDocument.Load(csprojPath);
            Assert.Equal("net10.0", csprojDoc.Descendants("TargetFramework").Single().Value);
        }

        using var appSettingsJson = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(targetDirectory, "src", $"{projectName}.Api", "appsettings.json")));
        using var devSettingsJson = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(targetDirectory, "src", $"{projectName}.Api", "appsettings.Development.json")));

        Assert.True(appSettingsJson.RootElement.TryGetProperty("ConnectionStrings", out _));
        Assert.Equal(useAuthentication, appSettingsJson.RootElement.TryGetProperty("Jwt", out _));
        Assert.True(devSettingsJson.RootElement.TryGetProperty("Logging", out _));

        var programContent = File.ReadAllText(Path.Combine(targetDirectory, "src", $"{projectName}.Api", "Program.cs"));
        Assert.Contains($"namespace {projectName}.Api;", programContent);

        if (apiStyle == ApiStyle.Controller)
        {
            Assert.Contains("builder.Services.AddControllers();", programContent);
            Assert.Contains("app.MapControllers();", programContent);
        }
        else
        {
            Assert.DoesNotContain("AddControllers", programContent);
            Assert.Contains($"{projectName} API is running.", programContent);
        }

        if (orm == OrmType.EntityFrameworkCore)
        {
            var expectedProviderMethod = databaseProvider == DatabaseProvider.PostgreSQL ? "UseNpgsql" : "UseSqlServer";
            Assert.Contains("AddDbContext<ApplicationDbContext>", programContent);
            Assert.Contains($"options.{expectedProviderMethod}(connectionString)", programContent);
        }
        else
        {
            Assert.Contains("AddScoped<IDbConnectionFactory>", programContent);
        }

        if (useAuthentication)
        {
            Assert.Contains("TokenValidationParameters", programContent);
            Assert.Contains("app.UseAuthentication();", programContent);
        }
        else
        {
            Assert.DoesNotContain("AddJwtBearer", programContent);
            Assert.DoesNotContain("UseAuthentication", programContent);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_testRoot))
        {
            Directory.Delete(_testRoot, recursive: true);
        }
    }

    private static ProjectGenerator CreateRealGenerator()
    {
        return new ProjectGenerator(
            new GenerationPlanner(),
            new TemplateRenderer(),
            new FileSystemProjectWriter());
    }

    private static ProjectConfiguration CreateValidConfiguration(
        string projectName = "SampleApp",
        string outputDirectory = @"C:\Output")
    {
        return new ProjectConfiguration
        {
            ProjectName = projectName,
            OutputDirectory = outputDirectory,
            ProjectType = ProjectType.WebApi,
            Architecture = ArchitectureType.CleanArchitecture,
            ApiStyle = ApiStyle.Controller,
            DatabaseProvider = DatabaseProvider.PostgreSQL,
            Orm = OrmType.EntityFrameworkCore,
            UseAuthentication = true
        };
    }

    private sealed class SpyPlanner(Action? onCall = null) : IGenerationPlanner
    {
        public int CallCount { get; private set; }
        public ProjectConfiguration? ReceivedConfiguration { get; private set; }
        public GenerationPlan? ReturnedPlan { get; private set; }

        public GenerationPlan CreatePlan(ProjectConfiguration configuration)
        {
            CallCount++;
            ReceivedConfiguration = configuration;
            onCall?.Invoke();

            ReturnedPlan = new GenerationPlan
            {
                Configuration = configuration,
                SolutionName = configuration.ProjectName,
                Projects = [],
                Folders = [new PlannedFolder { RelativePath = "src" }],
                Files = [new PlannedFile { RelativeFilePath = $"{configuration.ProjectName}.slnx", TemplateKey = "test" }]
            };

            return ReturnedPlan;
        }
    }

    private sealed class SpyRenderer(Exception? exceptionToThrow = null, Action? onCall = null) : ITemplateRenderer
    {
        public int CallCount { get; private set; }
        public GenerationPlan? ReceivedPlan { get; private set; }
        public IReadOnlyList<RenderedFile>? ReturnedFiles { get; private set; }

        public IReadOnlyList<RenderedFile> Render(GenerationPlan plan)
        {
            CallCount++;
            ReceivedPlan = plan;
            onCall?.Invoke();

            if (exceptionToThrow is not null)
            {
                throw exceptionToThrow;
            }

            ReturnedFiles = plan.Files
                .Select(file => new RenderedFile { RelativeFilePath = file.RelativeFilePath, Content = "rendered" })
                .ToArray();

            return ReturnedFiles;
        }
    }

    private sealed class SpyWriter(Exception? exceptionToThrow = null, Action? onCall = null) : IProjectWriter
    {
        public int CallCount { get; private set; }
        public string? ReceivedTargetDirectory { get; private set; }
        public IReadOnlyList<PlannedFolder>? ReceivedFolders { get; private set; }
        public IReadOnlyList<RenderedFile>? ReceivedFiles { get; private set; }
        public GenerationResult? ReturnedResult { get; private set; }

        public GenerationResult Write(
            string targetDirectory,
            IReadOnlyList<PlannedFolder> folders,
            IReadOnlyList<RenderedFile> files)
        {
            CallCount++;
            ReceivedTargetDirectory = targetDirectory;
            ReceivedFolders = folders;
            ReceivedFiles = files;
            onCall?.Invoke();

            if (exceptionToThrow is not null)
            {
                throw exceptionToThrow;
            }

            ReturnedResult = new GenerationResult
            {
                TargetDirectory = targetDirectory,
                CreatedDirectories = folders.Select(folder => folder.RelativePath).ToArray(),
                CreatedFiles = files.Select(file => file.RelativeFilePath).ToArray()
            };

            return ReturnedResult;
        }
    }
}
