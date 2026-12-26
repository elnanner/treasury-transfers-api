using DispatchR;
using Microsoft.AspNetCore.Mvc;
using Treasury.Api.Errors;
using Treasury.Application.Accounts;

namespace Treasury.Api.Controllers;

[ApiController]
[Route("accounts")]
public sealed class AccountsController(IMediator mediator) : ControllerBase
{
    [HttpGet("{id}")]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorBody>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetAccountQuery(id), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToActionResult();
    }
}
