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
}
