using System.Globalization;
using Treasury.Application.Transfers;

namespace Treasury.UnitTests.Application;

public class RequestFingerprintTests
{
    // Hash calculado con sha256sum sobre "ACC-USD-2|ACC-USD-1|500|USD|". Si cambia, los reintentos de operaciones ya
    // guardadas dejan de reconocerse: habría que migrar la columna.
    [Fact]
    public void Fingerprint_is_the_sha256_of_the_normalized_request() =>
        Assert.Equal(
            "ed3d2b575362b8f4e1635ba1fa3d2ff73457f8c353e498f983239f09774adcca",
            Fingerprint("ACC-USD-2", "ACC-USD-1", "500.00"));

    [Fact]
    public void Trailing_zeros_do_not_change_the_fingerprint()
    {
        Assert.Equal(Fingerprint(amount: "100"), Fingerprint(amount: "100.0"));
        Assert.Equal(Fingerprint(amount: "100"), Fingerprint(amount: "100.00"));
        Assert.Equal(Fingerprint(fx: "1000"), Fingerprint(fx: "1000.000000"));
    }

    [Fact]
    public void Every_field_changes_the_fingerprint()
    {
        string[] fingerprints =
        [
            Fingerprint(),
            Fingerprint(source: "ACC-USD-3"),
            Fingerprint(target: "ACC-USD-3"),
            Fingerprint(source: "ACC-USD-2", target: "ACC-USD-1"),
            Fingerprint(amount: "100.01"),
            Fingerprint(currency: "ARS"),
            Fingerprint(fx: "1000"),
            Fingerprint(fx: "1000.000001"),
        ];

        Assert.Equal(fingerprints.Length, fingerprints.Distinct().Count());
    }

    // En es-AR 0.5 se escribe 0,5: la huella no puede depender de la máquina donde corre la API.
    [Fact]
    public void Fingerprint_does_not_depend_on_the_culture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var expected = Fingerprint(amount: "1234.5", fx: "0.000001");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("es-AR");

            Assert.Equal(expected, Fingerprint(amount: "1234.5", fx: "0.000001"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static string Fingerprint(
        string source = "ACC-USD-1", string target = "ACC-USD-2", string amount = "100", string currency = "USD", string? fx = null) =>
        new CreateTransferCommand(
            Guid.NewGuid(),
            source,
            target,
            decimal.Parse(amount, CultureInfo.InvariantCulture),
            currency,
            fx is null ? null : decimal.Parse(fx, CultureInfo.InvariantCulture)).Fingerprint();
}
