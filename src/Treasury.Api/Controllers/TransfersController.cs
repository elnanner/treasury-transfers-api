using DispatchR;
using Microsoft.AspNetCore.Mvc;
using Treasury.Api.Errors;
using Treasury.Application.Transfers;

namespace Treasury.Api.Controllers;

[ApiController]
[Route("transfers")]
public sealed class TransfersController(IMediator mediator) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<TransferResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create(TransferRequest request, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(request.ToCommand(), cancellationToken);

        // 201 sin Location: todavía no hay un endpoint para consultar una transferencia.
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, TransferResponse.From(result.Value.Transaction))
            : result.Error.ToActionResult();
    }
}
