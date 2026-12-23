using TailorFit.BuildingBlocks.Infrastructure.Observability;
using TailorFit.Modules.Audit.Application;

namespace TailorFit.Modules.Audit.Infrastructure;

/// <summary>Error log text goes through the same masking as the application logs.</summary>
internal sealed class PiiErrorTextMask : IErrorTextMask
{
    public string Mask(string text) => PiiRedaction.Mask(text);
}
