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
    internal const string ReplayedHeader = "Idempotent-Replayed";

    [HttpPost]
    [ProducesResponseType<TransferResponse>(StatusCodes.Status200OK, Description =
        "The operationId was already recorded with the same data. Returns the original transfer; no money moves.")]
    [ProducesResponseType<TransferResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status400BadRequest, Description =
        "INVALID_REQUEST, INVALID_OPERATION_ID, INVALID_ACCOUNT_ID, SAME_ACCOUNT, INVALID_CURRENCY, INVALID_AMOUNT, FX_REQUIRED, FX_NOT_ALLOWED, INVALID_FX")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status404NotFound, Description = "ACCOUNT_NOT_FOUND")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status409Conflict, Description =
        "IDEMPOTENCY_KEY_REUSED: the operationId belongs to a different transfer. Do not retry; fix the request. "
        + "CONCURRENCY_CONFLICT: the accounts were busy and this attempt moved no money. Retry with the same operationId.")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status413PayloadTooLarge, Description = "PAYLOAD_TOO_LARGE")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status415UnsupportedMediaType, Description = "UNSUPPORTED_MEDIA_TYPE")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status422UnprocessableEntity, Description =
        "ACCOUNT_FROZEN, CURRENCY_MISMATCH, AMOUNT_TOO_SMALL, INSUFFICIENT_FUNDS")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status500InternalServerError, Description = "INTERNAL_ERROR")]
    public async Task<IActionResult> Create(TransferRequest request, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(request.ToCommand(), cancellationToken);

        if (!result.IsSuccess)
        {
            return result.Error.ToActionResult();
        }

        var response = TransferResponse.From(result.Value.Transaction);
        if (result.Value.IsReplay)
        {
            Response.Headers[ReplayedHeader] = "true";
            return Ok(response);
        }

        // 201 sin Location: todavía no hay un endpoint para consultar una transferencia.
        return StatusCode(StatusCodes.Status201Created, response);
    }
}
