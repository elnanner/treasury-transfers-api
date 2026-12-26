namespace Treasury.Application.Abstractions;

/// <summary>La transacción de la base. La manejan los behaviors del pipeline; un handler no la necesita.</summary>
public interface IUnitOfWork
{
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    /// <summary>Envía a la base los cambios de las entidades en seguimiento, dentro de la transacción abierta.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Olvida las entidades leídas, para que un reintento parta del estado actual de la base.</summary>
    void ClearTracking();
}

/// <summary>Descartarla sin confirmar deshace todo.</summary>
public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}
