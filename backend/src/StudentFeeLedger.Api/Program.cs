using System.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using StackExchange.Redis;
using StudentFeeLedger.Api.Contracts;
using StudentFeeLedger.Api.Data;
using StudentFeeLedger.Api.Middleware;
using StudentFeeLedger.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Ensure backend defaults to http://localhost:8080 when ASPNETCORE_URLS is not set
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls("http://localhost:8080");
}

string pgConnectionString = ResolvePostgresConnectionString(builder.Configuration);
string redisConnectionString = ResolveRedisConnectionString(builder.Configuration);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(pgConnectionString));

builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
{
    var options = ConfigurationOptions.Parse(redisConnectionString, ignoreUnknown: true);
    options.AbortOnConnectFail = false;
    options.ConnectRetry = 3;
    return ConnectionMultiplexer.Connect(options);
});

builder.Services.AddScoped<ICacheService, RedisCacheService>();
builder.Services.AddScoped<LedgerService>();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        var originsEnv = Environment.GetEnvironmentVariable("CORS_ALLOWED_ORIGINS");
        if (!string.IsNullOrWhiteSpace(originsEnv))
        {
            var origins = originsEnv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
        }
        else
        {
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
        }
    });
});

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid input." : e.ErrorMessage)
                .ToList();

            string message = errors.Count > 0 ? string.Join(" ", errors) : "Validation failed.";
            return new BadRequestObjectResult(new ApiErrorResponse("VALIDATION_ERROR", message, 400));
        };
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

await InitializeDatabaseAsync(app.Services, app.Logger);

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();

app.Run();

static string ResolvePostgresConnectionString(IConfiguration config)
{
    string? raw = Environment.GetEnvironmentVariable("POSTGRES_CONNECTION_STRING")
        ?? Environment.GetEnvironmentVariable("DATABASE_URL")
        ?? config.GetConnectionString("DefaultConnection")
        ?? "Host=localhost;Port=5432;Database=student_fee_ledger;Username=postgres;Password=postgres";

    if (raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
        raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        var uri = new Uri(raw);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty
        };
        return builder.ConnectionString;
    }

    return raw;
}

static string ResolveRedisConnectionString(IConfiguration config)
{
    string? raw = Environment.GetEnvironmentVariable("REDIS_CONNECTION_STRING")
        ?? Environment.GetEnvironmentVariable("REDIS_URL")
        ?? config.GetConnectionString("Redis")
        ?? "localhost:6379";

    if (raw.StartsWith("redis://", StringComparison.OrdinalIgnoreCase))
    {
        var uri = new Uri(raw);
        string hostPort = $"{uri.Host}:{(uri.Port > 0 ? uri.Port : 6379)}";
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var parts = uri.UserInfo.Split(':', 2);
            string password = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : Uri.UnescapeDataString(parts[0]);
            return $"{hostPort},password={password}";
        }
        return hostPort;
    }

    return raw;
}

static async Task InitializeDatabaseAsync(IServiceProvider services, ILogger logger)
{
    using var scope = services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    const int maxRetries = 10;
    for (int attempt = 1; attempt <= maxRetries; attempt++)
    {
        try
        {
            if (db.Database.IsRelational())
            {
                var conn = db.Database.GetDbConnection();
                if (conn.State != ConnectionState.Open)
                {
                    await conn.OpenAsync();
                }

                // Serialize schema creation across multiple backend instances starting concurrently
                await using (var lockCmd = conn.CreateCommand())
                {
                    lockCmd.CommandText = "SELECT pg_advisory_lock(88442211);";
                    await lockCmd.ExecuteNonQueryAsync();
                }

                try
                {
                    await db.Database.EnsureCreatedAsync();
                }
                finally
                {
                    await using var unlockCmd = conn.CreateCommand();
                    unlockCmd.CommandText = "SELECT pg_advisory_unlock(88442211);";
                    await unlockCmd.ExecuteNonQueryAsync();
                }
            }
            else
            {
                await db.Database.EnsureCreatedAsync();
            }

            logger.LogInformation("Database schema initialized successfully.");
            return;
        }
        catch (Exception ex) when (attempt < maxRetries)
        {
            logger.LogWarning(ex, "Database initialization attempt {Attempt}/{Max} failed. Retrying in 2s...", attempt, maxRetries);
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}

public partial class Program { }
