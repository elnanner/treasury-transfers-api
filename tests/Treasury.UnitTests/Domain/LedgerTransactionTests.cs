using Treasury.Domain;

namespace Treasury.UnitTests.Domain;

public class LedgerTransactionTests
{
    private static readonly DateTimeOffset Now = new(2026, 5, 28, 13, 0, 0, TimeSpan.Zero);
    private static readonly Money Usd100 = Money.Of(100m, Currency.USD);

    [Fact]
    public void Ledger_entries_balance_to_zero_per_currency()
    {
        var transaction = Create(Usd100, Usd100, Debit("A", Usd100), Credit("B", Usd100));

        Assert.Equal(2, transaction.Entries.Count);
        Assert.All(
            transaction.Entries.GroupBy(e => e.Amount.Currency),
            currency => Assert.Equal(0m, currency.Sum(e => e.Direction == EntryDirection.Credit ? e.Amount.Amount : -e.Amount.Amount)));
    }

    [Fact]
    public void Unbalanced_transaction_cannot_be_created()
    {
        var oneCentMore = Money.Of(100.01m, Currency.USD);

        Assert.Throws<LedgerImbalanceException>(
            () => Create(Usd100, oneCentMore, Debit("A", Usd100), Credit("B", oneCentMore)));
        Assert.Throws<LedgerImbalanceException>(() => Create(Usd100, Usd100, Debit("A", Usd100)));
        Assert.Throws<LedgerImbalanceException>(() => Create(Usd100, Usd100));
    }

    [Fact]
    public void Same_number_in_different_currencies_does_not_balance()
    {
        var ars100 = Money.Of(100m, Currency.ARS);

        Assert.Throws<LedgerImbalanceException>(
            () => Create(Usd100, ars100, Debit("A", Usd100), Credit("B", ars100)));
    }

    [Fact]
    public void Header_must_match_entries()
    {
        var usd50 = Money.Of(50m, Currency.USD);

        // Los asientos suman cero, pero la cabecera dice otro monto u otras cuentas.
        Assert.Throws<LedgerImbalanceException>(() => Create(Usd100, Usd100, Debit("A", usd50), Credit("B", usd50)));
        Assert.Throws<LedgerImbalanceException>(() => Create(Usd100, Usd100, Debit("B", Usd100), Credit("A", Usd100)));
        Assert.Throws<LedgerImbalanceException>(() => Create(Usd100, Usd100, Debit("A", Usd100), Credit("C", Usd100)));
    }

    [Fact]
    public void Entry_amount_must_be_positive_and_the_exception_does_not_reveal_it()
    {
        // La excepción termina en el log, y los montos no se registran.
        var exception = Assert.Throws<ArgumentException>(() => Debit("A", Money.Of(-987m, Currency.USD)));

        Assert.DoesNotContain("987", exception.Message, StringComparison.Ordinal);
    }

    private static LedgerEntry Debit(string account, Money amount) => new(account, EntryDirection.Debit, amount, Now);

    private static LedgerEntry Credit(string account, Money amount) => new(account, EntryDirection.Credit, amount, Now);

    private static LedgerTransaction Create(Money debited, Money credited, params LedgerEntry[] entries) =>
        LedgerTransaction.Create(Guid.NewGuid(), "fingerprint", "A", "B", debited, credited, fxRate: null, Now, entries);
}
