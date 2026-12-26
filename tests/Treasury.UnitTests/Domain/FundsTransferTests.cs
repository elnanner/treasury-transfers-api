using Treasury.Domain;

namespace Treasury.UnitTests.Domain;

public class FundsTransferTests
{
    private static readonly Guid OperationId = Guid.Parse("a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10");
    private static readonly DateTimeOffset Now = new(2026, 5, 28, 13, 0, 0, TimeSpan.Zero);

    private readonly Account _source = new("ACC-USD-1", Money.Of(10000m, Currency.USD));
    private readonly Account _target = new("ACC-USD-2", Money.Of(500m, Currency.USD));

    [Fact]
    public void Same_currency_transfer_debits_and_credits_the_same_amount()
    {
        var amount = Money.Of(100m, Currency.USD);

        var transaction = FundsTransfer.Execute(_source, _target, amount, OperationId, Now).Value;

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
        var result = FundsTransfer.Execute(_source, _target, Money.Of(100m, Currency.ARS), OperationId, Now);

        Assert.Equal("CURRENCY_MISMATCH", result.Error.Code);
        Assert.Equal(ErrorKind.Unprocessable, result.Error.Kind);
        AssertNothingMoved();
    }

    [Fact]
    public void Rejected_credit_does_not_leave_a_debit_behind()
    {
        // La origen acepta el débito y la destino rechaza el crédito: el caso que perdería dinero si se debitara primero.
        var pesos = new Account("ACC-ARS-1", Money.Of(1000000m, Currency.ARS));

        var result = FundsTransfer.Execute(_source, pesos, Money.Of(100m, Currency.USD), OperationId, Now);

        Assert.Equal("CURRENCY_MISMATCH", result.Error.Code);
        Assert.Contains("ACC-ARS-1", result.Error.Message, StringComparison.Ordinal);
        AssertNothingMoved();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Non_positive_amount_never_moves_money(int amount)
    {
        Assert.Throws<ArgumentException>(
            () => FundsTransfer.Execute(_source, _target, Money.Of(amount, Currency.USD), OperationId, Now));

        AssertNothingMoved();
    }

    private void AssertNothingMoved()
    {
        Assert.Equal((Money.Of(10000m, Currency.USD), 0L), (_source.Balance, _source.Version));
        Assert.Equal((Money.Of(500m, Currency.USD), 0L), (_target.Balance, _target.Version));
    }
}
