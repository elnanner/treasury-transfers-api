using System.Diagnostics.Metrics;
using Treasury.Application.Diagnostics;

namespace Treasury.UnitTests.Fakes;

/// <summary>
/// Escucha el contador <c>treasury.transfers</c>. El contador es estático: solo sirve mientras una única clase de
/// tests envíe transferencias por el pipeline, porque xunit corre las clases en paralelo.
/// </summary>
internal sealed class TransferCounter : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly List<string> _outcomes = [];

    public TransferCounter()
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == Telemetry.Name && instrument.Name == "treasury.transfers")
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            var outcome = string.Join(' ', tags.ToArray().Select(tag => $"{tag.Key}={tag.Value}"));
            _outcomes.Add($"{value} {outcome}");
        });
        _listener.Start();
    }

    /// <summary>Cada medición como "valor outcome=… code=…".</summary>
    public IReadOnlyList<string> Outcomes => _outcomes;

    public void Clear() => _outcomes.Clear();

    public void Dispose() => _listener.Dispose();
}
