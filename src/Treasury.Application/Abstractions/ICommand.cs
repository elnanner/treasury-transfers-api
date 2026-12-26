using Treasury.Domain;

namespace Treasury.Application.Abstractions;

/// <summary>
/// Marca los casos de uso que cambian estado. El <see cref="OperationId"/> lo elige el cliente y permite seguir la
/// operación en logs y trazas.
/// </summary>
public interface ICommand
{
    Guid OperationId { get; }

    /// <summary>Revisa la forma del pedido, sin consultar la base. La llama <c>ValidationBehavior</c> antes de abrir la transacción.</summary>
    Result Validate();
}
