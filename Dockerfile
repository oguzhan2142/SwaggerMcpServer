# syntax=docker/dockerfile:1

# ---------- Build stage ----------
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy project file(s) and restore as distinct layers
COPY ./SwaggerMcpServer.csproj ./
RUN dotnet restore ./SwaggerMcpServer.csproj

# Copy the rest of the source and publish (framework-dependent)
COPY . .
RUN dotnet publish ./SwaggerMcpServer.csproj -c Release -o /app/publish /p:UseAppHost=false

# ---------- Runtime stage ----------
FROM mcr.microsoft.com/dotnet/runtime:9.0 AS final
WORKDIR /app

# Optional: reduce diagnostics overhead in containers
ENV DOTNET_EnableDiagnostics=0 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
    OPENAPI_URL=

# Copy published output
COPY --from=build /app/publish .

# The MCP server runs over stdio by default; pass any args via `docker run ... -- <args>`
ENTRYPOINT ["dotnet", "SwaggerMcpServer.dll"]
