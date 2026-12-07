namespace StudentFeeLedger.Api.Services;

public abstract class AppException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }

    protected AppException(int statusCode, string errorCode, string message) : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
    }
}

public sealed class BadRequestException : AppException
{
    public BadRequestException(string message) : base(400, "BAD_REQUEST", message) { }
}

public sealed class NotFoundException : AppException
{
    public NotFoundException(string message) : base(404, "NOT_FOUND", message) { }
}

public sealed class ConflictException : AppException
{
    public ConflictException(string message) : base(409, "CONFLICT", message) { }
}

public sealed class UnprocessableEntityException : AppException
{
    public UnprocessableEntityException(string message) : base(422, "UNPROCESSABLE_ENTITY", message) { }
}
