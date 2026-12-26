using DispatchR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Treasury.Application.Abstractions;
using Treasury.Application.Accounts;
using Treasury.Domain;
using Treasury.Infrastructure.Bootstrap;
using Treasury.UnitTests.Fakes;

namespace Treasury.UnitTests.Application;

/// <summary>Usa el registro real (AddTreasury): si los behaviors dejaran de correr en silencio, estos tests fallan.</summary>
public sealed class GetAccountPipelineTests : IDisposable
{
    private readonly RecordingLoggerProvider _logs = new();
    private readonly ServiceProvider _provider;

    public GetAccountPipelineTests()
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(_logs));
        services.AddTreasury(new ConfigurationBuilder().Build());
        services.AddScoped<IAccountRepository>(_ =>
            new FakeAccountRepository(
                new Account("ACC-USD-1", Money.Of(10000m, Currency.USD)),
                new Account("ACC-FROZEN", Money.Of(9999m, Currency.USD), AccountStatus.Frozen)));
        services.AddScoped<IUnitOfWork>(_ => new FakeUnitOfWork([]));
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public void Dispose() => _provider.Dispose();

    [Fact]
    public async Task Existing_account_is_returned_and_logged_once()
    {
        var result = await SendAsync("ACC-USD-1");

        Assert.Equal(new AccountDto("ACC-USD-1", "USD", 10000.00m, "ACTIVE"), result.Value);
        var entry = Assert.Single(_logs.Entries, e => e.EventId.Id == 1000);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("GetAccountQuery", entry.Message, StringComparison.Ordinal);
        Assert.Contains("Completed", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_account_is_a_business_error_and_not_an_error_log()
    {
        var result = await SendAsync("NOPE");

        Assert.Equal("ACCOUNT_NOT_FOUND", result.Error.Code);
        var entry = Assert.Single(_logs.Entries, e => e.EventId.Id == 1000);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("ACCOUNT_NOT_FOUND", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetAccountQuery_returns_account_or_not_found()
    {
        Assert.Equal("ACTIVE", (await SendAsync("ACC-USD-1")).Value.Status);
        Assert.Equal(new AccountDto("ACC-FROZEN", "USD", 9999.00m, "FROZEN"), (await SendAsync("ACC-FROZEN")).Value);
        Assert.Equal("ACCOUNT_NOT_FOUND", (await SendAsync("NOPE")).Error.Code);
    }

    [Fact]
    public async Task Balance_is_never_logged()
    {
        await SendAsync("ACC-USD-1");

        Assert.DoesNotContain(_logs.Entries, e => e.Message.Contains("10000", StringComparison.Ordinal));
    }

    private async Task<Result<AccountDto>> SendAsync(string id)
    {
        using var scope = _provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new GetAccountQuery(id), CancellationToken.None);
    }
}
