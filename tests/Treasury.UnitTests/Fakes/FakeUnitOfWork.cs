using Treasury.Application.Abstractions;

namespace Treasury.UnitTests.Fakes;

/// <summary>Anota cada paso de la transacción. <c>onSave</c> y <c>onCommit</c> permiten simular una falla en ese punto.</summary>
internal sealed class FakeUnitOfWork(List<string> steps, Action? onSave = null, Action? onCommit = null) : IUnitOfWork
{
    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        steps.Add("begin");
        return Task.FromResult<IUnitOfWorkTransaction>(new Transaction(steps, onCommit));
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        steps.Add("save");
        onSave?.Invoke();
        return Task.CompletedTask;
    }

    public void ClearTracking() => steps.Add("clear");

    private sealed class Transaction(List<string> steps, Action? onCommit) : IUnitOfWorkTransaction
    {
        private bool _committed;

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            onCommit?.Invoke();
            _committed = true;
            steps.Add("commit");
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            if (!_committed)
            {
                steps.Add("rollback");
            }

            return ValueTask.CompletedTask;
        }
    }
}
