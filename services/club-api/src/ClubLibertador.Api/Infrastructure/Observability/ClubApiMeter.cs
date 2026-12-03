using System.Diagnostics.Metrics;

namespace ClubLibertador.Api.Infrastructure.Observability;

/// <summary>The service's own meter; instruments are created from it by the components that record them.</summary>
public sealed class ClubApiMeter(IMeterFactory meterFactory)
{
    public const string Name = "ClubLibertador.Api";

    public Meter Meter { get; } = meterFactory.Create(Name);
}
