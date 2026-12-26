using DispatchR;
using Microsoft.AspNetCore.Mvc;
using Treasury.Api.Errors;
using Treasury.Application.Accounts;

namespace Treasury.Api.Controllers;

[ApiController]
[Produces("application/json")]
[Route("accounts")]
public sealed class AccountsController(IMediator mediator) : ControllerBase
{
    [HttpGet("{id}")]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status404NotFound, Description = "ACCOUNT_NOT_FOUND")]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status500InternalServerError, Description = "INTERNAL_ERROR")]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetAccountQuery(id), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToActionResult();
    }
}
