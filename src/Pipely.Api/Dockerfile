# Build context: repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Pipely.Domain/Pipely.Domain.csproj src/Pipely.Domain/
COPY src/Pipely.Application/Pipely.Application.csproj src/Pipely.Application/
COPY src/Pipely.Infrastructure/Pipely.Infrastructure.csproj src/Pipely.Infrastructure/
COPY src/Pipely.Api/Pipely.Api.csproj src/Pipely.Api/
RUN dotnet restore src/Pipely.Api/Pipely.Api.csproj
COPY src/ src/
RUN dotnet publish src/Pipely.Api/Pipely.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN mkdir -p /app/data && chown -R app:app /app/data
COPY --from=build /app .
USER app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Pipely.Api.dll"]
