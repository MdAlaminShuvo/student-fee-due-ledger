using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using StudentFeeLedger.Api.Data;
using StudentFeeLedger.Api.Services;

namespace StudentFeeLedger.Api.Controllers;

[ApiController]
[Route("health")]
public sealed class HealthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConnectionMultiplexer? _redis;

    public HealthController(AppDbContext db, IConnectionMultiplexer? redis = null)
    {
        _db = db;
        _redis = redis;
    }

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        bool dbOk = false;
        try
        {
            dbOk = await _db.Database.CanConnectAsync(ct);
        }
        catch
        {
            dbOk = false;
        }

        bool redisOk = _redis is { IsConnected: true };

        var status = new
        {
            status = dbOk ? "ok" : "degraded",
            database = dbOk ? "connected" : "disconnected",
            redis = redisOk ? "connected" : "disconnected",
            timestampUtc = DateTimeOffset.UtcNow
        };

        return dbOk ? Ok(status) : StatusCode(StatusCodes.Status503ServiceUnavailable, status);
    }
}
