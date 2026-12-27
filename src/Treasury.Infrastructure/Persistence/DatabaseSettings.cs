namespace Treasury.Infrastructure.Persistence;

/// <param name="MaxPoolSize">
/// Conexiones que abre como máximo cada instancia de la API. Sumadas, tienen que entrar en el <c>max_connections</c> de PostgreSQL.
/// </param>
/// <param name="LockTimeout">Cuánto espera un comando por cada bloqueo. No rige para las migraciones.</param>
public sealed record DatabaseSettings(int MaxPoolSize, TimeSpan LockTimeout);
