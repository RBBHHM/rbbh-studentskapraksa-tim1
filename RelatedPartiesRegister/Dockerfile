# Build from the repository root: docker build -f RelatedPartiesRegister/Dockerfile .
FROM artifacts.rbi.tech/mcr.microsoft.com-docker-proxy/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
FROM artifacts.rbi.tech/mcr.microsoft.com-docker-proxy/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /source
COPY RelatedPartiesRegister/nuget.config ./nuget.config
COPY RelatedPartiesRegister/ RelatedPartiesRegister/
RUN dotnet restore "RelatedPartiesRegister/RelatedPartiesRegister.csproj" --configfile nuget.config
RUN dotnet publish "RelatedPartiesRegister/RelatedPartiesRegister.csproj" -c $BUILD_CONFIGURATION -o /app/publish --no-restore /p:UseAppHost=false
FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "DATA_CORE.dll"]
