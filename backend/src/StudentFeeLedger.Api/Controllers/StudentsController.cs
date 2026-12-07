using Microsoft.AspNetCore.Mvc;
using StudentFeeLedger.Api.Contracts;
using StudentFeeLedger.Api.Services;

namespace StudentFeeLedger.Api.Controllers;

[ApiController]
public sealed class StudentsController : ControllerBase
{
    private readonly LedgerService _ledger;

    public StudentsController(LedgerService ledger)
    {
        _ledger = ledger;
    }

    [HttpPost("students")]
    [ProducesResponseType(typeof(StudentDetailsDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> AdmitStudent([FromBody] AdmitStudentRequest request, CancellationToken ct)
    {
        var student = await _ledger.AdmitStudentAsync(request, ct);
        return Created($"/students/{student.Id}", student);
    }

    [HttpGet("students")]
    [ProducesResponseType(typeof(List<StudentSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<StudentSummaryDto>>> GetStudents(
        [FromQuery] string? search,
        [FromQuery] string? q,
        CancellationToken ct)
    {
        string? term = !string.IsNullOrWhiteSpace(search) ? search : q;
        return Ok(await _ledger.GetStudentsAsync(term, ct));
    }

    [HttpGet("students/{studentId:guid}")]
    [ProducesResponseType(typeof(StudentDetailsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<StudentDetailsDto>> GetStudentDetails(Guid studentId, CancellationToken ct)
    {
        return Ok(await _ledger.GetStudentDetailsAsync(studentId, ct));
    }

    [HttpPost("students/{studentId:guid}/payments")]
    [ProducesResponseType(typeof(PaymentDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> TakePayment(
        Guid studentId,
        [FromBody] TakePaymentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken ct)
    {
        var payment = await _ledger.TakePaymentAsync(studentId, request, idempotencyKey, ct);
        return Created($"/payments/{payment.Id}", payment);
    }

    [HttpPost("payments/{paymentId:guid}/reversal")]
    [ProducesResponseType(typeof(PaymentDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PaymentDto>> ReversePayment(
        Guid paymentId,
        [FromBody] ReversePaymentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken ct)
    {
        var payment = await _ledger.ReversePaymentAsync(paymentId, request, idempotencyKey, ct);
        return Ok(payment);
    }
}
