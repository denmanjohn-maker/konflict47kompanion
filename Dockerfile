FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /source

# Restore first, so code changes reuse the cached packages.
COPY Directory.Build.props ./
COPY src/Kompanion.Api/Kompanion.Api.csproj src/Kompanion.Api/
COPY src/Kompanion.Client/Kompanion.Client.csproj src/Kompanion.Client/
COPY src/Kompanion.Core/Kompanion.Core.csproj src/Kompanion.Core/
COPY src/Kompanion.Data/Kompanion.Data.csproj src/Kompanion.Data/
RUN dotnet restore src/Kompanion.Api/Kompanion.Api.csproj

COPY src/ src/
RUN dotnet publish src/Kompanion.Api/Kompanion.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app ./
USER $APP_UID
# Listens on 8080 unless PORT is set.
EXPOSE 8080
ENTRYPOINT ["dotnet", "Kompanion.Api.dll"]
