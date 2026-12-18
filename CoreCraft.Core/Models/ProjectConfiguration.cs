
namespace CoreCraft.Core.Models;

public class ProjectConfiguration
{
    public required string ProjectName { get; set; }

    public required string OutputDirectory { get; set; }

    public ProjectType ProjectType { get; set; }

    public ArchitectureType? Architecture { get; set; }

    public ApiStyle? ApiStyle { get; set; }

    public DatabaseProvider? DatabaseProvider { get; set; }

    public OrmType? Orm { get; set; }

    public bool UseAuthentication { get; set; }
}

public enum ProjectType
{
    WebApi,
    WorkerService,
    ClassLibrary
}

public enum ArchitectureType
{
    CleanArchitecture,
    NLayer,
    VerticalSlice
}

public enum ApiStyle
{
    Controller,
    MinimalApi
}

public enum DatabaseProvider
{
    PostgreSQL,
    SqlServer
}

public enum OrmType
{
    EntityFrameworkCore,
    Dapper
}
