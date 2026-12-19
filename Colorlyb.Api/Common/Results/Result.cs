namespace Colorlyb.Api.Common.Results;

public enum ErrorType { Validation, NotFound, Conflict, Unauthorized, Unavailable, Unexpected }

public readonly record struct Error(string Code, string Message, ErrorType Type)
{
    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);
    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);
    public static Error Unavailable(string code, string message) => new(code, message, ErrorType.Unavailable);
    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);
}

/// <summary>What a handler returns for outcomes the caller should expect; bugs and outages still throw.</summary>
public sealed class Result<T>
{
    private Result(bool isSuccess, T? value, Error? error) => (IsSuccess, Value, Error) = (isSuccess, value, error);

    public bool IsSuccess { get; }
    public T? Value { get; }
    public Error? Error { get; }

    public static Result<T> Success(T value) => new(true, value, null);
    public static Result<T> Failure(Error error) => new(false, default, error);
}
