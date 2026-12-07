using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using StudentFeeLedger.Api.Contracts;
using StudentFeeLedger.Api.Domain;
using StudentFeeLedger.Api.Services;

namespace StudentFeeLedger.Api.Controllers;

[ApiController]
[Route("branches")]
public sealed class BranchesController : ControllerBase
{
    private readonly LedgerService _ledger;

    public BranchesController(LedgerService ledger)
    {
        _ledger = ledger;
    }

    [HttpPost]
    [ProducesResponseType(typeof(BranchDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateBranch([FromBody] CreateBranchRequest request, CancellationToken ct)
    {
        var branch = await _ledger.CreateBranchAsync(request, ct);
        return Created($"/branches/{branch.Id}", branch);
    }

    [HttpGet]
    [ProducesResponseType(typeof(List<BranchDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<BranchDto>>> GetBranches(CancellationToken ct)
    {
        return Ok(await _ledger.GetBranchesAsync(ct));
    }

    [HttpGet("{branchId:guid}/collections")]
    [ProducesResponseType(typeof(DailyCollectionReportDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DailyCollectionReportDto>> GetDailyCollections(
        Guid branchId,
        [FromQuery] string? date,
        CancellationToken ct)
    {
        DateOnly targetDate;
        if (string.IsNullOrWhiteSpace(date))
        {
            targetDate = LedgerMath.TodayInBangladesh();
        }
        else if (!DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out targetDate))
        {
            throw new BadRequestException("Invalid date format. Expected YYYY-MM-DD.");
        }

        return Ok(await _ledger.GetDailyCollectionReportAsync(branchId, targetDate, ct));
    }

    [HttpGet("{branchId:guid}/due-report")]
    [ProducesResponseType(typeof(BranchDueReportDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BranchDueReportDto>> GetDueReport(Guid branchId, CancellationToken ct)
    {
        return Ok(await _ledger.GetBranchDueReportAsync(branchId, ct));
    }
}
