# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore em camada separada: só refaz quando os .csproj mudam.
COPY Directory.Build.props .editorconfig ./
COPY src/Estoque.Domain/Estoque.Domain.csproj src/Estoque.Domain/
COPY src/Estoque.Application/Estoque.Application.csproj src/Estoque.Application/
COPY src/Estoque.Infrastructure/Estoque.Infrastructure.csproj src/Estoque.Infrastructure/
COPY src/Estoque.Api/Estoque.Api.csproj src/Estoque.Api/
RUN dotnet restore src/Estoque.Api/Estoque.Api.csproj

COPY src/ src/
RUN dotnet publish src/Estoque.Api/Estoque.Api.csproj -c Release -o /app --no-restore

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
# Usuário sem privilégios já existente na imagem oficial.
USER $APP_UID
ENTRYPOINT ["dotnet", "Estoque.Api.dll"]
