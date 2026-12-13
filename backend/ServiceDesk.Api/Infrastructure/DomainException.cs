namespace ServiceDesk.Api.Infrastructure;

/// <summary>A business-rule violation. Mapped to an HTTP status with a user-facing (Hebrew) message.</summary>
public sealed class DomainException(string message, int status = StatusCodes.Status400BadRequest) : Exception(message)
{
    public int Status { get; } = status;
}
