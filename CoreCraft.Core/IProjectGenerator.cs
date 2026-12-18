using CoreCraft.Core.Models;

namespace CoreCraft.Core;

public interface IProjectGenerator
{
    GenerationResult Generate(ProjectConfiguration configuration);
}
