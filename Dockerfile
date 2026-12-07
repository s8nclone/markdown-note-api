# Stage 1: Build & Publish
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy solution/project metadata first for optimal layer caching
COPY Directory.Build.props ./
COPY src/MarkdownNotes.Api/MarkdownNotes.Api.csproj src/MarkdownNotes.Api/
RUN dotnet restore src/MarkdownNotes.Api/MarkdownNotes.Api.csproj

# Copy API source and publish
COPY src/MarkdownNotes.Api/ src/MarkdownNotes.Api/
WORKDIR /src/src/MarkdownNotes.Api
RUN dotnet publish MarkdownNotes.Api.csproj -c Release -o /app/publish --no-restore

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Create writable data directory for SQLite (works with Render persistent disk or local fallback)
RUN mkdir -p /var/data && chown -R app:app /var/data /app

COPY --from=build --chown=app:app /app/publish ./

USER app

ENV ASPNETCORE_ENVIRONMENT=Production
ENV PORT=10000
EXPOSE 10000

ENTRYPOINT ["dotnet", "MarkdownNotes.Api.dll"]
