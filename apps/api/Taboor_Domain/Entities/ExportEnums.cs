namespace Taboor_Domain.Entities;

public enum ExportFormat
{
    Csv = 1,
    Excel = 2,
    Pdf = 3,
    Word = 4
}

public enum ExportScope
{
    CompleteReport = 1,
    FilteredTable = 2,
    CurrentPage = 3
}
