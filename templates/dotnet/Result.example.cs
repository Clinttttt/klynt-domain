namespace Project.Api.Common.Domain;

public enum ErrorType { Failure, Validation, Unauthorized, Forbidden, NotFound, Conflict }

public sealed record Error(
    string Code,
    string Message,
    ErrorType Type,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null)
{
    public static Error Validation(IReadOnlyDictionary<string, string[]> errors) =>
        new("Validation.Failed", "One or more validation errors occurred.", ErrorType.Validation, errors);
}

public interface IValidationResult<TSelf> where TSelf : Result
{
    static abstract TSelf ValidationFailure(IReadOnlyDictionary<string, string[]> errors);
}

public class Result : IValidationResult<Result>
{
    protected Result(Error? error) => Error = error;

    public Error? Error { get; }
    public bool IsSuccess => Error is null;

    public static Result Success() => new(null);
    public static implicit operator Result(Error error) => new(error);
    public static Result ValidationFailure(IReadOnlyDictionary<string, string[]> errors) =>
        new(Error.Validation(errors));
}

public sealed class Result<T> : Result, IValidationResult<Result<T>>
{
    private Result(T? value, Error? error) : base(error) => Value = value;

    public T? Value { get; }

    public static Result<T> Success(T value) => new(value, null);
    public static implicit operator Result<T>(T value) => new(value, null);
    public static implicit operator Result<T>(Error error) => new(default, error);
    public static new Result<T> ValidationFailure(IReadOnlyDictionary<string, string[]> errors) =>
        new(default, Error.Validation(errors));
}
