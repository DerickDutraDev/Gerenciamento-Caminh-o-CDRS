FROM node:24-bookworm-slim AS ui-manifest
WORKDIR /src/frontend
COPY frontend/package*.json ./

FROM ui-manifest AS audit-ui
RUN npm audit --audit-level=high && touch /ui-checked

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS audit-dotnet
WORKDIR /src
COPY TruckYard/ ./
RUN dotnet restore tests/TruckYard.Tests/TruckYard.Tests.csproj -p:NuGetAudit=true -p:NuGetAuditMode=all \
    '-p:WarningsAsErrors=NU1900%3BNU1903%3BNU1904%3BNU1905' && touch /dotnet-checked

FROM scratch AS dependency-audit
COPY --from=audit-ui /ui-checked /
COPY --from=audit-dotnet /dotnet-checked /

FROM ui-manifest AS frontend
RUN npm ci --no-fund --no-audit
COPY frontend/ .
RUN npm run build

FROM frontend AS frontend-tests
RUN npm run format:check && npm test

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY TruckYard/ .
RUN dotnet publish TruckYard.csproj -c Release -o /out

FROM build AS analysis
RUN dotnet build TruckYard.csproj -c Release --no-restore -t:Rebuild \
    -p:AnalysisLevel=10.0-recommended -warnaserror

FROM build AS tests
RUN dotnet test tests/TruckYard.Tests/TruckYard.Tests.csproj -c Release \
    --collect:"XPlat Code Coverage" --results-directory /results \
    -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Exclude="[TruckYard]TruckYard.Migrations.*"

FROM tests AS report
RUN dotnet tool install dotnet-reportgenerator-globaltool --version 5.6.4 --tool-path /tools
RUN /tools/reportgenerator "-reports:/results/**/coverage.cobertura.xml" \
    "-targetdir:/coverage" "-reporttypes:Html;MarkdownSummary;Cobertura"

FROM scratch AS coverage
COPY --from=report /coverage/ /

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
COPY --from=frontend /src/TruckYard/Pages/ui ./Pages/ui
RUN mkdir -p data uploads backups && chown -R app:app data uploads backups
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "TruckYard.dll"]
