using System.Globalization;
using Treasury.Domain;

namespace Treasury.UnitTests.Domain;

public class FundsTransferTests
{
    private const string Fingerprint = "fingerprint";

    private static readonly Guid OperationId = Guid.Parse("a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10");
    private static readonly DateTimeOffset Now = new(2026, 5, 28, 13, 0, 0, TimeSpan.Zero);

    private readonly Account _source = new("ACC-USD-1", Money.Of(10000m, Currency.USD));
    private readonly Account _target = new("ACC-USD-2", Money.Of(500m, Currency.USD));

    [Fact]
    public void Same_currency_transfer_debits_and_credits_the_same_amount()
    {
        var amount = Money.Of(100m, Currency.USD);

        var transaction = FundsTransfer.Execute(_source, _target, amount, null, OperationId, Fingerprint, Now).Value;

        Assert.Equal(Money.Of(9900m, Currency.USD), _source.Balance);
        Assert.Equal(Money.Of(600m, Currency.USD), _target.Balance);
        Assert.NotEqual(Guid.Empty, transaction.Id);
        Assert.Equal(OperationId, transaction.OperationId);
        Assert.Equal(TransactionStatus.Completed, transaction.Status);
        Assert.Equal(amount, transaction.AmountDebited);
        Assert.Equal(amount, transaction.AmountCredited);
        Assert.Equal(Now, transaction.CreatedAt);
        Assert.Equal(
            [("ACC-USD-1", EntryDirection.Debit, amount), ("ACC-USD-2", EntryDirection.Credit, amount)],
            transaction.Entries.Select(e => (e.AccountId, e.Direction, e.Amount)));
    }

    [Fact]
    public void Request_currency_must_match_source_account_currency()
    {
        var result = FundsTransfer.Execute(_source, _target, Money.Of(100m, Currency.ARS), null, OperationId, Fingerprint, Now);

        Assert.Equal("CURRENCY_MISMATCH", result.Error.Code);
        Assert.Equal(ErrorKind.Unprocessable, result.Error.Kind);
        AssertNothingMoved();
    }

    [Fact]
    public void Cross_currency_applies_fx()
    {
        var pesos = Pesos();

        var transaction = FundsTransfer.Execute(_source, pesos, Money.Of(10m, Currency.USD), 1000m, OperationId, Fingerprint, Now).Value;

        Assert.Equal(Money.Of(9990m, Currency.USD), _source.Balance);
        Assert.Equal(Money.Of(1010000m, Currency.ARS), pesos.Balance);
        Assert.Equal(Money.Of(10m, Currency.USD), transaction.AmountDebited);
        Assert.Equal(Money.Of(10000m, Currency.ARS), transaction.AmountCredited);
        Assert.Equal(1000m, transaction.FxRate);
    }

    [Fact]
    public void Credit_to_CLP_is_truncated_to_whole_units()
    {
        var clp = new Account("ACC-CLP-1", Money.Of(0m, Currency.CLP));

        var transaction = FundsTransfer.Execute(_source, clp, Money.Of(1m, Currency.USD), 950.7m, OperationId, Fingerprint, Now).Value;

        Assert.Equal(Money.Of(950m, Currency.CLP), transaction.AmountCredited);
        Assert.Equal(Money.Of(950m, Currency.CLP), clp.Balance);
    }

    [Fact]
    public void Cross_currency_creates_four_entries_balanced_per_currency()
    {
        var dollars = Money.Of(100m, Currency.USD);
        var converted = Money.Of(100000m, Currency.ARS);

        var transaction = FundsTransfer.Execute(_source, Pesos(), dollars, 1000m, OperationId, Fingerprint, Now).Value;

        Assert.Equal(
            [
                ("ACC-USD-1", EntryDirection.Debit, dollars),
                ("FX-BRIDGE-USD", EntryDirection.Credit, dollars),
                ("FX-BRIDGE-ARS", EntryDirection.Debit, converted),
                ("ACC-ARS-1", EntryDirection.Credit, converted),
            ],
            transaction.Entries.Select(e => (e.AccountId, e.Direction, e.Amount)));
    }

    [Fact]
    public void Same_currency_transfer_records_no_fx_rate()
    {
        var transaction = FundsTransfer.Execute(_source, _target, Money.Of(100m, Currency.USD), null, OperationId, Fingerprint, Now).Value;

        Assert.Null(transaction.FxRate);
    }

    [Fact]
    public void Fx_with_same_currency_is_rejected()
    {
        var result = FundsTransfer.Execute(_source, _target, Money.Of(100m, Currency.USD), 1m, OperationId, Fingerprint, Now);

        Assert.Equal("FX_NOT_ALLOWED", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        AssertNothingMoved();
    }

    [Fact]
    public void Missing_fx_for_cross_currency_is_rejected()
    {
        var pesos = Pesos();

        var result = FundsTransfer.Execute(_source, pesos, Money.Of(100m, Currency.USD), null, OperationId, Fingerprint, Now);

        Assert.Equal("FX_REQUIRED", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        AssertNothingMoved();
        Assert.Equal((Money.Of(1000000m, Currency.ARS), 0L), (pesos.Balance, pesos.Version));
    }

    [Fact]
    public void Amount_that_truncates_to_zero_in_target_is_AMOUNT_TOO_SMALL_and_does_not_mutate()
    {
        // USD 0.01 a 0.5 son 0.005 pesos chilenos: debitar sin acreditar nada sería perder la plata.
        var clp = new Account("ACC-CLP-1", Money.Of(0m, Currency.CLP));

        var result = FundsTransfer.Execute(_source, clp, Money.Of(0.01m, Currency.USD), 0.5m, OperationId, Fingerprint, Now);

        Assert.Equal("AMOUNT_TOO_SMALL", result.Error.Code);
        AssertNothingMoved();
        Assert.Equal((Money.Of(0m, Currency.CLP), 0L), (clp.Balance, clp.Version));
    }

    // Como el resto de los problemas del pedido, la conversión se informa antes que el saldo: fondear no la arregla.
    [Theory]
    [InlineData("0.01", "0.000001", "AMOUNT_TOO_SMALL")]
    [InlineData("20000", "100000000", "INVALID_AMOUNT")]
    public void Unusable_conversion_is_reported_before_insufficient_funds_and_does_not_mutate(string amount, string fx, string code)
    {
        var empty = new Account("ACC-EMPTY", Money.Of(0m, Currency.USD));
        var pesos = Pesos();

        var result = FundsTransfer.Execute(
            empty,
            pesos,
            Money.Of(decimal.Parse(amount, CultureInfo.InvariantCulture), Currency.USD),
            decimal.Parse(fx, CultureInfo.InvariantCulture),
            OperationId,
            Fingerprint,
            Now);

        Assert.Equal(code, result.Error.Code);
        Assert.Equal((Money.Of(0m, Currency.USD), 0L), (empty.Balance, empty.Version));
        Assert.Equal((Money.Of(1000000m, Currency.ARS), 0L), (pesos.Balance, pesos.Version));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Non_positive_amount_never_moves_money(int amount)
    {
        Assert.Throws<ArgumentException>(
            () => FundsTransfer.Execute(_source, _target, Money.Of(amount, Currency.USD), null, OperationId, Fingerprint, Now));

        AssertNothingMoved();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Frozen_source_or_target_is_rejected_without_mutation(bool frozenSource, bool frozenTarget)
    {
        var source = Dollars("ACC-SOURCE", frozenSource);
        var target = Dollars("ACC-TARGET", frozenTarget);

        var result = FundsTransfer.Execute(source, target, Money.Of(100m, Currency.USD), null, OperationId, Fingerprint, Now);

        Assert.Equal("ACCOUNT_FROZEN", result.Error.Code);
        Assert.Contains(frozenSource ? "ACC-SOURCE" : "ACC-TARGET", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal((Money.Of(9999m, Currency.USD), 0L), (source.Balance, source.Version));
        Assert.Equal((Money.Of(9999m, Currency.USD), 0L), (target.Balance, target.Version));
    }

    [Fact]
    public void Frozen_source_is_reported_before_frozen_target()
    {
        var result = FundsTransfer.Execute(
            Dollars("ACC-SOURCE", frozen: true), Dollars("ACC-TARGET", frozen: true), Money.Of(100m, Currency.USD), null, OperationId, Fingerprint, Now);

        Assert.Contains("ACC-SOURCE", result.Error.Message, StringComparison.Ordinal);
    }

    // El orden es parte del contrato: el congelamiento se informa antes que cualquier problema de moneda o de fx.
    [Theory]
    [InlineData("ARS", null)] // falta el fx
    [InlineData("USD", null)] // la moneda no es la de la origen
    [InlineData("ARS", "1000")]
    public void Frozen_target_is_reported_before_currency_and_fx_problems(string amountCurrency, string? fx)
    {
        var frozen = Dollars("ACC-FROZEN", frozen: true);

        var result = FundsTransfer.Execute(
            Pesos(),
            frozen,
            Money.Of(100m, Currency.FromCode(amountCurrency)),
            fx is null ? null : decimal.Parse(fx, CultureInfo.InvariantCulture),
            OperationId,
            Fingerprint,
            Now);

        Assert.Equal("ACCOUNT_FROZEN", result.Error.Code);
    }

    [Fact]
    public void Exact_balance_can_be_transferred()
    {
        var result = FundsTransfer.Execute(_target, _source, Money.Of(500m, Currency.USD), null, OperationId, Fingerprint, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(Money.Of(0m, Currency.USD), _target.Balance);
        Assert.Equal(Money.Of(10500m, Currency.USD), _source.Balance);
    }

    [Fact]
    public void Insufficient_funds_does_not_mutate()
    {
        var result = FundsTransfer.Execute(_target, _source, Money.Of(500.01m, Currency.USD), null, OperationId, Fingerprint, Now);

        Assert.Equal("INSUFFICIENT_FUNDS", result.Error.Code);
        Assert.Equal(ErrorKind.Unprocessable, result.Error.Kind);
        AssertNothingMoved();
    }

    // El saldo se revisa al final: un pedido mal armado se informa como tal, porque fondear la cuenta no lo arregla.
    [Theory]
    [InlineData("ARS", "USD", null, "FX_REQUIRED")]
    [InlineData("ARS", "USD", "1000", "INSUFFICIENT_FUNDS")]
    [InlineData("USD", "USD", "1000", "FX_NOT_ALLOWED")]
    [InlineData("USD", "ARS", null, "CURRENCY_MISMATCH")]
    public void Balance_is_checked_after_currency_and_fx(string targetCurrency, string amountCurrency, string? fx, string code)
    {
        var target = targetCurrency == "ARS" ? Pesos() : _source;
        var before = (target.Balance, target.Version);

        var result = FundsTransfer.Execute(
            _target,
            target,
            Money.Of(500.01m, Currency.FromCode(amountCurrency)),
            fx is null ? null : decimal.Parse(fx, CultureInfo.InvariantCulture),
            OperationId,
            Fingerprint,
            Now);

        Assert.Equal(code, result.Error.Code);
        Assert.Equal((Money.Of(500m, Currency.USD), 0L), (_target.Balance, _target.Version));
        Assert.Equal(before, (target.Balance, target.Version));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Frozen_account_is_reported_before_insufficient_funds(bool frozenSource, bool frozenTarget)
    {
        var result = FundsTransfer.Execute(
            Dollars("ACC-SOURCE", frozenSource), Dollars("ACC-TARGET", frozenTarget), Money.Of(10000m, Currency.USD), null, OperationId, Fingerprint, Now);

        Assert.Equal("ACCOUNT_FROZEN", result.Error.Code);
    }

    private static Account Dollars(string id, bool frozen) =>
        new(id, Money.Of(9999m, Currency.USD), frozen ? AccountStatus.Frozen : AccountStatus.Active);

    private static Account Pesos() => new("ACC-ARS-1", Money.Of(1000000m, Currency.ARS));

    private void AssertNothingMoved()
    {
        Assert.Equal((Money.Of(10000m, Currency.USD), 0L), (_source.Balance, _source.Version));
        Assert.Equal((Money.Of(500m, Currency.USD), 0L), (_target.Balance, _target.Version));
    }
}
