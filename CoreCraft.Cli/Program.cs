
using Spectre.Console;
using System.CommandLine;
using CoreCraft.Cli;
using CoreCraft.Core;
using CoreCraft.Core.Models;
using CoreCraft.Infrastructure;
using CoreCraft.TemplateEngine;

var rootCommand = new RootCommand("CoreCraft - .NET Project Generator");

var createCommand = new Command("create", "Create a new .NET project");

createCommand.SetAction(parseResult =>
{
    AnsiConsole.Write(
        new FigletText("CoreCraft").Color(Color.Cyan1));

    var projectTypeChoice = AnsiConsole.Prompt(
        new SelectionPrompt<string>()
            .Title("[cyan]What would you like to create?[/]")
            .AddChoices(
                "ASP.NET Core Web API",
                "Worker Service",
                "Class Library"));

    var projectType = projectTypeChoice switch
    {
        "ASP.NET Core Web API" => ProjectType.WebApi,
        "Worker Service" => ProjectType.WorkerService,
        "Class Library" => ProjectType.ClassLibrary,
        _ => throw new InvalidOperationException()
    };

    if (!CliPreflight.IsSupportedProjectType(projectType))
    {
        AnsiConsole.MarkupLine(
            $"[red]Unsupported project type: {Markup.Escape(projectTypeChoice)}. Currently supported: ASP.NET Core Web API with Clean Architecture.[/]");
        return 1;
    }

    var architectureChoice = AnsiConsole.Prompt(
        new SelectionPrompt<string>()
            .Title("[cyan]Select architecture:[/]")
            .AddChoices(
                "Clean Architecture",
                "N-Layer Architecture",
                "Vertical Slice Architecture"));

    var architecture = architectureChoice switch
    {
        "Clean Architecture" => ArchitectureType.CleanArchitecture,
        "N-Layer Architecture" => ArchitectureType.NLayer,
        "Vertical Slice Architecture" => ArchitectureType.VerticalSlice,
        _ => throw new InvalidOperationException()
    };

    if (!CliPreflight.IsSupportedArchitecture(architecture))
    {
        AnsiConsole.MarkupLine(
            $"[red]Unsupported architecture: {Markup.Escape(architectureChoice)}. Currently supported: ASP.NET Core Web API with Clean Architecture.[/]");
        return 1;
    }

    var projectName = AnsiConsole.Prompt(
        new TextPrompt<string>("[cyan]Project name:[/]")
            .PromptStyle("green")
            .Validate(name =>
                ProjectNameValidator.TryValidate(name, out var errorMessage)
                    ? ValidationResult.Success()
                    : ValidationResult.Error($"[red]{Markup.Escape(errorMessage)}[/]")));

    var outputDirectory = AnsiConsole.Prompt(
        new TextPrompt<string>("[cyan]Output directory:[/]")
            .PromptStyle("green")
            .Validate(ValidateOutputDirectory));

    var trimmedOutputDirectory = outputDirectory.Trim();
    var targetDirectory = CliPreflight.ResolveTargetDirectory(trimmedOutputDirectory, projectName);

    if (CliPreflight.TargetExists(targetDirectory))
    {
        AnsiConsole.MarkupLine(
            $"[red]The target directory already exists: {Markup.Escape(targetDirectory)}. No files were modified. Please choose a different project name or output directory.[/]");
        return 1;
    }

    var configuration = new ProjectConfiguration
    {
        ProjectName = projectName,
        OutputDirectory = trimmedOutputDirectory,
        ProjectType = projectType,
        Architecture = architecture
    };

    {
        var apiStyleChoice = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title("[cyan]Select API development approach:[/]")
                .AddChoices(
                    "Controller-based API",
                    "Minimal API"));

        configuration.ApiStyle = apiStyleChoice switch
        {
            "Controller-based API" => ApiStyle.Controller,
            "Minimal API" => ApiStyle.MinimalApi,
            _ => throw new InvalidOperationException()
        };


        var databaseChoice = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title("[cyan]Select database:[/]")
                .AddChoices("PostgreSQL", "SQL Server"));

        configuration.DatabaseProvider = databaseChoice switch
        {
            "PostgreSQL" => DatabaseProvider.PostgreSQL,
            "SQL Server" => DatabaseProvider.SqlServer,
            _ => throw new InvalidOperationException()
        };

        var ormChoice = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title("[cyan]Select ORM:[/]")
                .AddChoices("Entity Framework Core", "Dapper"));

        configuration.Orm = ormChoice switch
        {
            "Entity Framework Core" => OrmType.EntityFrameworkCore,
            "Dapper" => OrmType.Dapper,
            _ => throw new InvalidOperationException()
        };

        var useAuthentication = AnsiConsole.Confirm(
            "[cyan]Do you want to enable authentication?[/]",
            defaultValue: true);

        configuration.UseAuthentication = useAuthentication;

    }

    AnsiConsole.WriteLine();

    var table = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("Setting")
        .AddColumn("Selection");

    table.AddRow("Project Name", Markup.Escape(configuration.ProjectName));
    table.AddRow("Output Directory", Markup.Escape(configuration.OutputDirectory));
    table.AddRow("Target Directory", Markup.Escape(targetDirectory));
    table.AddRow("Project Type", configuration.ProjectType.ToString());
    table.AddRow("Architecture", configuration.Architecture?.ToString() ?? "N/A");
    table.AddRow("API Style", configuration.ApiStyle?.ToString() ?? "N/A");
    table.AddRow("Database", configuration.DatabaseProvider?.ToString() ?? "N/A");
    table.AddRow("ORM", configuration.Orm?.ToString() ?? "N/A");
    table.AddRow("Authentication", configuration.UseAuthentication ? "Enabled" : "Disabled");

    AnsiConsole.Write(table);

    AnsiConsole.WriteLine();

    var longPathWarning = CliPreflight.GetWindowsLongPathWarning(
        targetDirectory,
        configuration.ProjectName,
        OperatingSystem.IsWindows());

    if (longPathWarning is not null)
    {
        AnsiConsole.MarkupLine($"[yellow]Warning: {Markup.Escape(longPathWarning)}[/]");
        AnsiConsole.WriteLine();
    }

    var confirmed = AnsiConsole.Confirm(
        "[cyan]Create the project with these settings?[/]",
        defaultValue: true);

    if (!confirmed)
    {
        AnsiConsole.MarkupLine("[yellow]Project creation cancelled.[/]");
        return 0;
    }

    IGenerationPlanner planner = new GenerationPlanner();
    ITemplateRenderer renderer = new TemplateRenderer();
    IProjectWriter writer = new FileSystemProjectWriter();
    IProjectGenerator generator = new ProjectGenerator(planner, renderer, writer);

    try
    {
        var result = generator.Generate(configuration);

        AnsiConsole.MarkupLine("[green]Project created successfully.[/]");
        AnsiConsole.MarkupLine($"[cyan]Location:[/] {Markup.Escape(result.TargetDirectory)}");
        AnsiConsole.MarkupLine($"[cyan]Directories created:[/] {result.CreatedDirectories.Count}");
        AnsiConsole.MarkupLine($"[cyan]Files created:[/] {result.CreatedFiles.Count}");
        return 0;
    }
    catch (IOException exception)
    {
        var message = exception.Message.StartsWith("Target directory already exists", StringComparison.OrdinalIgnoreCase)
            ? "The target directory already exists. No files were modified. Please choose a different project name or output directory."
            : "A file system error occurred while creating the project. Please check the output directory path and permissions.";

        AnsiConsole.MarkupLine($"[red]{Markup.Escape(message)}[/]");
        return 1;
    }
    catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or NotSupportedException)
    {
        AnsiConsole.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
        return 1;
    }
    catch (Exception)
    {
        AnsiConsole.MarkupLine("[red]An unexpected error occurred while creating the project.[/]");
        return 1;
    }

    static ValidationResult ValidateOutputDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return ValidationResult.Error("[red]Output directory is required.[/]");
        }

        var candidate = path.Trim();

        if (candidate.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
            HasInvalidPathSegment(candidate))
        {
            return ValidationResult.Error("[red]Output directory contains invalid characters.[/]");
        }

        try
        {
            var fullPath = Path.GetFullPath(candidate);

            if (File.Exists(fullPath))
            {
                return ValidationResult.Error("[red]Output path points to an existing file.[/]");
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            return ValidationResult.Error("[red]Invalid output directory.[/]");
        }

        return ValidationResult.Success();
    }

    static bool HasInvalidPathSegment(string path)
    {
        var invalidFileNameChars = Path.GetInvalidFileNameChars();

        foreach (var segment in path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (segment.Length == 0 || segment == "." || segment == "..")
            {
                continue;
            }

            var name = segment;
            if (name.Length >= 2 && name[1] == ':' && char.IsLetter(name[0]))
            {
                name = name[2..];
                if (name.Length == 0)
                {
                    continue;
                }
            }

            if (name.IndexOfAny(invalidFileNameChars) >= 0)
            {
                return true;
            }
        }

        return false;
    }
});

rootCommand.Subcommands.Add(createCommand);

return rootCommand.Parse(args).Invoke();
