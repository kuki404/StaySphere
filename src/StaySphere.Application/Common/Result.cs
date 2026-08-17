namespace StaySphere.Application.Common;

/// <summary>How a Result failed, so endpoints can translate it into the right HTTP status without re-parsing the error string.</summary>
public enum ResultErrorType
{
    Validation,
    NotFound,
    Conflict,
    Forbidden
}

/// <summary>
/// Expected-failure carrier for application services — exceptions are reserved for the
/// unexpected. ShopSphere's typed-error-kind shape (ResultErrorType), not BookIt's bare string,
/// because an endpoint needs to know 404 vs 409 vs 400 without string-matching the message.
/// </summary>
public class Result
{
    public bool Succeeded { get; }
    public string? Error { get; }
    public ResultErrorType ErrorType { get; }

    protected Result(bool succeeded, string? error, ResultErrorType errorType)
    {
        Succeeded = succeeded;
        Error = error;
        ErrorType = errorType;
    }

    public static Result Success() => new(true, null, default);

    public static Result Failure(string error, ResultErrorType errorType = ResultErrorType.Validation) =>
        new(false, error, errorType);
}

public sealed class Result<T> : Result
{
    public T? Value { get; }

    private Result(bool succeeded, T? value, string? error, ResultErrorType errorType)
        : base(succeeded, error, errorType)
    {
        Value = value;
    }

    public static Result<T> Success(T value) => new(true, value, null, default);

    public static new Result<T> Failure(string error, ResultErrorType errorType = ResultErrorType.Validation) =>
        new(false, default, error, errorType);
}
