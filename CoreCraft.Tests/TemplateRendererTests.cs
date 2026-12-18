using System.Text.Json;
using System.Xml.Linq;
using CoreCraft.Core;
using CoreCraft.Core.Models;
using CoreCraft.TemplateEngine;

namespace CoreCraft.Tests;

public class TemplateRendererTests
{
    private readonly IGenerationPlanner _planner = new GenerationPlanner();
    private readonly ITemplateRenderer _renderer = new TemplateRenderer();

    [Fact]
    public void Render_CleanArchitecturePlan_GeneratesAllPlannedFilesWithContent()
    {
        var plan = _planner.CreatePlan(CreateConfiguration());

        var renderedFiles = _renderer.Render(plan);

        Assert.Equal(11, renderedFiles.Count);
        Assert.Equal(
            plan.Files.Select(file => file.RelativeFilePath),
            renderedFiles.Select(file => file.RelativeFilePath));
        Assert.All(renderedFiles, file => Assert.False(string.IsNullOrWhiteSpace(file.Content)));
    }

    [Fact]
    public void Render_SolutionFile_IsValidXmlWithAllFourProjects()
    {
        var plan = _planner.CreatePlan(CreateConfiguration(projectName: "CatalogService"));

        var renderedFiles = _renderer.Render(plan);
        var solutionFile = renderedFiles.Single(file => file.RelativeFilePath == "CatalogService.slnx");
        var document = XDocument.Parse(solutionFile.Content);

        Assert.Equal("Solution", document.Root?.Name.LocalName);

        var projectPaths = document.Root!
            .Elements("Project")
            .Select(element => element.Attribute("Path")!.Value)
            .ToArray();

        Assert.Equal(
            [
                "src/CatalogService.Domain/CatalogService.Domain.csproj",
                "src/CatalogService.Application/CatalogService.Application.csproj",
                "src/CatalogService.Infrastructure/CatalogService.Infrastructure.csproj",
                "src/CatalogService.Api/CatalogService.Api.csproj"
            ],
            projectPaths);
    }

    [Fact]
    public void Render_ProjectFiles_ReflectKindsAndProjectReferences()
    {
        var plan = _planner.CreatePlan(CreateConfiguration(projectName: "SampleApp"));

        var renderedFiles = _renderer.Render(plan);

        var domain = XDocument.Parse(GetContent(renderedFiles, "src/SampleApp.Domain/SampleApp.Domain.csproj"));
        var application = XDocument.Parse(GetContent(renderedFiles, "src/SampleApp.Application/SampleApp.Application.csproj"));
        var infrastructure = XDocument.Parse(GetContent(renderedFiles, "src/SampleApp.Infrastructure/SampleApp.Infrastructure.csproj"));
        var api = XDocument.Parse(GetContent(renderedFiles, "src/SampleApp.Api/SampleApp.Api.csproj"));

        Assert.Equal("Microsoft.NET.Sdk", domain.Root?.Attribute("Sdk")?.Value);
        Assert.Equal("Microsoft.NET.Sdk", application.Root?.Attribute("Sdk")?.Value);
        Assert.Equal("Microsoft.NET.Sdk", infrastructure.Root?.Attribute("Sdk")?.Value);
        Assert.Equal("Microsoft.NET.Sdk.Web", api.Root?.Attribute("Sdk")?.Value);

        Assert.All(
            [domain, application, infrastructure, api],
            doc => Assert.Equal("net10.0", doc.Descendants("TargetFramework").Single().Value));

        Assert.Empty(GetProjectReferences(domain));
        Assert.Equal(
            [@"..\SampleApp.Domain\SampleApp.Domain.csproj"],
            GetProjectReferences(application));
        Assert.Equal(
            [@"..\SampleApp.Application\SampleApp.Application.csproj"],
            GetProjectReferences(infrastructure));
        Assert.Equal(
            [
                @"..\SampleApp.Application\SampleApp.Application.csproj",
                @"..\SampleApp.Infrastructure\SampleApp.Infrastructure.csproj"
            ],
            GetProjectReferences(api));
    }

    [Theory]
    [InlineData("OrderService")]
    [InlineData("Inventory_Api")]
    public void Render_UsesProjectNameDynamicallyAcrossTemplates(string projectName)
    {
        var plan = _planner.CreatePlan(CreateConfiguration(projectName: projectName));

        var renderedFiles = _renderer.Render(plan);

        var solution = GetContent(renderedFiles, $"{projectName}.slnx");
        var applicationCsproj = GetContent(renderedFiles, $"src/{projectName}.Application/{projectName}.Application.csproj");
        var program = GetContent(renderedFiles, $"src/{projectName}.Api/Program.cs");
        var appSettings = GetContent(renderedFiles, $"src/{projectName}.Api/appsettings.json");

        Assert.Contains($"src/{projectName}.Api/{projectName}.Api.csproj", solution);
        Assert.Contains($@"..\{projectName}.Domain\{projectName}.Domain.csproj", applicationCsproj);
        Assert.Contains($"namespace {projectName}.Api;", program);
        Assert.Contains($"service = \"{projectName}\"", program);

        using var json = JsonDocument.Parse(appSettings);
        Assert.Contains($"Database={projectName}", json.RootElement.GetProperty("ConnectionStrings").GetProperty("DefaultConnection").GetString());
        Assert.Equal(projectName, json.RootElement.GetProperty("Jwt").GetProperty("Issuer").GetString());
        Assert.Equal(projectName, json.RootElement.GetProperty("Jwt").GetProperty("Audience").GetString());
    }

    [Theory]
    [InlineData(DatabaseProvider.PostgreSQL, OrmType.EntityFrameworkCore, "Npgsql.EntityFrameworkCore.PostgreSQL", "Host=localhost;Port=5432;Database=SampleApp")]
    [InlineData(DatabaseProvider.SqlServer, OrmType.EntityFrameworkCore, "Microsoft.EntityFrameworkCore.SqlServer", "Server=localhost;Database=SampleApp")]
    [InlineData(DatabaseProvider.PostgreSQL, OrmType.Dapper, "Dapper", "Host=localhost;Port=5432;Database=SampleApp")]
    [InlineData(DatabaseProvider.SqlServer, OrmType.Dapper, "Microsoft.Data.SqlClient", "Server=localhost;Database=SampleApp")]
    public void Render_ReflectsDatabaseProviderAndOrmSelections(
        DatabaseProvider databaseProvider,
        OrmType orm,
        string expectedPackage,
        string expectedConnectionFragment)
    {
        var plan = _planner.CreatePlan(CreateConfiguration(
            databaseProvider: databaseProvider,
            orm: orm));

        var renderedFiles = _renderer.Render(plan);

        var infrastructureDoc = XDocument.Parse(GetContent(renderedFiles, "src/SampleApp.Infrastructure/SampleApp.Infrastructure.csproj"));
        var packages = GetPackageReferences(infrastructureDoc);
        var program = GetContent(renderedFiles, "src/SampleApp.Api/Program.cs");
        var appSettings = GetContent(renderedFiles, "src/SampleApp.Api/appsettings.json");

        Assert.Contains(expectedPackage, packages);
        Assert.Contains("GetConnectionString(\"DefaultConnection\")", program);

        if (orm == OrmType.EntityFrameworkCore)
        {
            var expectedMethod = databaseProvider == DatabaseProvider.PostgreSQL ? "UseNpgsql" : "UseSqlServer";
            Assert.Contains($"AddDbContext<ApplicationDbContext>", program);
            Assert.Contains($"options.{expectedMethod}(connectionString)", program);

            var dbContext = GetContent(renderedFiles, "src/SampleApp.Infrastructure/Persistence/ApplicationDbContext.cs");
            Assert.Contains("namespace SampleApp.Infrastructure.Persistence;", dbContext);
            Assert.Contains(": DbContext(options)", dbContext);
            Assert.DoesNotContain(renderedFiles, f => f.RelativeFilePath.EndsWith("IDbConnectionFactory.cs"));
        }
        else
        {
            var expectedConnectionType = databaseProvider == DatabaseProvider.PostgreSQL ? "NpgsqlConnection" : "SqlConnection";
            Assert.Contains("AddScoped<IDbConnectionFactory>", program);

            var factoryInterface = GetContent(renderedFiles, "src/SampleApp.Application/Abstractions/IDbConnectionFactory.cs");
            Assert.Contains("namespace SampleApp.Application.Abstractions;", factoryInterface);
            Assert.Contains("IDbConnection CreateConnection();", factoryInterface);

            var factoryImpl = GetContent(renderedFiles, "src/SampleApp.Infrastructure/Persistence/DbConnectionFactory.cs");
            Assert.Contains("namespace SampleApp.Infrastructure.Persistence;", factoryImpl);
            Assert.Contains($"return new {expectedConnectionType}(connectionString);", factoryImpl);
            Assert.DoesNotContain(renderedFiles, f => f.RelativeFilePath.EndsWith("ApplicationDbContext.cs"));
        }

        using var json = JsonDocument.Parse(appSettings);
        var connectionString = json.RootElement.GetProperty("ConnectionStrings").GetProperty("DefaultConnection").GetString();
        Assert.Contains(expectedConnectionFragment, connectionString);
    }

    [Theory]
    [InlineData(OrmType.EntityFrameworkCore, "Microsoft.EntityFrameworkCore.SqlServer", "10.0.16")]
    [InlineData(OrmType.Dapper, "Microsoft.Data.SqlClient", "6.1.8")]
    public void Render_SqlServerPackages_UsePatchedVersions(
        OrmType orm,
        string expectedPackageId,
        string expectedVersion)
    {
        var plan = _planner.CreatePlan(CreateConfiguration(
            databaseProvider: DatabaseProvider.SqlServer,
            orm: orm));

        var renderedFiles = _renderer.Render(plan);
        var infrastructureDoc = XDocument.Parse(
            GetContent(renderedFiles, "src/SampleApp.Infrastructure/SampleApp.Infrastructure.csproj"));

        var package = infrastructureDoc.Descendants("PackageReference")
            .Single(element => element.Attribute("Include")?.Value == expectedPackageId);

        Assert.Equal(expectedVersion, package.Attribute("Version")?.Value);
    }

    [Theory]
    [InlineData(ApiStyle.Controller, true)]
    [InlineData(ApiStyle.Controller, false)]
    [InlineData(ApiStyle.MinimalApi, true)]
    [InlineData(ApiStyle.MinimalApi, false)]
    public void Render_ReflectsApiStyleAndAuthenticationSelections(ApiStyle apiStyle, bool useAuthentication)
    {
        var plan = _planner.CreatePlan(CreateConfiguration(
            apiStyle: apiStyle,
            useAuthentication: useAuthentication));

        var renderedFiles = _renderer.Render(plan);

        var apiDoc = XDocument.Parse(GetContent(renderedFiles, "src/SampleApp.Api/SampleApp.Api.csproj"));
        var apiPackages = GetPackageReferences(apiDoc);
        var program = GetContent(renderedFiles, "src/SampleApp.Api/Program.cs");
        var appSettings = GetContent(renderedFiles, "src/SampleApp.Api/appsettings.json");

        using var json = JsonDocument.Parse(appSettings);

        if (apiStyle == ApiStyle.Controller)
        {
            Assert.Contains("builder.Services.AddControllers();", program);
            Assert.Contains("app.MapControllers();", program);

            var controller = GetContent(renderedFiles, "src/SampleApp.Api/Controllers/StatusController.cs");
            Assert.Contains("namespace SampleApp.Api.Controllers;", controller);
            Assert.Contains("public class StatusController : ControllerBase", controller);
        }
        else
        {
            Assert.DoesNotContain("AddControllers", program);
            Assert.Contains("SampleApp API is running.", program);
            Assert.DoesNotContain(renderedFiles, f => f.RelativeFilePath.EndsWith("StatusController.cs"));
        }

        if (useAuthentication)
        {
            Assert.Contains("Microsoft.AspNetCore.Authentication.JwtBearer", apiPackages);
            Assert.Contains("AddAuthentication(JwtBearerDefaults.AuthenticationScheme)", program);
            Assert.Contains("TokenValidationParameters", program);
            Assert.Contains("ValidIssuer = jwtSection[\"Issuer\"]", program);
            Assert.Contains("ValidAudience = jwtSection[\"Audience\"]", program);
            Assert.Contains("SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))", program);
            Assert.Contains("app.UseAuthentication();", program);
            Assert.True(json.RootElement.TryGetProperty("Jwt", out var jwtElement));
            Assert.True(jwtElement.GetProperty("Key").GetString()!.Length >= 32);
        }
        else
        {
            Assert.DoesNotContain("Microsoft.AspNetCore.Authentication.JwtBearer", apiPackages);
            Assert.DoesNotContain("AddAuthentication", program);
            Assert.DoesNotContain("UseAuthentication", program);
            Assert.False(json.RootElement.TryGetProperty("Jwt", out _));
        }
    }

    [Theory]
    [InlineData(DatabaseProvider.PostgreSQL, true)]
    [InlineData(DatabaseProvider.SqlServer, false)]
    public void Render_AppSettings_ProducesValidJson(DatabaseProvider databaseProvider, bool useAuthentication)
    {
        var plan = _planner.CreatePlan(CreateConfiguration(
            databaseProvider: databaseProvider,
            useAuthentication: useAuthentication));

        var renderedFiles = _renderer.Render(plan);
        var appSettings = GetContent(renderedFiles, "src/SampleApp.Api/appsettings.json");

        using var json = JsonDocument.Parse(appSettings);

        Assert.Equal(JsonValueKind.Object, json.RootElement.ValueKind);
        Assert.True(json.RootElement.TryGetProperty("Logging", out _));
        Assert.Equal("*", json.RootElement.GetProperty("AllowedHosts").GetString());
        Assert.False(string.IsNullOrWhiteSpace(
            json.RootElement.GetProperty("ConnectionStrings").GetProperty("DefaultConnection").GetString()));
    }

    [Fact]
    public void Render_AppSettingsDevelopment_ProducesValidJson()
    {
        var plan = _planner.CreatePlan(CreateConfiguration());

        var renderedFiles = _renderer.Render(plan);
        var devSettings = GetContent(renderedFiles, "src/SampleApp.Api/appsettings.Development.json");

        using var json = JsonDocument.Parse(devSettings);

        var logLevel = json.RootElement.GetProperty("Logging").GetProperty("LogLevel");
        Assert.Equal("Debug", logLevel.GetProperty("Default").GetString());
        Assert.Equal("Information", logLevel.GetProperty("Microsoft.AspNetCore").GetString());
    }

    [Fact]
    public void Render_GitIgnore_ContainsStandardDotNetExclusions()
    {
        var plan = _planner.CreatePlan(CreateConfiguration());

        var renderedFiles = _renderer.Render(plan);
        var gitIgnore = GetContent(renderedFiles, ".gitignore");

        Assert.Contains("bin/", gitIgnore);
        Assert.Contains("obj/", gitIgnore);
        Assert.Contains(".vs/", gitIgnore);
        Assert.Contains("TestResults/", gitIgnore);
        Assert.Contains(".env", gitIgnore);
    }

    [Fact]
    public void Render_WhenTemplateKeyIsUnknown_ThrowsNotSupportedException()
    {
        var validPlan = _planner.CreatePlan(CreateConfiguration());
        var invalidPlan = new GenerationPlan
        {
            Configuration = validPlan.Configuration,
            SolutionName = validPlan.SolutionName,
            Projects = validPlan.Projects,
            Folders = validPlan.Folders,
            Files =
            [
                new PlannedFile
                {
                    RelativeFilePath = "src/SampleApp.Api/Unknown.cs",
                    TemplateKey = "clean-architecture/unknown"
                }
            ]
        };

        var exception = Assert.Throws<NotSupportedException>(() => _renderer.Render(invalidPlan));

        Assert.Contains("clean-architecture/unknown", exception.Message);
    }

    [Fact]
    public void Render_WhenPlanIsNull_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => _renderer.Render(null!));
    }

    [Theory]
    [InlineData(null, DatabaseProvider.PostgreSQL, OrmType.EntityFrameworkCore)]
    [InlineData(ApiStyle.Controller, null, OrmType.EntityFrameworkCore)]
    [InlineData(ApiStyle.Controller, DatabaseProvider.PostgreSQL, null)]
    public void Render_WhenRequiredOptionIsMissing_ThrowsInvalidOperationException(
        ApiStyle? apiStyle,
        DatabaseProvider? databaseProvider,
        OrmType? orm)
    {
        var validPlan = _planner.CreatePlan(CreateConfiguration());
        var invalidPlan = new GenerationPlan
        {
            Configuration = new ProjectConfiguration
            {
                ProjectName = "SampleApp",
                OutputDirectory = @"C:\Output",
                ProjectType = ProjectType.WebApi,
                Architecture = ArchitectureType.CleanArchitecture,
                ApiStyle = apiStyle,
                DatabaseProvider = databaseProvider,
                Orm = orm
            },
            SolutionName = validPlan.SolutionName,
            Projects = validPlan.Projects,
            Folders = validPlan.Folders,
            Files = validPlan.Files
        };

        Assert.Throws<InvalidOperationException>(() => _renderer.Render(invalidPlan));
    }

    [Fact]
    public void Render_WhenCsprojHasNoMatchingProject_ThrowsInvalidOperationException()
    {
        var validPlan = _planner.CreatePlan(CreateConfiguration());
        var invalidPlan = new GenerationPlan
        {
            Configuration = validPlan.Configuration,
            SolutionName = validPlan.SolutionName,
            Projects = validPlan.Projects,
            Folders = validPlan.Folders,
            Files =
            [
                new PlannedFile
                {
                    RelativeFilePath = "src/SampleApp.Missing/SampleApp.Missing.csproj",
                    TemplateKey = "clean-architecture/domain/csproj"
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(() => _renderer.Render(invalidPlan));

        Assert.Contains("SampleApp.Missing.csproj", exception.Message);
    }

    [Fact]
    public void Render_WhenProjectReferencesUnknownProject_ThrowsInvalidOperationException()
    {
        var validPlan = _planner.CreatePlan(CreateConfiguration());
        var invalidPlan = new GenerationPlan
        {
            Configuration = validPlan.Configuration,
            SolutionName = validPlan.SolutionName,
            Projects =
            [
                new PlannedProject
                {
                    Name = "SampleApp.Application",
                    RelativeDirectoryPath = "src/SampleApp.Application",
                    Kind = GeneratedProjectKind.ClassLibrary,
                    ProjectReferences = ["SampleApp.Ghost"]
                }
            ],
            Folders = validPlan.Folders,
            Files =
            [
                new PlannedFile
                {
                    RelativeFilePath = "src/SampleApp.Application/SampleApp.Application.csproj",
                    TemplateKey = "clean-architecture/application/csproj"
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(() => _renderer.Render(invalidPlan));

        Assert.Contains("SampleApp.Ghost", exception.Message);
    }

    [Fact]
    public void Render_WorkerProjectKind_UsesWorkerSdk()
    {
        var validPlan = _planner.CreatePlan(CreateConfiguration());
        var workerPlan = new GenerationPlan
        {
            Configuration = validPlan.Configuration,
            SolutionName = validPlan.SolutionName,
            Projects =
            [
                new PlannedProject
                {
                    Name = "SampleApp.Worker",
                    RelativeDirectoryPath = "src/SampleApp.Worker",
                    Kind = GeneratedProjectKind.Worker,
                    ProjectReferences = []
                }
            ],
            Folders = validPlan.Folders,
            Files =
            [
                new PlannedFile
                {
                    RelativeFilePath = "src/SampleApp.Worker/SampleApp.Worker.csproj",
                    TemplateKey = "clean-architecture/domain/csproj"
                }
            ]
        };

        var rendered = _renderer.Render(workerPlan);
        var doc = XDocument.Parse(rendered.Single().Content);

        Assert.Equal("Microsoft.NET.Sdk.Worker", doc.Root?.Attribute("Sdk")?.Value);
    }

    [Fact]
    public void Render_WhenDatabaseProviderIsUnsupported_ThrowsNotSupportedException()
    {
        var validPlan = _planner.CreatePlan(CreateConfiguration());
        var invalidPlan = new GenerationPlan
        {
            Configuration = new ProjectConfiguration
            {
                ProjectName = "SampleApp",
                OutputDirectory = @"C:\Output",
                ProjectType = ProjectType.WebApi,
                Architecture = ArchitectureType.CleanArchitecture,
                ApiStyle = ApiStyle.Controller,
                DatabaseProvider = (DatabaseProvider)999,
                Orm = OrmType.EntityFrameworkCore
            },
            SolutionName = validPlan.SolutionName,
            Projects = validPlan.Projects,
            Folders = validPlan.Folders,
            Files = validPlan.Files
        };

        Assert.Throws<NotSupportedException>(() => _renderer.Render(invalidPlan));
    }

    [Fact]
    public void Render_WhenOrmIsUnsupported_ThrowsNotSupportedException()
    {
        var validPlan = _planner.CreatePlan(CreateConfiguration());
        var invalidPlan = new GenerationPlan
        {
            Configuration = new ProjectConfiguration
            {
                ProjectName = "SampleApp",
                OutputDirectory = @"C:\Output",
                ProjectType = ProjectType.WebApi,
                Architecture = ArchitectureType.CleanArchitecture,
                ApiStyle = ApiStyle.Controller,
                DatabaseProvider = DatabaseProvider.PostgreSQL,
                Orm = (OrmType)999
            },
            SolutionName = validPlan.SolutionName,
            Projects = validPlan.Projects,
            Folders = validPlan.Folders,
            Files = validPlan.Files
        };

        Assert.Throws<NotSupportedException>(() => _renderer.Render(invalidPlan));
    }

    [Fact]
    public void Render_SolutionAndProjectXml_EscapesSpecialCharacters()
    {
        var validPlan = _planner.CreatePlan(CreateConfiguration());
        var specialName = "App&Test";
        var plan = new GenerationPlan
        {
            Configuration = validPlan.Configuration,
            SolutionName = specialName,
            Projects =
            [
                new PlannedProject
                {
                    Name = specialName,
                    RelativeDirectoryPath = $"src/{specialName}",
                    Kind = GeneratedProjectKind.ClassLibrary,
                    ProjectReferences = []
                }
            ],
            Folders = [],
            Files =
            [
                new PlannedFile
                {
                    RelativeFilePath = $"{specialName}.slnx",
                    TemplateKey = "clean-architecture/solution"
                },
                new PlannedFile
                {
                    RelativeFilePath = $"src/{specialName}/{specialName}.csproj",
                    TemplateKey = "clean-architecture/domain/csproj"
                }
            ]
        };

        var rendered = _renderer.Render(plan);
        var solutionDoc = XDocument.Parse(rendered[0].Content);
        var projectDoc = XDocument.Parse(rendered[1].Content);

        Assert.Equal($"src/{specialName}/{specialName}.csproj", solutionDoc.Descendants("Project").Single().Attribute("Path")?.Value);
        Assert.Equal("Microsoft.NET.Sdk", projectDoc.Root?.Attribute("Sdk")?.Value);
    }

    public static TheoryData<ApiStyle, DatabaseProvider, OrmType, bool> AllSupportedCombinations()
    {
        var data = new TheoryData<ApiStyle, DatabaseProvider, OrmType, bool>();

        foreach (var apiStyle in Enum.GetValues<ApiStyle>())
        foreach (var db in Enum.GetValues<DatabaseProvider>())
        foreach (var orm in Enum.GetValues<OrmType>())
        foreach (var auth in new[] { true, false })
        {
            data.Add(apiStyle, db, orm, auth);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllSupportedCombinations))]
    public void Render_AllSixteenSupportedCombinations_ProducesConsistentValidOutputs(
        ApiStyle apiStyle,
        DatabaseProvider databaseProvider,
        OrmType orm,
        bool useAuthentication)
    {
        var config = CreateConfiguration(
            apiStyle: apiStyle,
            databaseProvider: databaseProvider,
            orm: orm,
            useAuthentication: useAuthentication);

        var plan = _planner.CreatePlan(config);
        var renderedFiles = _renderer.Render(plan);

        var expectedFolderCount = apiStyle == ApiStyle.Controller ? 9 : 8;
        var expectedFileCount = 9
            + (orm == OrmType.Dapper ? 2 : 1)
            + (apiStyle == ApiStyle.Controller ? 1 : 0);

        Assert.Equal(expectedFolderCount, plan.Folders.Count);
        Assert.Equal(expectedFileCount, renderedFiles.Count);
        Assert.All(renderedFiles, file => Assert.False(string.IsNullOrWhiteSpace(file.Content)));

        _ = XDocument.Parse(GetContent(renderedFiles, "SampleApp.slnx"));
        foreach (var csproj in renderedFiles.Where(f => f.RelativeFilePath.EndsWith(".csproj")))
        {
            _ = XDocument.Parse(csproj.Content);
        }

        using var appSettings = JsonDocument.Parse(GetContent(renderedFiles, "src/SampleApp.Api/appsettings.json"));
        using var devSettings = JsonDocument.Parse(GetContent(renderedFiles, "src/SampleApp.Api/appsettings.Development.json"));

        Assert.True(appSettings.RootElement.TryGetProperty("ConnectionStrings", out _));
        Assert.Equal(useAuthentication, appSettings.RootElement.TryGetProperty("Jwt", out _));
        Assert.True(devSettings.RootElement.TryGetProperty("Logging", out _));
        Assert.Contains("bin/", GetContent(renderedFiles, ".gitignore"));
    }

    private static string GetContent(IReadOnlyList<RenderedFile> files, string relativeFilePath)
    {
        return files.Single(file => file.RelativeFilePath == relativeFilePath).Content;
    }

    private static string[] GetProjectReferences(XDocument document)
    {
        return document.Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")!.Value)
            .ToArray();
    }

    private static string[] GetPackageReferences(XDocument document)
    {
        return document.Descendants("PackageReference")
            .Select(element => element.Attribute("Include")!.Value)
            .ToArray();
    }

    private static ProjectConfiguration CreateConfiguration(
        string projectName = "SampleApp",
        ApiStyle apiStyle = ApiStyle.Controller,
        DatabaseProvider databaseProvider = DatabaseProvider.PostgreSQL,
        OrmType orm = OrmType.EntityFrameworkCore,
        bool useAuthentication = true)
    {
        return new ProjectConfiguration
        {
            ProjectName = projectName,
            OutputDirectory = @"C:\Output",
            ProjectType = ProjectType.WebApi,
            Architecture = ArchitectureType.CleanArchitecture,
            ApiStyle = apiStyle,
            DatabaseProvider = databaseProvider,
            Orm = orm,
            UseAuthentication = useAuthentication
        };
    }
}
