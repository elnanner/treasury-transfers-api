using CsCheck;
using Treasury.Domain;
using Xunit.Abstractions;
using static Treasury.UnitTests.Properties.MoneyGenerators;

namespace Treasury.UnitTests.Properties;

public class FundsTransferProperties(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Now = new(2026, 5, 28, 13, 0, 0, TimeSpan.Zero);
    private const string Fingerprint = "fingerprint";

    private static readonly Guid OperationId = Guid.Parse("a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10");

    private static readonly Gen<Scenario> Scenarios =
        Gen.Select(AnyCurrency, AnyCurrency).SelectMany((source, target) => Gen.Select(
            source == target ? Amount(source).Select(amount => (Amount: amount, Fx: 0m)) : Conversion(source, target),
            // Lo que le sobra o le falta a la cuenta origen respecto del monto: cero es el borde exacto.
            Gen.OneOf(Gen.Const(0L), Gen.Long[0, 1_000_000], Gen.Long[-200, -1]),
            Gen.Long[0, 1_000_000],
            Gen.Int[0, 9],
            Gen.Int[0, 9],
            (conversion, spare, targetUnits, sourceDice, targetDice) => new Scenario(
                source,
                target,
                conversion.Amount,
                source == target ? null : conversion.Fx,
                Math.Max(0m, conversion.Amount + spare * Unit(source)),
                targetUnits * Unit(target),
                SourceFrozen: sourceDice == 0,
                TargetFrozen: targetDice == 0)));

    [Fact]
    public void Transfer_conserves_money_and_balances_the_ledger()
    {
        var kinds = new Dictionary<string, int>();

        SeededCheck.Sample(Scenarios.Where(s => s.ExpectedError is null), scenario =>
        {
            Count(kinds, scenario.Fx is null ? "same currency" : "fx");
            var (source, target) = scenario.Accounts();
            var debited = Money.Of(scenario.Amount, scenario.Source);
            var credited = Money.Of(scenario.ExpectedCredit, scenario.Target);

            var result = FundsTransfer.Execute(source, target, debited, scenario.Fx, OperationId, Fingerprint, Now);

            Assert.True(result.IsSuccess);
            var transaction = result.Value;
            Assert.Equal(debited, transaction.AmountDebited);
            Assert.Equal(credited, transaction.AmountCredited);
            Assert.Equal(scenario.SourceBalance - debited.Amount, source.Balance.Amount);
            Assert.Equal(scenario.TargetBalance + credited.Amount, target.Balance.Amount);

            // Cada moneda suma cero, y cada saldo cambió exactamente lo que dicen sus asientos.
            Assert.All(
                transaction.Entries.GroupBy(e => e.Amount.Currency),
                currency => Assert.Equal(0m, currency.Sum(Signed)));
            Assert.Equal(source.Balance.Amount - scenario.SourceBalance, Net(transaction, source.Id));
            Assert.Equal(target.Balance.Amount - scenario.TargetBalance, Net(transaction, target.Id));

            // Fuera de las dos cuentas solo hay puentes, y solo cuando hay conversión.
            Assert.Equal(scenario.Fx is null ? 2 : 4, transaction.Entries.Count);
            if (scenario.Fx is not null)
            {
                Assert.Equal(debited.Amount, Net(transaction, Account.FxBridgeId(scenario.Source)));
                Assert.Equal(-credited.Amount, Net(transaction, Account.FxBridgeId(scenario.Target)));
            }
        });

        AssertAllAppeared(kinds, "same currency", "fx");
    }

    [Fact]
    public void Rejected_transfer_never_mutates()
    {
        var rejections = new Dictionary<string, int>();

        SeededCheck.Sample(Scenarios.Where(s => s.ExpectedError is not null), scenario =>
        {
            Count(rejections, scenario.ExpectedError!);
            var (source, target) = scenario.Accounts();

            var result = FundsTransfer.Execute(
                source, target, Money.Of(scenario.Amount, scenario.Source), scenario.Fx, OperationId, Fingerprint, Now);

            Assert.False(result.IsSuccess);
            Assert.Equal(scenario.ExpectedError, result.Error.Code);
            Assert.Equal(scenario.SourceBalance, source.Balance.Amount);
            Assert.Equal(scenario.TargetBalance, target.Balance.Amount);
            Assert.Equal(0, source.Version);
            Assert.Equal(0, target.Version);
        });

        AssertAllAppeared(rejections, "ACCOUNT_FROZEN", "AMOUNT_TOO_SMALL", "INSUFFICIENT_FUNDS", "INVALID_AMOUNT");
    }

    private static decimal Signed(LedgerEntry entry) =>
        entry.Direction == EntryDirection.Credit ? entry.Amount.Amount : -entry.Amount.Amount;

    private static decimal Net(LedgerTransaction transaction, string accountId) =>
        transaction.Entries.Where(e => e.AccountId == accountId).Sum(Signed);

    private static void Count(Dictionary<string, int> outcomes, string outcome) =>
        outcomes[outcome] = outcomes.GetValueOrDefault(outcome) + 1;

    private void AssertAllAppeared(Dictionary<string, int> outcomes, params string[] expected)
    {
        output.WriteLine(string.Join(", ", outcomes.OrderBy(o => o.Key).Select(o => $"{o.Key}: {o.Value}")));

        Assert.All(expected, outcome => Assert.True(
            outcomes.GetValueOrDefault(outcome) >= 50, $"Too few cases of {outcome}: {outcomes.GetValueOrDefault(outcome)}"));
    }

    private sealed record Scenario(
        Currency Source,
        Currency Target,
        decimal Amount,
        decimal? Fx,
        decimal SourceBalance,
        decimal TargetBalance,
        bool SourceFrozen,
        bool TargetFrozen)
    {
        public decimal ExpectedCredit => Fx is { } fx ? Expected(Amount, fx, Target).Credited : Amount;

        // El orden de los rechazos es el del spec: congelada, conversión y por último el saldo.
        public string? ExpectedError =>
            SourceFrozen || TargetFrozen ? "ACCOUNT_FROZEN"
            : Fx is { } fx && Expected(Amount, fx, Target).Error is { } error ? error
            : SourceBalance < Amount ? "INSUFFICIENT_FUNDS"
            : null;

        public (Account Source, Account Target) Accounts() =>
            (new Account("ACC-SOURCE", Money.Of(SourceBalance, Source), Status(SourceFrozen)),
             new Account("ACC-TARGET", Money.Of(TargetBalance, Target), Status(TargetFrozen)));

        private static AccountStatus Status(bool frozen) => frozen ? AccountStatus.Frozen : AccountStatus.Active;
    }
}
