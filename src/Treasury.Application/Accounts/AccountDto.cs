namespace Treasury.Application.Accounts;

public sealed record AccountDto(string Id, string Currency, decimal Balance, string Status);
