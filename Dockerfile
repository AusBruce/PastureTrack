# The read-only demonstration in one container: the built application served by the API from one
# origin. See docs/engineering/release.md.
#
#   docker build --build-arg VERSION=0.7.0 --build-arg COMMIT=$(git rev-parse HEAD) -t pasturetrack .
#   docker run --rm -p 8080:8080 -v pasturetrack-data:/data pasturetrack

FROM node:24-bookworm-slim AS web
WORKDIR /source
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci --engine-strict --no-audit --no-fund
COPY frontend/ ./
ENV NG_CLI_ANALYTICS=false
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /source
# The repository rules, so that generated code is analysed here as it is everywhere else.
COPY backend/.editorconfig ./
COPY backend/global.json backend/Directory.Build.props ./
COPY backend/src/ src/
RUN dotnet restore src/PastureTrack.Api --locked-mode
ARG VERSION=0.0.0
ARG COMMIT=unknown
RUN dotnet publish src/PastureTrack.Api -c Release --no-restore -o /app \
    -p:Version="$VERSION" -p:SourceRevisionId="$COMMIT" \
    && rm /app/appsettings.Development.json \
    && mkdir /data

FROM mcr.microsoft.com/dotnet/aspnet:10.0
LABEL org.opencontainers.image.source="https://github.com/AusBruce/PastureTrack" \
      org.opencontainers.image.description="PastureTrack read-only demonstration with simulated livestock data"
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /source/dist/pasturetrack/browser ./wwwroot
COPY --from=api --chown=$APP_UID:$APP_UID /data /data

# A demonstration by default. Nothing here makes it writable: that is never possible outside
# Development (ADR 0008). The database is disposable: simulated readings older than a day are
# removed, and the reading limit is only a backstop (ADR 0009).
ENV Database__Path=/data/pasturetrack.db \
    Database__InitialiseDemo=true \
    Simulator__AutoStart=true \
    Simulator__IntervalSeconds=120 \
    Simulator__MaxStoredReadings=1000000 \
    Telemetry__RetentionHours=24
USER $APP_UID
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["dotnet", "PastureTrack.Api.dll"]
