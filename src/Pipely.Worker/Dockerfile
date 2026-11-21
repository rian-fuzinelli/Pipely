# Build context: repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/ src/
RUN dotnet publish src/Pipely.Worker/Pipely.Worker.csproj -c Release -o /app

# ASP.NET runtime: the Worker shares Data Protection (credential vault) with the API.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# Interpreters for the Script node. Bash ships with the image; PowerShell is not installed (see README).
RUN apt-get update \
    && apt-get install -y --no-install-recommends python3 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
RUN mkdir -p /app/data /watch && chown -R app:app /app/data /watch
COPY --from=build /app .
USER app
ENTRYPOINT ["dotnet", "Pipely.Worker.dll"]
