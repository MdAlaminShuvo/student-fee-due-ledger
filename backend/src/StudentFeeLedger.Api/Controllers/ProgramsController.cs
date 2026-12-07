using Microsoft.AspNetCore.Mvc;
using StudentFeeLedger.Api.Contracts;
using StudentFeeLedger.Api.Services;

namespace StudentFeeLedger.Api.Controllers;

[ApiController]
public sealed class ProgramsController : ControllerBase
{
    private readonly LedgerService _ledger;

    public ProgramsController(LedgerService ledger)
    {
        _ledger = ledger;
    }

    [HttpPost("programs")]
    [ProducesResponseType(typeof(ProgramDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateProgram([FromBody] CreateProgramRequest request, CancellationToken ct)
    {
        var program = await _ledger.CreateProgramAsync(request, ct);
        return Created($"/programs/{program.Id}", program);
    }

    [HttpGet("programs")]
    [ProducesResponseType(typeof(List<ProgramDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<ProgramDto>>> GetPrograms(CancellationToken ct)
    {
        return Ok(await _ledger.GetProgramsAsync(ct));
    }

    [HttpPatch("courses/{courseId:guid}")]
    [ProducesResponseType(typeof(CourseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CourseDto>> UpdateCourseFee(
        Guid courseId,
        [FromBody] UpdateCourseFeeRequest request,
        CancellationToken ct)
    {
        return Ok(await _ledger.UpdateCourseFeeAsync(courseId, request, ct));
    }
}
