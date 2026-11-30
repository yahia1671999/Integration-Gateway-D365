FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY IntegrationGateway.Api/ IntegrationGateway.Api/
RUN dotnet restore IntegrationGateway.Api/IntegrationGateway.Api.csproj
RUN dotnet publish IntegrationGateway.Api/IntegrationGateway.Api.csproj -c Release -o /publish --no-restore
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet","IntegrationGateway.Api.dll"]
