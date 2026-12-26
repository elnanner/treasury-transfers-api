using Microsoft.AspNetCore.Mvc;
using Treasury.Domain;

namespace Treasury.Api.Errors;

/// <summary>Único lugar que traduce un error de negocio a HTTP.</summary>
internal static class ErrorMapper
{
    public static ObjectResult ToActionResult(this Error error) =>
        new(ErrorBody.ForCurrentRequest(error.Code, error.Message)) { StatusCode = ToStatusCode(error.Kind) };

    private static int ToStatusCode(ErrorKind kind) => kind switch
    {
        ErrorKind.Validation => StatusCodes.Status400BadRequest,
        ErrorKind.NotFound => StatusCodes.Status404NotFound,
        ErrorKind.Conflict => StatusCodes.Status409Conflict,
        ErrorKind.Unprocessable => StatusCodes.Status422UnprocessableEntity,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Error kind without an HTTP status."),
    };
}
