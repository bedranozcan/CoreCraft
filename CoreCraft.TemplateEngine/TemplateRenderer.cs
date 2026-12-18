using System.Security;
using System.Text;
using System.Text.Json;
using CoreCraft.Core;
using CoreCraft.Core.Models;

namespace CoreCraft.TemplateEngine;

public class TemplateRenderer : ITemplateRenderer
{
    private const string SolutionTemplateKey = "clean-architecture/solution";
    private const string GitIgnoreTemplateKey = "clean-architecture/gitignore";
    private const string DomainCsprojTemplateKey = "clean-architecture/domain/csproj";
    private const string ApplicationCsprojTemplateKey = "clean-architecture/application/csproj";
    private const string InfrastructureCsprojTemplateKey = "clean-architecture/infrastructure/csproj";
    private const string ApiCsprojTemplateKey = "clean-architecture/api/csproj";
    private const string ApiProgramTemplateKey = "clean-architecture/api/program";
    private const string ApiAppSettingsTemplateKey = "clean-architecture/api/appsettings";
    private const string ApiAppSettingsDevelopmentTemplateKey = "clean-architecture/api/appsettings-development";
    private const string ApiStatusControllerTemplateKey = "clean-architecture/api/status-controller";
    private const string InfrastructureDbContextTemplateKey = "clean-architecture/infrastructure/dbcontext";
    private const string ApplicationDbConnectionFactoryTemplateKey = "clean-architecture/application/db-connection-factory";
    private const string InfrastructureDbConnectionFactoryTemplateKey = "clean-architecture/infrastructure/db-connection-factory";

    private const string TargetFramework = "net10.0";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public IReadOnlyList<RenderedFile> Render(GenerationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var configuration = plan.Configuration;
        if (configuration.ApiStyle is null ||
            configuration.DatabaseProvider is null ||
            configuration.Orm is null)
        {
            throw new InvalidOperationException(
                "Web API with Clean Architecture requires an API style, database provider, and ORM.");
        }

        var renderedFiles = new List<RenderedFile>(plan.Files.Count);

        foreach (var file in plan.Files)
        {
            var content = file.TemplateKey switch
            {
                SolutionTemplateKey => RenderSolution(plan),
                GitIgnoreTemplateKey => RenderGitIgnore(),
                DomainCsprojTemplateKey => RenderProjectFile(plan, file, []),
                ApplicationCsprojTemplateKey => RenderProjectFile(plan, file, []),
                InfrastructureCsprojTemplateKey => RenderProjectFile(plan, file, GetInfrastructurePackages(configuration)),
                ApiCsprojTemplateKey => RenderProjectFile(plan, file, GetApiPackages(configuration)),
                ApiProgramTemplateKey => RenderProgram(plan),
                ApiAppSettingsTemplateKey => RenderAppSettings(plan),
                ApiAppSettingsDevelopmentTemplateKey => RenderAppSettingsDevelopment(),
                ApiStatusControllerTemplateKey => RenderStatusController(plan),
                InfrastructureDbContextTemplateKey => RenderApplicationDbContext(plan),
                ApplicationDbConnectionFactoryTemplateKey => RenderDbConnectionFactoryInterface(plan),
                InfrastructureDbConnectionFactoryTemplateKey => RenderDbConnectionFactory(plan),
                _ => throw new NotSupportedException($"Unsupported template key: '{file.TemplateKey}'.")
            };

            renderedFiles.Add(new RenderedFile
            {
                RelativeFilePath = file.RelativeFilePath,
                Content = content
            });
        }

        return renderedFiles;
    }

    private static string RenderSolution(GenerationPlan plan)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<Solution>");

        foreach (var project in plan.Projects)
        {
            var projectPath = EscapeXml($"{project.RelativeDirectoryPath}/{project.Name}.csproj");
            builder.AppendLine($"  <Project Path=\"{projectPath}\" />");
        }

        builder.AppendLine("</Solution>");
        return builder.ToString();
    }

    private static string RenderProjectFile(
        GenerationPlan plan,
        PlannedFile file,
        IReadOnlyList<PackageReference> packages)
    {
        var project = FindProjectForFile(plan, file);
        var sdk = project.Kind switch
        {
            GeneratedProjectKind.Web => "Microsoft.NET.Sdk.Web",
            GeneratedProjectKind.Worker => "Microsoft.NET.Sdk.Worker",
            GeneratedProjectKind.ClassLibrary => "Microsoft.NET.Sdk",
            _ => throw new NotSupportedException($"Unsupported project kind: '{project.Kind}'.")
        };

        var builder = new StringBuilder();
        builder.AppendLine($"<Project Sdk=\"{sdk}\">");
        builder.AppendLine();
        builder.AppendLine("  <PropertyGroup>");
        builder.AppendLine($"    <TargetFramework>{TargetFramework}</TargetFramework>");
        builder.AppendLine("    <ImplicitUsings>enable</ImplicitUsings>");
        builder.AppendLine("    <Nullable>enable</Nullable>");
        builder.AppendLine("  </PropertyGroup>");

        if (project.ProjectReferences.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("  <ItemGroup>");

            foreach (var referenceName in project.ProjectReferences)
            {
                var targetProject = FindProjectByName(plan, project.Name, referenceName);
                var relativeReferencePath = EscapeXml(GetRelativeProjectReferencePath(project, targetProject));
                builder.AppendLine($"    <ProjectReference Include=\"{relativeReferencePath}\" />");
            }

            builder.AppendLine("  </ItemGroup>");
        }

        if (packages.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("  <ItemGroup>");

            foreach (var package in packages)
            {
                builder.AppendLine(
                    $"    <PackageReference Include=\"{EscapeXml(package.Id)}\" Version=\"{EscapeXml(package.Version)}\" />");
            }

            builder.AppendLine("  </ItemGroup>");
        }

        builder.AppendLine();
        builder.AppendLine("</Project>");
        return builder.ToString();
    }

    private static string RenderProgram(GenerationPlan plan)
    {
        var configuration = plan.Configuration;
        var projectName = plan.SolutionName;
        var apiStyle = configuration.ApiStyle!.Value;
        var databaseProvider = configuration.DatabaseProvider!.Value;
        var orm = configuration.Orm!.Value;
        var useAuthentication = configuration.UseAuthentication;

        var builder = new StringBuilder();

        var usings = new List<string>();

        if (orm == OrmType.EntityFrameworkCore)
        {
            usings.Add($"using {projectName}.Infrastructure.Persistence;");
            usings.Add("using Microsoft.EntityFrameworkCore;");
        }
        else if (orm == OrmType.Dapper)
        {
            usings.Add($"using {projectName}.Application.Abstractions;");
            usings.Add($"using {projectName}.Infrastructure.Persistence;");
        }

        if (useAuthentication)
        {
            usings.Add("using System.Text;");
            usings.Add("using Microsoft.AspNetCore.Authentication.JwtBearer;");
            usings.Add("using Microsoft.IdentityModel.Tokens;");
        }

        if (usings.Count > 0)
        {
            foreach (var usingDirective in usings)
            {
                builder.AppendLine(usingDirective);
            }

            builder.AppendLine();
        }

        builder.AppendLine($"namespace {projectName}.Api;");
        builder.AppendLine();
        builder.AppendLine("public class Program");
        builder.AppendLine("{");
        builder.AppendLine("    public static void Main(string[] args)");
        builder.AppendLine("    {");
        builder.AppendLine("        var builder = WebApplication.CreateBuilder(args);");
        builder.AppendLine();
        builder.AppendLine("        var connectionString = builder.Configuration.GetConnectionString(\"DefaultConnection\")");
        builder.AppendLine("            ?? throw new InvalidOperationException(\"Connection string 'DefaultConnection' is not configured.\");");
        builder.AppendLine();

        if (orm == OrmType.EntityFrameworkCore)
        {
            var providerMethod = databaseProvider switch
            {
                DatabaseProvider.PostgreSQL => "UseNpgsql",
                DatabaseProvider.SqlServer => "UseSqlServer",
                _ => throw new NotSupportedException($"Unsupported database provider: '{databaseProvider}'.")
            };

            builder.AppendLine("        builder.Services.AddDbContext<ApplicationDbContext>(options =>");
            builder.AppendLine($"            options.{providerMethod}(connectionString));");
        }
        else if (orm == OrmType.Dapper)
        {
            builder.AppendLine("        builder.Services.AddScoped<IDbConnectionFactory>(_ => new DbConnectionFactory(connectionString));");
        }
        else
        {
            throw new NotSupportedException($"Unsupported ORM: '{orm}'.");
        }

        if (apiStyle == ApiStyle.Controller)
        {
            builder.AppendLine("        builder.Services.AddControllers();");
        }

        if (useAuthentication)
        {
            builder.AppendLine();
            builder.AppendLine("        var jwtSection = builder.Configuration.GetSection(\"Jwt\");");
            builder.AppendLine("        var jwtKey = jwtSection[\"Key\"]");
            builder.AppendLine("            ?? throw new InvalidOperationException(\"JWT signing key ('Jwt:Key') is not configured.\");");
            builder.AppendLine();
            builder.AppendLine("        builder.Services");
            builder.AppendLine("            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)");
            builder.AppendLine("            .AddJwtBearer(options =>");
            builder.AppendLine("            {");
            builder.AppendLine("                options.TokenValidationParameters = new TokenValidationParameters");
            builder.AppendLine("                {");
            builder.AppendLine("                    ValidateIssuer = true,");
            builder.AppendLine("                    ValidateAudience = true,");
            builder.AppendLine("                    ValidateLifetime = true,");
            builder.AppendLine("                    ValidateIssuerSigningKey = true,");
            builder.AppendLine("                    ValidIssuer = jwtSection[\"Issuer\"],");
            builder.AppendLine("                    ValidAudience = jwtSection[\"Audience\"],");
            builder.AppendLine("                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))");
            builder.AppendLine("                };");
            builder.AppendLine("            });");
            builder.AppendLine("        builder.Services.AddAuthorization();");
        }

        builder.AppendLine();
        builder.AppendLine("        var app = builder.Build();");
        builder.AppendLine();
        builder.AppendLine("        app.UseHttpsRedirection();");

        if (useAuthentication)
        {
            builder.AppendLine("        app.UseAuthentication();");
            builder.AppendLine("        app.UseAuthorization();");
        }

        if (apiStyle == ApiStyle.Controller)
        {
            builder.AppendLine("        app.MapControllers();");
        }
        else
        {
            builder.AppendLine($"        app.MapGet(\"/\", () => \"{projectName} API is running.\");");
        }

        builder.AppendLine($"        app.MapGet(\"/health\", () => Results.Ok(new {{ service = \"{projectName}\", status = \"healthy\" }}));");
        builder.AppendLine();
        builder.AppendLine("        app.Run();");
        builder.AppendLine("    }");
        builder.AppendLine("}");

        return builder.ToString();
    }

    private static string RenderAppSettings(GenerationPlan plan)
    {
        var configuration = plan.Configuration;
        var projectName = plan.SolutionName;
        var connectionString = configuration.DatabaseProvider!.Value switch
        {
            DatabaseProvider.PostgreSQL =>
                $"Host=localhost;Port=5432;Database={projectName};Username=postgres;Password=postgres",
            DatabaseProvider.SqlServer =>
                $"Server=localhost;Database={projectName};Trusted_Connection=True;TrustServerCertificate=True;",
            var provider => throw new NotSupportedException($"Unsupported database provider: '{provider}'.")
        };

        var settings = new Dictionary<string, object>
        {
            ["Logging"] = new Dictionary<string, object>
            {
                ["LogLevel"] = new Dictionary<string, string>
                {
                    ["Default"] = "Information",
                    ["Microsoft.AspNetCore"] = "Warning"
                }
            },
            ["AllowedHosts"] = "*",
            ["ConnectionStrings"] = new Dictionary<string, string>
            {
                ["DefaultConnection"] = connectionString
            }
        };

        if (configuration.UseAuthentication)
        {
            settings["Jwt"] = new Dictionary<string, string>
            {
                ["Issuer"] = projectName,
                ["Audience"] = projectName,
                ["Key"] = "CHANGE_ME_TO_A_SECURE_KEY_AT_LEAST_32_CHARS"
            };
        }

        return JsonSerializer.Serialize(settings, JsonOptions) + Environment.NewLine;
    }

    private static string RenderAppSettingsDevelopment()
    {
        var settings = new Dictionary<string, object>
        {
            ["Logging"] = new Dictionary<string, object>
            {
                ["LogLevel"] = new Dictionary<string, string>
                {
                    ["Default"] = "Debug",
                    ["Microsoft.AspNetCore"] = "Information"
                }
            }
        };

        return JsonSerializer.Serialize(settings, JsonOptions) + Environment.NewLine;
    }

    private static string RenderGitIgnore()
    {
        return """
            ## .NET / Visual Studio
            bin/
            obj/
            .vs/
            *.user
            *.suo
            *.userosscache
            *.sln.docstates
            *.DotSettings.user

            ## Build / Test artifacts
            TestResults/
            coverage/
            publish/

            ## Secrets / Local overrides
            appsettings.Local.json
            secrets.json
            .env

            ## OS files
            .DS_Store
            Thumbs.db
            """ + Environment.NewLine;
    }

    private static string RenderStatusController(GenerationPlan plan)
    {
        var projectName = plan.SolutionName;

        return $$"""
            using Microsoft.AspNetCore.Mvc;

            namespace {{projectName}}.Api.Controllers;

            [ApiController]
            [Route("api/[controller]")]
            public class StatusController : ControllerBase
            {
                [HttpGet]
                public IActionResult Get()
                {
                    return Ok(new { service = "{{projectName}}", status = "running" });
                }
            }
            """ + Environment.NewLine;
    }

    private static string RenderApplicationDbContext(GenerationPlan plan)
    {
        var projectName = plan.SolutionName;

        return $$"""
            using Microsoft.EntityFrameworkCore;

            namespace {{projectName}}.Infrastructure.Persistence;

            public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
            {
            }
            """ + Environment.NewLine;
    }

    private static string RenderDbConnectionFactoryInterface(GenerationPlan plan)
    {
        var projectName = plan.SolutionName;

        return $$"""
            using System.Data;

            namespace {{projectName}}.Application.Abstractions;

            public interface IDbConnectionFactory
            {
                IDbConnection CreateConnection();
            }
            """ + Environment.NewLine;
    }

    private static string RenderDbConnectionFactory(GenerationPlan plan)
    {
        var projectName = plan.SolutionName;
        var (connectionUsing, connectionType) = plan.Configuration.DatabaseProvider!.Value switch
        {
            DatabaseProvider.PostgreSQL => ("using Npgsql;", "NpgsqlConnection"),
            DatabaseProvider.SqlServer => ("using Microsoft.Data.SqlClient;", "SqlConnection"),
            var provider => throw new NotSupportedException($"Unsupported database provider: '{provider}'.")
        };

        return $$"""
            using System.Data;
            using {{projectName}}.Application.Abstractions;
            {{connectionUsing}}

            namespace {{projectName}}.Infrastructure.Persistence;

            public sealed class DbConnectionFactory(string connectionString) : IDbConnectionFactory
            {
                public IDbConnection CreateConnection()
                {
                    return new {{connectionType}}(connectionString);
                }
            }
            """ + Environment.NewLine;
    }

    private static IReadOnlyList<PackageReference> GetInfrastructurePackages(ProjectConfiguration configuration)
    {
        return (configuration.Orm!.Value, configuration.DatabaseProvider!.Value) switch
        {
            (OrmType.EntityFrameworkCore, DatabaseProvider.PostgreSQL) =>
                [new PackageReference("Npgsql.EntityFrameworkCore.PostgreSQL", "10.0.0")],
            (OrmType.EntityFrameworkCore, DatabaseProvider.SqlServer) =>
                [new PackageReference("Microsoft.EntityFrameworkCore.SqlServer", "10.0.16")],
            (OrmType.Dapper, DatabaseProvider.PostgreSQL) =>
                [
                    new PackageReference("Dapper", "2.1.66"),
                    new PackageReference("Npgsql", "10.0.0")
                ],
            (OrmType.Dapper, DatabaseProvider.SqlServer) =>
                [
                    new PackageReference("Dapper", "2.1.66"),
                    new PackageReference("Microsoft.Data.SqlClient", "6.1.8")
                ],
            var pair => throw new NotSupportedException(
                $"Unsupported ORM/database combination: '{pair.Item1}' with '{pair.Item2}'.")
        };
    }

    private static IReadOnlyList<PackageReference> GetApiPackages(ProjectConfiguration configuration)
    {
        if (!configuration.UseAuthentication)
        {
            return [];
        }

        return [new PackageReference("Microsoft.AspNetCore.Authentication.JwtBearer", "10.0.0")];
    }

    private static PlannedProject FindProjectForFile(GenerationPlan plan, PlannedFile file)
    {
        var project = plan.Projects.FirstOrDefault(
            candidate => string.Equals(
                $"{candidate.RelativeDirectoryPath}/{candidate.Name}.csproj",
                file.RelativeFilePath,
                StringComparison.Ordinal));

        return project ?? throw new InvalidOperationException(
            $"No planned project matches project file '{file.RelativeFilePath}'.");
    }

    private static PlannedProject FindProjectByName(
        GenerationPlan plan,
        string sourceProjectName,
        string referencedProjectName)
    {
        var project = plan.Projects.FirstOrDefault(
            candidate => string.Equals(candidate.Name, referencedProjectName, StringComparison.Ordinal));

        return project ?? throw new InvalidOperationException(
            $"Project '{sourceProjectName}' references unknown project '{referencedProjectName}'.");
    }

    private static string GetRelativeProjectReferencePath(PlannedProject source, PlannedProject target)
    {
        var sourceSegments = source.RelativeDirectoryPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var targetSegments = target.RelativeDirectoryPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        var commonLength = 0;
        var maxCommonLength = Math.Min(sourceSegments.Length, targetSegments.Length);

        while (commonLength < maxCommonLength &&
               string.Equals(sourceSegments[commonLength], targetSegments[commonLength], StringComparison.Ordinal))
        {
            commonLength++;
        }

        var pathParts = new List<string>();

        for (var i = commonLength; i < sourceSegments.Length; i++)
        {
            pathParts.Add("..");
        }

        for (var i = commonLength; i < targetSegments.Length; i++)
        {
            pathParts.Add(targetSegments[i]);
        }

        pathParts.Add($"{target.Name}.csproj");

        return string.Join('\\', pathParts);
    }

    private static string EscapeXml(string value)
    {
        return SecurityElement.Escape(value) ?? string.Empty;
    }

    private sealed record PackageReference(string Id, string Version);
}
