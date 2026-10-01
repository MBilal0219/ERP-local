using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EAS.PropertyERP.Infrastructure.Persistence.Rls;

/// <summary>Runs the embedded Rls/*.sql scripts from EF migrations, one batch per "GO".</summary>
public static partial class RlsScripts
{
    public static void Apply(MigrationBuilder migrationBuilder, string fileName)
    {
        foreach (var batch in Batches(fileName))
            migrationBuilder.Sql(batch);
    }

    public static IEnumerable<string> Batches(string fileName)
    {
        var assembly = typeof(RlsScripts).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith("." + fileName, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        return GoSeparator().Split(reader.ReadToEnd())
            .Select(b => b.Trim())
            .Where(b => b.Length > 0)
            .ToList();
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoSeparator();
}
