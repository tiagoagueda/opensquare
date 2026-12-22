# The report relay (issue #834). Build from this folder:
#   docker build -t opensquare-report-relay Tools/report-relay
#
# Base images are pinned by digest, with the tag alongside, so a moved tag
# cannot change what is built (issues #523, #1005). Pinned on 12 December 2026.
# To update one, read the tag's index digest, for example with
#   docker buildx imagetools inspect mcr.microsoft.com/dotnet/sdk:10.0
# and rebuild; security fixes of the base images come only that way.
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS build
WORKDIR /src
COPY src/ReportRelay/ReportRelay.csproj src/ReportRelay/
RUN dotnet restore src/ReportRelay/ReportRelay.csproj
COPY src/ src/
RUN dotnet publish src/ReportRelay/ReportRelay.csproj -c Release -o /app --no-restore

# Chiseled: no shell, no package manager, runs as a non-root user.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:2721816bf06e13da5a162a9e3ee759ae475697f75730e25cca647976034896e0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_gcServer=0
EXPOSE 8080
ENTRYPOINT ["dotnet", "ReportRelay.dll"]
