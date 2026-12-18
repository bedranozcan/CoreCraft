using CoreCraft.Core.Models;

namespace CoreCraft.Core;

public interface ITemplateRenderer
{
    IReadOnlyList<RenderedFile> Render(GenerationPlan plan);
}
