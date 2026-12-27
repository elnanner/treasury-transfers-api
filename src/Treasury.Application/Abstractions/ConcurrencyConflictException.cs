namespace Treasury.Application.Abstractions;

/// <summary>La base no pudo completar la transacción por otras que tocaban las mismas filas. No quedó nada guardado.</summary>
/// <param name="canRetry">
/// Si conviene repetirla ya. Es <c>false</c> cuando se agotó la espera por un bloqueo: ese pedido ya esperó lo suyo.
/// </param>
public sealed class ConcurrencyConflictException(bool canRetry, Exception? innerException = null)
    : Exception("The transaction was rolled back because of concurrent transactions.", innerException)
{
    public bool CanRetry { get; } = canRetry;
}
