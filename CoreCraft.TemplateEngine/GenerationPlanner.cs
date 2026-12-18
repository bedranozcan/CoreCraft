using CoreCraft.Core;
using CoreCraft.Core.Models;

namespace CoreCraft.TemplateEngine;

public class GenerationPlanner : IGenerationPlanner
{
    public GenerationPlan CreatePlan(ProjectConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ProjectNameValidator.Validate(configuration.ProjectName, nameof(configuration));

        if (configuration.ProjectType != ProjectType.WebApi ||
            configuration.Architecture != ArchitectureType.CleanArchitecture)
        {
            var architecture = configuration.Architecture?.ToString() ?? "no architecture";

            throw new InvalidOperationException(
                $"Unsupported configuration: {configuration.ProjectType} with {architecture}. Supported configuration: Web API with Clean Architecture.");
        }

        if (configuration.ApiStyle is null ||
            configuration.DatabaseProvider is null ||
            configuration.Orm is null)
        {
            throw new InvalidOperationException(
                "Web API with Clean Architecture requires an API style, database provider, and ORM.");
        }

        var plan = CreateCleanArchitectureWebApi(configuration);
        ValidateProjectReferences(plan.Projects);
        return plan;
    }

    private static GenerationPlan CreateCleanArchitectureWebApi(ProjectConfiguration configuration)
    {
        var name = configuration.ProjectName;
        var domain = $"{name}.Domain";
        var application = $"{name}.Application";
        var infrastructure = $"{name}.Infrastructure";
        var api = $"{name}.Api";

        var folders = new List<PlannedFolder>
        {
            new() { RelativePath = "src" },
            new() { RelativePath = Relative("src", domain) },
            new() { RelativePath = Relative("src", domain, "Entities") },
            new() { RelativePath = Relative("src", application) },
            new() { RelativePath = Relative("src", application, "Abstractions") },
            new() { RelativePath = Relative("src", infrastructure) },
            new() { RelativePath = Relative("src", infrastructure, "Persistence") },
            new() { RelativePath = Relative("src", api) }
        };

        var files = new List<PlannedFile>
        {
            new()
            {
                RelativeFilePath = $"{name}.slnx",
                TemplateKey = "clean-architecture/solution"
            },
            new()
            {
                RelativeFilePath = ".gitignore",
                TemplateKey = "clean-architecture/gitignore"
            },
            new()
            {
                RelativeFilePath = Relative("src", domain, $"{domain}.csproj"),
                TemplateKey = "clean-architecture/domain/csproj"
            },
            new()
            {
                RelativeFilePath = Relative("src", application, $"{application}.csproj"),
                TemplateKey = "clean-architecture/application/csproj"
            },
            new()
            {
                RelativeFilePath = Relative("src", infrastructure, $"{infrastructure}.csproj"),
                TemplateKey = "clean-architecture/infrastructure/csproj"
            },
            new()
            {
                RelativeFilePath = Relative("src", api, $"{api}.csproj"),
                TemplateKey = "clean-architecture/api/csproj"
            },
            new()
            {
                RelativeFilePath = Relative("src", api, "Program.cs"),
                TemplateKey = "clean-architecture/api/program"
            },
            new()
            {
                RelativeFilePath = Relative("src", api, "appsettings.json"),
                TemplateKey = "clean-architecture/api/appsettings"
            },
            new()
            {
                RelativeFilePath = Relative("src", api, "appsettings.Development.json"),
                TemplateKey = "clean-architecture/api/appsettings-development"
            }
        };

        if (configuration.Orm == OrmType.EntityFrameworkCore)
        {
            files.Add(new PlannedFile
            {
                RelativeFilePath = Relative("src", infrastructure, "Persistence", "ApplicationDbContext.cs"),
                TemplateKey = "clean-architecture/infrastructure/dbcontext"
            });
        }
        else if (configuration.Orm == OrmType.Dapper)
        {
            files.Add(new PlannedFile
            {
                RelativeFilePath = Relative("src", application, "Abstractions", "IDbConnectionFactory.cs"),
                TemplateKey = "clean-architecture/application/db-connection-factory"
            });
            files.Add(new PlannedFile
            {
                RelativeFilePath = Relative("src", infrastructure, "Persistence", "DbConnectionFactory.cs"),
                TemplateKey = "clean-architecture/infrastructure/db-connection-factory"
            });
        }

        if (configuration.ApiStyle == ApiStyle.Controller)
        {
            folders.Add(new PlannedFolder { RelativePath = Relative("src", api, "Controllers") });
            files.Add(new PlannedFile
            {
                RelativeFilePath = Relative("src", api, "Controllers", "StatusController.cs"),
                TemplateKey = "clean-architecture/api/status-controller"
            });
        }

        return new GenerationPlan
        {
            Configuration = configuration,
            SolutionName = name,
            Projects =
            [
                new PlannedProject
                {
                    Name = domain,
                    RelativeDirectoryPath = Relative("src", domain),
                    Kind = GeneratedProjectKind.ClassLibrary,
                    ProjectReferences = []
                },
                new PlannedProject
                {
                    Name = application,
                    RelativeDirectoryPath = Relative("src", application),
                    Kind = GeneratedProjectKind.ClassLibrary,
                    ProjectReferences = [domain]
                },
                new PlannedProject
                {
                    Name = infrastructure,
                    RelativeDirectoryPath = Relative("src", infrastructure),
                    Kind = GeneratedProjectKind.ClassLibrary,
                    ProjectReferences = [application]
                },
                new PlannedProject
                {
                    Name = api,
                    RelativeDirectoryPath = Relative("src", api),
                    Kind = GeneratedProjectKind.Web,
                    ProjectReferences = [application, infrastructure]
                }
            ],
            Folders = folders,
            Files = files
        };
    }

    private static void ValidateProjectReferences(IReadOnlyList<PlannedProject> projects)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var project in projects)
        {
            if (!names.Add(project.Name))
            {
                throw new InvalidOperationException($"Duplicate project name '{project.Name}'.");
            }
        }

        foreach (var project in projects)
        {
            foreach (var reference in project.ProjectReferences)
            {
                if (reference == project.Name)
                {
                    throw new InvalidOperationException($"Project '{project.Name}' references itself.");
                }

                if (!names.Contains(reference))
                {
                    throw new InvalidOperationException(
                        $"Project '{project.Name}' references unknown project '{reference}'.");
                }
            }
        }
    }

    private static string Relative(params string[] parts) => string.Join('/', parts);
}
