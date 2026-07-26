FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY NuGet.Config Directory.Build.props ./
COPY server/Wcf.Core/Wcf.Core.csproj server/Wcf.Core/
COPY server/Wcf.Infrastructure/Wcf.Infrastructure.csproj server/Wcf.Infrastructure/
COPY server/Wcf.Api/Wcf.Api.csproj server/Wcf.Api/
RUN dotnet restore server/Wcf.Api/Wcf.Api.csproj --configfile NuGet.Config
COPY server/ server/
RUN dotnet publish server/Wcf.Api/Wcf.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
RUN mkdir -p /data/uploads && chown -R app:app /data
USER app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "Wcf.Api.dll"]

