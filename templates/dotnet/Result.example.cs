// One result type for expected failures; unexpected faults stay exceptions. Copy into Domain/Common/ of a project
// that has none; a project with its own result type keeps it. Errors come from one catalog per entity, next to it.
//   internal static class OrderErrors
//   {
//       public static Error NotFound(Guid id) => new("Orders.NotFound", $"Order {id} was not found.", ErrorType.NotFound);
//       public static readonly Error AlreadyCancelled = new("Orders.AlreadyCancelled", "The order is already cancelled.", ErrorType.Conflict);
//   }
namespace Project.Api.Domain.Common;

public enum ErrorType { Failure, Validation, Unauthorized, Forbidden, NotFound, Conflict, TooManyRequests }

public sealed record Error(
    string Code,
    string Message,
    ErrorType Type,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null);

// Lets a pipeline step build a validation failure of the exact result type a handler returns.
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
    public static Result ValidationFailure(IReadOnlyDictionary<string, string[]> errors) => new(Invalid(errors));

    protected static Error Invalid(IReadOnlyDictionary<string, string[]> errors) =>
        new("Validation.Failed", "One or more validation errors occurred.", ErrorType.Validation, errors);
}

public sealed class Result<T> : Result, IValidationResult<Result<T>>
{
    private Result(T? value, Error? error) : base(error) => Value = value;

    public T? Value { get; }

    public static Result<T> Success(T value) => new(value, null);
    public static implicit operator Result<T>(T value) => new(value, null);
    public static implicit operator Result<T>(Error error) => new(default, error);
    public static new Result<T> ValidationFailure(IReadOnlyDictionary<string, string[]> errors) => new(default, Invalid(errors));
}
