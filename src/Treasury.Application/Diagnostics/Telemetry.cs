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

    private static readonly Counter<long> Transfers = Meter.CreateCounter<long>(
        "treasury.transfers", unit: "{transfer}", description: "Transfer requests by final outcome.");

    public static void CountCompletedTransfer() => Transfers.Add(1, new KeyValuePair<string, object?>("outcome", "completed"));

    public static void CountReplayedTransfer() => Transfers.Add(1, new KeyValuePair<string, object?>("outcome", "replayed"));

    public static void CountRejectedTransfer(string code) =>
        Transfers.Add(1, new KeyValuePair<string, object?>("outcome", "rejected"), new KeyValuePair<string, object?>("code", code));
}
