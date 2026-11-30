# API в Docker Compose. Контекст сборки — backend/.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props BannedSymbols.txt global.json ./
COPY src/DevPlan.Domain/DevPlan.Domain.csproj src/DevPlan.Domain/
COPY src/DevPlan.Infrastructure/DevPlan.Infrastructure.csproj src/DevPlan.Infrastructure/
COPY src/DevPlan.Api/DevPlan.Api.csproj src/DevPlan.Api/
RUN dotnet restore src/DevPlan.Api/DevPlan.Api.csproj
COPY src/ src/
RUN dotnet publish src/DevPlan.Api/DevPlan.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
ENV DataProtection__KeysPath=/keys
RUN mkdir /keys && chown $APP_UID /keys
VOLUME /keys
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "DevPlan.Api.dll"]
