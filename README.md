# Markdown Notes API (.NET 10)

An authenticated Markdown note-taking REST API built with **.NET 10**, **ASP.NET Core Controllers**, **EF Core + SQLite**, **ASP.NET Core Identity**, **JWT Bearer + rotating refresh tokens**, **Markdig**, and **Ganss.Xss (`HtmlSanitizer`)**.

## Local Development

1. Configure a 256-bit+ JWT signing key in .NET User Secrets:
   ```powershell
   dotnet user-secrets init --project src/MarkdownNotes.Api/MarkdownNotes.Api.csproj
   dotnet user-secrets set "Jwt:SigningKey" "<at-least-32-character-secret-key>" --project src/MarkdownNotes.Api/MarkdownNotes.Api.csproj
   ```
2. Restore the local `dotnet-ef` tool and apply migrations (manual in Development):
   ```powershell
   dotnet tool restore
   dotnet tool run dotnet-ef database update --project src/MarkdownNotes.Api/MarkdownNotes.Api.csproj
   ```
3. Run the API and open `/swagger`:
   ```powershell
   dotnet run --project src/MarkdownNotes.Api/MarkdownNotes.Api.csproj
   ```
4. Run unit and integration tests:
   ```powershell
   dotnet test MarkdownNotes.sln
   ```

## Deploying to Render

This repository includes a multi-stage [Dockerfile](Dockerfile) and Render Blueprint ([render.yaml](render.yaml)).

### Deploy via Render Blueprint
1. Push this repository to GitHub/GitLab.
2. In the [Render Dashboard](https://dashboard.render.com/), choose **New + → Blueprint** and connect the repository.
3. Render reads `render.yaml`, builds the `.NET 10` Docker image, auto-generates `Jwt__SigningKey`, and checks `/health`.
4. Pending EF Core migrations are applied automatically on startup when `ASPNETCORE_ENVIRONMENT=Production`.

### Important Render Configuration Notes
- **Port Binding**: `Program.cs` reads Render's `PORT` environment variable and binds Kestrel to `http://0.0.0.0:$PORT`.
- **Reverse Proxy / HTTPS**: Forwarded headers (`X-Forwarded-For`, `X-Forwarded-Proto`) are enabled for Render's TLS-terminating edge proxy.
- **SQLite Persistence**:
  - On Render's **Free** plan, the filesystem is ephemeral (`Data Source=/tmp/markdown_notes.db` in `render.yaml`).
  - On a **Starter** (or higher) plan, uncomment the `disk` block in `render.yaml` and set `ConnectionStrings__DefaultConnection=Data Source=/var/data/markdown_notes.db` for persistent storage across deploys/restarts.
- **Swagger UI in Production**: Enabled by default (`Swagger__Enabled=true`). Set `Swagger__Enabled=false` in Render's Environment tab if you want to disable `/swagger` in Production.
