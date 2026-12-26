# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS restore
WORKDIR /repo
# Solo los archivos que definen dependencias: mientras no cambien, Docker reutiliza el restore.
COPY Directory.Build.props Directory.Packages.props ./
COPY src/Treasury.Api/*.csproj src/Treasury.Api/
COPY src/Treasury.Application/*.csproj src/Treasury.Application/
COPY src/Treasury.Domain/*.csproj src/Treasury.Domain/
COPY src/Treasury.Infrastructure/*.csproj src/Treasury.Infrastructure/
COPY src/Treasury.Infrastructure.Bootstrap/*.csproj src/Treasury.Infrastructure.Bootstrap/
RUN dotnet restore src/Treasury.Api

FROM restore AS publish
COPY .editorconfig ./
COPY src/ src/
RUN dotnet publish src/Treasury.Api -c Release -o /app --no-restore

# Tests que no necesitan base ni .NET instalado: docker build --target test .
FROM restore AS test
COPY tests/Treasury.UnitTests/*.csproj tests/Treasury.UnitTests/
COPY tests/Treasury.ArchitectureTests/*.csproj tests/Treasury.ArchitectureTests/
RUN dotnet restore tests/Treasury.UnitTests && dotnet restore tests/Treasury.ArchitectureTests
COPY .editorconfig ./
COPY src/ src/
COPY tests/ tests/
RUN dotnet test tests/Treasury.UnitTests --no-restore && dotnet test tests/Treasury.ArchitectureTests --no-restore

# La última etapa es la que construye docker compose.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=publish /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=3 \
  CMD ["dotnet", "Treasury.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "Treasury.Api.dll"]
