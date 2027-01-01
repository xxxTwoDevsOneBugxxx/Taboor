using System.Globalization;
using System.Text;
using Taboor_Application.Features.Exports.Common;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Services.Exports;

public sealed class CsvExportFileGenerator : IExportFileGenerator
{
    public ExportFormat Format => ExportFormat.Csv;
    public string ContentType => "text/csv; charset=utf-8";
    public string FileExtension => "csv";

    public Task<byte[]> GenerateAsync(ExportFileDocument document, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        // UTF-8 BOM ensures Excel opens Arabic CSVs cleanly without mojibake
        using var writer = new StreamWriter(ms, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), bufferSize: 16384, leaveOpen: true);

        writer.WriteLine(string.Join(",", document.Columns.Select(c => EscapeCsv(SpreadsheetSanitizer.SanitizeText(c.Label)))));

        foreach (var row in document.Rows)
        {
            ct.ThrowIfCancellationRequested();
            var cells = document.Columns.Select(col =>
            {
                row.TryGetValue(col.Key, out var raw);
                var text = FormatValue(raw);
                return EscapeCsv(SpreadsheetSanitizer.SanitizeText(text));
            });
            writer.WriteLine(string.Join(",", cells));
        }

        writer.Flush();
        return Task.FromResult(ms.ToArray());
    }

    private static string FormatValue(object? val) => val switch
    {
        null => string.Empty,
        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal dec => dec.ToString("0.##", CultureInfo.InvariantCulture),
        double dbl => dbl.ToString("0.##", CultureInfo.InvariantCulture),
        IFormattable fmt => fmt.ToString(null, CultureInfo.InvariantCulture),
        _ => val.ToString() ?? string.Empty
    };

    private static string EscapeCsv(string field)
    {
        if (field.Contains(',') || field.Contains('"') || field.Contains('\n') || field.Contains('\r'))
        {
            return $"\"{field.Replace("\"", "\"\"")}\"";
        }
        return field;
    }
}
