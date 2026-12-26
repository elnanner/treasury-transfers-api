using Treasury.Domain;

namespace Treasury.UnitTests.Domain;

public class AccountTests
{
    [Fact]
    public void New_account_takes_its_currency_from_the_balance()
    {
        var account = new Account("ACC-USD-1", Money.Of(10000m, Currency.USD));

        Assert.Equal("ACC-USD-1", account.Id);
        Assert.Equal(Currency.USD, account.Currency);
        Assert.Equal(Money.Of(10000m, Currency.USD), account.Balance);
        Assert.Equal(0, account.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Account_requires_an_id(string id) =>
        Assert.Throws<ArgumentException>(() => new Account(id, Money.Of(0m, Currency.USD)));

    [Fact]
    public void Debit_and_credit_move_the_balance_and_bump_the_version()
    {
        var account = new Account("ACC-USD-1", Money.Of(10000m, Currency.USD));

        Assert.True(account.Debit(Money.Of(100m, Currency.USD)).IsSuccess);
        Assert.Equal(Money.Of(9900m, Currency.USD), account.Balance);
        Assert.Equal(1, account.Version);

        Assert.True(account.Credit(Money.Of(0.01m, Currency.USD)).IsSuccess);
        Assert.Equal(Money.Of(9900.01m, Currency.USD), account.Balance);
        Assert.Equal(2, account.Version);
    }

    [Fact]
    public void Debit_and_credit_in_another_currency_are_rejected_without_changing_the_account()
    {
        var account = new Account("ACC-USD-1", Money.Of(10000m, Currency.USD));
        var pesos = Money.Of(100m, Currency.ARS);

        Assert.Equal("CURRENCY_MISMATCH", account.CanDebit(pesos).Error.Code);
        Assert.Equal("CURRENCY_MISMATCH", account.Debit(pesos).Error.Code);
        Assert.Equal("CURRENCY_MISMATCH", account.CanCredit(pesos).Error.Code);
        Assert.Equal("CURRENCY_MISMATCH", account.Credit(pesos).Error.Code);
        Assert.Equal(Money.Of(10000m, Currency.USD), account.Balance);
        Assert.Equal(0, account.Version);
    }
}
