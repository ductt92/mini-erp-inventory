# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY MiniErp.sln ./
COPY src/MiniErp.Domain/*.csproj src/MiniErp.Domain/
COPY src/MiniErp.Application/*.csproj src/MiniErp.Application/
COPY src/MiniErp.Infrastructure/*.csproj src/MiniErp.Infrastructure/
COPY src/MiniErp.Api/*.csproj src/MiniErp.Api/
RUN dotnet restore src/MiniErp.Api/MiniErp.Api.csproj
COPY src/ src/
RUN dotnet publish src/MiniErp.Api/MiniErp.Api.csproj -c Release -o /app --no-restore

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "MiniErp.Api.dll"]
