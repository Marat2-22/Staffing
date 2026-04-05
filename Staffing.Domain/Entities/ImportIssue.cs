using Staffing.Domain.Enums;

namespace Staffing.Domain.Entities;

public sealed class ImportIssue
{
    public long Id { get; set; }

    public long ImportId { get; set; }
    public ReportImport Import { get; set; } = null!;

    public ImportIssueSeverity Severity { get; set; }

    // машинный код (parse_failed, excel_error, no_mapped_columns, ...)
    public string IssueCode { get; set; } = null!;

    // человекочитаемое сообщение
    public string Message { get; set; } = null!;

    // где случилось
    public string SheetName { get; set; } = null!;
    public int? Row { get; set; }
    public int? Col { get; set; }

    // контекст
    public string? HeaderPath { get; set; }
    public string? HeaderPathNormalized { get; set; }
    public string? MetricKey { get; set; }
    public string? RawValue { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
