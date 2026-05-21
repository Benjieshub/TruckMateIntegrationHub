namespace TruckMate.Domain.Common;

public sealed class Result<T>
{
    public bool IsSuccess { get; private init; }
    public T? Value { get; private init; }
    public string? ErrorCode { get; private init; }
    public string? ErrorMessage { get; private init; }
    public Exception? Exception { get; private init; }

    private Result() { }

    public static Result<T> Success(T value) =>
        new() { IsSuccess = true, Value = value };

    public static Result<T> Failure(string errorCode, string errorMessage, Exception? exception = null) =>
        new() { IsSuccess = false, ErrorCode = errorCode, ErrorMessage = errorMessage, Exception = exception };

    public Result<TOut> Map<TOut>(Func<T, TOut> mapper) =>
        IsSuccess && Value is not null
            ? Result<TOut>.Success(mapper(Value))
            : Result<TOut>.Failure(ErrorCode!, ErrorMessage!, Exception);

    public override string ToString() =>
        IsSuccess ? $"[OK] {typeof(T).Name}" : $"[FAIL:{ErrorCode}] {ErrorMessage}";
}

public sealed class Result
{
    public bool IsSuccess { get; private init; }
    public string? ErrorCode { get; private init; }
    public string? ErrorMessage { get; private init; }
    public Exception? Exception { get; private init; }

    private Result() { }

    public static Result Success() => new() { IsSuccess = true };

    public static Result Failure(string errorCode, string errorMessage, Exception? exception = null) =>
        new() { IsSuccess = false, ErrorCode = errorCode, ErrorMessage = errorMessage, Exception = exception };

    public override string ToString() =>
        IsSuccess ? "[OK]" : $"[FAIL:{ErrorCode}] {ErrorMessage}";
}