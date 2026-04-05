using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Staffing.Domain.Enums;
using Staffing.Infrastructure.Persistence;

namespace Staffing.Api.Controllers;

[ApiController]
[Route("api/imports")]
public sealed class ImportsController : ControllerBase
{
    private readonly StaffingDbContext _db;

    public ImportsController(StaffingDbContext db)
    {
        _db = db;
    }

    // GET /api/imports?take=100
    // GET /api/imports?positionId=1&take=100
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] long? positionId,
        [FromQuery] int take = 100,
        CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 500);

        var query = _db.ReportImports
            .AsNoTracking()
            .AsQueryable();

        if (positionId.HasValue)
            query = query.Where(x => x.PositionId == positionId.Value);

        var items = await query
            .OrderByDescending(x => x.ReportDate)
            .ThenByDescending(x => x.UploadedAt)
            .Select(x => new
            {
                x.Id,
                x.PositionId,
                PositionName = x.Position.Name,
                ReportDate = x.ReportDate.ToString("yyyy-MM-dd"),
                x.TemplateVersion,
                Status = x.Status.ToString(),
                x.SourceFileName,
                x.SourceFileHash,
                x.UploadedAt,
                MetricsCount = _db.StaffingMetrics.Count(m => m.ImportId == x.Id),
                UnmappedCount = _db.UnmappedColumns.Count(u => u.ImportId == x.Id),
                WarningsCount = _db.ImportIssues.Count(i => i.ImportId == x.Id && i.Severity == ImportIssueSeverity.Warning),
                ErrorsCount = _db.ImportIssues.Count(i => i.ImportId == x.Id && i.Severity == ImportIssueSeverity.Error)
            })
            .Take(take)
            .ToListAsync(ct);

        return Ok(new
        {
            total = items.Count,
            items
        });
    }

    // GET /api/imports/15
    [HttpGet("{importId:long}")]
    public async Task<IActionResult> GetById(long importId, CancellationToken ct = default)
    {
        var item = await _db.ReportImports
            .AsNoTracking()
            .Where(x => x.Id == importId)
            .Select(x => new
            {
                x.Id,
                x.PositionId,
                PositionName = x.Position.Name,
                ReportDate = x.ReportDate.ToString("yyyy-MM-dd"),
                x.TemplateVersion,
                Status = x.Status.ToString(),
                x.SourceFileName,
                x.SourceFileHash,
                x.UploadedAt,
                x.UploadedBy,
                x.DqWarningsCount,
                x.DqErrorsCount,
                MetricsCount = _db.StaffingMetrics.Count(m => m.ImportId == x.Id),
                UnmappedCount = _db.UnmappedColumns.Count(u => u.ImportId == x.Id),
                WarningsCount = _db.ImportIssues.Count(i => i.ImportId == x.Id && i.Severity == ImportIssueSeverity.Warning),
                ErrorsCount = _db.ImportIssues.Count(i => i.ImportId == x.Id && i.Severity == ImportIssueSeverity.Error)
            })
            .FirstOrDefaultAsync(ct);

        if (item is null)
            return NotFound(new { message = $"Import id={importId} not found" });

        return Ok(item);
    }
}