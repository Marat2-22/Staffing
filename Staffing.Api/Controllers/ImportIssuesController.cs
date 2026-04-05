using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Staffing.Domain.Enums;
using Staffing.Infrastructure.Persistence;

namespace Staffing.Api.Controllers;

[ApiController]
[Route("api/imports/{importId:long}/issues")]
public class ImportIssuesController : ControllerBase
{
    private readonly StaffingDbContext _db;
    public ImportIssuesController(StaffingDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> Get(long importId, [FromQuery] string? severity, CancellationToken ct)
    {

        IQueryable<Staffing.Domain.Entities.ImportIssue> q = _db.ImportIssues.AsNoTracking()
            .Where(x => x.ImportId == importId);

        if (!string.IsNullOrWhiteSpace(severity))
        {
            if (Enum.TryParse<ImportIssueSeverity>(severity, true, out var s))
                q = q.Where(x => x.Severity == s);
            else
                return BadRequest(new { message = "severity must be Warning or Error" });
        }

        var rows = await q
            .OrderByDescending(x => x.Severity)
            .ThenBy(x => x.SheetName)
            .ThenBy(x => x.Row)
            .ThenBy(x => x.Col)
            .Select(x => new
            {
                x.Severity,
                x.IssueCode,
                x.Message,
                x.SheetName,
                x.Row,
                x.Col,
                x.HeaderPath,
                x.MetricKey,
                x.RawValue,
                x.CreatedAt
            })
            .ToListAsync(ct);

        return Ok(new { importId, total = rows.Count, rows });
    }
}
