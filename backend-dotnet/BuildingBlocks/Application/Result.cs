namespace TailorFit.BuildingBlocks.Application;

/// <summary>Kinds of failure a use case can report; the API layer maps each to an HTTP status.</summary>
public enum ErrorKind
{
    Validation,
    Unauthorized,

    /// <summary>The caller is known but not allowed to do this, for example a blacklisted account (HTTP 403).</summary>
    Forbidden,
    NotFound,
    Conflict,
    Unavailable,
    UpstreamFailure,

    /// <summary>The caller is doing something too often, for example location pings faster than every 10 seconds (HTTP 429).</summary>
    TooManyRequests,

    /// <summary>The caller must do something first, such as give consent (HTTP 428).</summary>
    PreconditionRequired,

    /// <summary>The caller has used up what their plan includes, such as this month's free scans (HTTP 402).</summary>
    PaymentRequired
}

/// <summary>
/// A use-case failure. <see cref="Message"/> is safe to show to the caller; null means no body. <see cref="RetryAfter"/>
/// is how long to wait before trying again, when that is known.
/// </summary>
public sealed record Error(ErrorKind Kind, string? Message = null, TimeSpan? RetryAfter = null)
{
    public static Error Validation(string? message = null) => new(ErrorKind.Validation, message);
    public static Error Unauthorized(string? message = null) => new(ErrorKind.Unauthorized, message);
    public static Error Forbidden(string? message = null) => new(ErrorKind.Forbidden, message);
    public static Error NotFound(string? message = null) => new(ErrorKind.NotFound, message);
    public static Error Conflict(string? message = null) => new(ErrorKind.Conflict, message);
    public static Error Unavailable(string? message = null) => new(ErrorKind.Unavailable, message);
    public static Error UpstreamFailure(string? message = null) => new(ErrorKind.UpstreamFailure, message);
    public static Error TooManyRequests(string? message = null, TimeSpan? retryAfter = null) =>
        new(ErrorKind.TooManyRequests, message, retryAfter);
    public static Error PreconditionRequired(string? message = null) => new(ErrorKind.PreconditionRequired, message);
    public static Error PaymentRequired(string? message = null) => new(ErrorKind.PaymentRequired, message);
}

/// <summary>Outcome of a use case: a value or an <see cref="Error"/>.</summary>
public sealed class Result<T>
{
    private Result(T? value, Error? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }
    public Error? Error { get; }
    public bool IsSuccess => Error is null;

    public static Result<T> Success(T value) => new(value, null);
    public static Result<T> Failure(Error error) => new(default, error);

    public static implicit operator Result<T>(T value) => Success(value);
    public static implicit operator Result<T>(Error error) => Failure(error);
}
