using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Treasury.Application.Diagnostics;

/// <summary>
/// Fuentes propias de trazas y métricas. Son tipos de .NET: la aplicación no depende de OpenTelemetry, que se conecta
/// a estos nombres desde el composition root.
/// </summary>
public static class Telemetry
{
    public const string Name = "Treasury";

    public const string OperationIdTag = "treasury.operation_id";

    public const string OutcomeTag = "treasury.outcome";

    public static readonly ActivitySource ActivitySource = new(Name);

    public static readonly Meter Meter = new(Name);
}
