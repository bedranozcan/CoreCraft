using CoreCraft.Core.Models;

namespace CoreCraft.Core;

public interface IGenerationPlanner
{
    GenerationPlan CreatePlan(ProjectConfiguration configuration);
}
