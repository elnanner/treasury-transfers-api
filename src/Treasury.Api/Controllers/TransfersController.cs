using DispatchR;
using Microsoft.AspNetCore.Mvc;
using Treasury.Api.Errors;
using Treasury.Application.Transfers;

namespace Treasury.Api.Controllers;

[ApiController]
[Produces("application/json")]
[Route("transfers")]
public sealed class TransfersController(IMediator mediator) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<TransferResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status400BadRequest, Description =
        "INVALID_REQUEST, INVALID_OPERATION_ID, INVALID_ACCOUNT_ID, SAME_ACCOUNT, INVALID_CURRENCY, INVALID_AMOUNT, FX_REQUIRED, FX_NOT_ALLOWED, INVALID_FX")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status404NotFound, Description = "ACCOUNT_NOT_FOUND")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status413PayloadTooLarge, Description = "PAYLOAD_TOO_LARGE")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status415UnsupportedMediaType, Description = "UNSUPPORTED_MEDIA_TYPE")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status422UnprocessableEntity, Description =
        "ACCOUNT_FROZEN, CURRENCY_MISMATCH, AMOUNT_TOO_SMALL, INSUFFICIENT_FUNDS")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status500InternalServerError, Description = "INTERNAL_ERROR")]
    public async Task<IActionResult> Create(TransferRequest request, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(request.ToCommand(), cancellationToken);

        // 201 sin Location: todavía no hay un endpoint para consultar una transferencia.
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, TransferResponse.From(result.Value.Transaction))
            : result.Error.ToActionResult();
    }
}
