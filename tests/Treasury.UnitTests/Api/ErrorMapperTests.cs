using Treasury.Api.Errors;
using Treasury.Domain;

namespace Treasury.UnitTests.Api;

public sealed class ErrorMapperTests
{
    [Theory]
    [InlineData(ErrorKind.Validation, 400)]
    [InlineData(ErrorKind.NotFound, 404)]
    [InlineData(ErrorKind.Conflict, 409)]
    [InlineData(ErrorKind.Unprocessable, 422)]
    public void Each_kind_has_its_status_and_keeps_code_and_message(ErrorKind kind, int status)
    {
        var result = new Error("CODE", "message", kind).ToActionResult();

        var body = Assert.IsType<ErrorBody>(result.Value);
        Assert.Equal((status, "CODE", "message"), (result.StatusCode, body.Code, body.Message));
    }
}
