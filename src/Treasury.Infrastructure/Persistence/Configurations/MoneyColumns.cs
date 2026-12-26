using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence.Configurations;

/// <summary>Un solo formato para el dinero en todas las tablas: el monto en numeric y la moneda por su código.</summary>
internal static class MoneyColumns
{
    public static PropertyBuilder<decimal> IsMoneyAmount(this PropertyBuilder<decimal> property, string columnName) =>
        property.HasColumnName(columnName).HasColumnType("numeric(19,4)");

    public static PropertyBuilder<Currency> IsCurrencyCode(this PropertyBuilder<Currency> property, string columnName) =>
        property.HasColumnName(columnName)
            .HasMaxLength(3)
            .HasConversion(currency => currency.Code, code => Currency.FromCode(code));
}
