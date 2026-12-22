FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY TruckYard/ .
RUN dotnet publish TruckYard.csproj -c Release -o /out

FROM build AS tests
RUN dotnet test tests/TruckYard.Tests/TruckYard.Tests.csproj -c Release

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
RUN mkdir -p data uploads && chown -R app:app data uploads
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "TruckYard.dll"]
