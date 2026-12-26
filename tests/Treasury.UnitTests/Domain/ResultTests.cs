using Treasury.Domain;

namespace Treasury.UnitTests.Domain;

public class ResultTests
{
    [Fact]
    public void Success_exposes_the_value_and_no_error()
    {
        Result<int> result = 42;

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
        Assert.Throws<InvalidOperationException>(() => result.Error);
    }

    [Fact]
    public void Failure_exposes_the_error_and_no_value()
    {
        Result<int> result = Errors.AccountNotFound("NOPE");

        Assert.False(result.IsSuccess);
        Assert.Equal("ACCOUNT_NOT_FOUND", result.Error.Code);
        Assert.Equal(ErrorKind.NotFound, result.Error.Kind);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Result_without_value_is_a_success_only_when_created_as_such()
    {
        Result failure = Errors.AccountNotFound("NOPE");

        Assert.True(Result.Success.IsSuccess);
        Assert.False(failure.IsSuccess);
        Assert.Equal("ACCOUNT_NOT_FOUND", failure.Error.Code);
        Assert.False(default(Result).IsSuccess);
    }

    [Fact]
    public void Default_result_is_not_a_success()
    {
        // default(Result<T>) no pasó por ninguna fábrica: no puede leerse como operación exitosa.
        Result<string> result = default;

        Assert.False(result.IsSuccess);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }
}
