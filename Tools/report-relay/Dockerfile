# The report relay (issue #834). Build from this folder:
#   docker build -t opensquare-report-relay Tools/report-relay
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ReportRelay/ReportRelay.csproj src/ReportRelay/
RUN dotnet restore src/ReportRelay/ReportRelay.csproj
COPY src/ src/
RUN dotnet publish src/ReportRelay/ReportRelay.csproj -c Release -o /app --no-restore

# Chiseled: no shell, no package manager, runs as a non-root user.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_gcServer=0
EXPOSE 8080
ENTRYPOINT ["dotnet", "ReportRelay.dll"]
