using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Exports.Common;

public sealed record ExportColumnDefinition(
    string Key,
    string Label,
    string DataType = "string", // "string" | "number" | "currency" | "date" | "boolean"
    bool IsDefault = true,
    string? RequiredSensitivePermission = null);

public sealed record ExportKpiItem(string Label, string Value);

public sealed record ExportChartSeriesData(
    string Title,
    string ChartType,
    IReadOnlyList<(string Label, decimal Value, decimal? SecondaryValue)> Points,
    string? PrimarySeriesLabel = null,
    string? SecondarySeriesLabel = null);

public sealed record ExportDatasetResult(
    string Title,
    string Subtitle,
    string DateRangeLabel,
    IReadOnlyList<ExportKpiItem> Kpis,
    IReadOnlyList<ExportChartSeriesData> Charts,
    IReadOnlyList<ExportColumnDefinition> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    int TotalMatchedRecords);

public sealed class ExportRequestParameters
{
    public string? Preset { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool Compare { get; set; } = true;
    public string? Search { get; set; }
    public string? SortBy { get; set; }
    public bool SortDescending { get; set; } = true;
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public string? SubTab { get; set; }
    public Dictionary<string, string?> Filters { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> SelectedColumns { get; set; } = [];
    public bool IncludeCharts { get; set; } = true;
}

public sealed record ExportExecutionContext(
    string UserId,
    string UserDisplayName,
    string ModuleKey,
    ExportFormat Format,
    ExportScope Scope,
    string Language,
    ExportRequestParameters Parameters,
    IReadOnlySet<string> EffectivePermissions,
    bool IsPlatformAdmin);

public interface IExportDatasetProvider
{
    string ModuleKey { get; }
    IReadOnlyList<string> RequiredPermissions { get; }
    bool SupportsCompleteReport { get; }
    bool SupportsCharts { get; }
    IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext context);
    Task<int> EstimateRecordCountAsync(ExportExecutionContext context, CancellationToken ct);
    Task<ExportDatasetResult> BuildDatasetAsync(
        ExportExecutionContext context,
        Action<int, int>? onProgress,
        CancellationToken ct);
}

public sealed record ExportFileDocument(
    string Title,
    string Subtitle,
    string DateRangeLabel,
    string GeneratedBy,
    DateTime GeneratedAtUtc,
    bool IsRtl,
    bool IncludeCharts,
    ExportScope Scope,
    IReadOnlyList<ExportKpiItem> Kpis,
    IReadOnlyList<ExportChartSeriesData> Charts,
    IReadOnlyList<ExportColumnDefinition> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows);

public interface IExportFileGenerator
{
    ExportFormat Format { get; }
    string ContentType { get; }
    string FileExtension { get; }
    Task<byte[]> GenerateAsync(ExportFileDocument document, CancellationToken ct);
}

public static class SpreadsheetSanitizer
{
    private static readonly char[] FormulaPrefixes = ['=', '+', '-', '@', '\t', '\r'];

    public static string SanitizeText(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return FormulaPrefixes.Contains(value[0]) ? "'" + value : value;
    }

    public static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "export" : cleaned;
    }
}
