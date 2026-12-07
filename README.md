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
