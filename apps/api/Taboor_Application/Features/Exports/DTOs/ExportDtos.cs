using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Exports.DTOs;

public sealed record ExportColumnDto(
    string Key,
    string Label,
    string DataType,
    bool IsDefault);

public sealed record ExportMetadataDto(
    string ModuleKey,
    bool SupportsCompleteReport,
    bool SupportsCharts,
    IReadOnlyList<ExportFormat> SupportedFormats,
    IReadOnlyList<ExportScope> SupportedScopes,
    IReadOnlyList<ExportColumnDto> Columns);

public sealed record ExportDownloadResult(
    byte[] Content,
    string ContentType,
    string FileName);
