using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MarkdownNotes.Api.Data;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MarkdownNotesDbContext>
{
    public MarkdownNotesDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<MarkdownNotesDbContext>();
        optionsBuilder.UseSqlite("Data Source=markdown_notes.db");
        return new MarkdownNotesDbContext(optionsBuilder.Options);
    }
}
