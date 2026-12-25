// Mediator messages and the validation step, for a project that uses a mediator (Code structure, "Add only when").
// Plain Command, Query and Handler classes are already CQRS and need none of this.
// Copy into Abstractions/Messaging/ (interfaces) and Behaviors/ (ValidationBehavior).
// Package: MediatR (13+ needs a license key; the Community license is free under USD 5M revenue).
// Register:
//   services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
//   services.AddMediatR(o => { o.RegisterServicesFromAssembly(assembly); o.AddOpenBehavior(typeof(ValidationBehavior<,>)); });
//   ValidatorOptions.Global.PropertyNameResolver = (_, member, _) => member is null ? null : JsonNamingPolicy.CamelCase.ConvertName(member.Name);
//   (System.Text.Json; error keys then match the JSON field names, so clients map them onto form fields)
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Project.Api.Domain.Common;

namespace Project.Api.Abstractions.Messaging;

public interface ICommand : IRequest<Result>;
public interface ICommand<TResponse> : IRequest<Result<TResponse>>;
public interface IQuery<TResponse> : IRequest<Result<TResponse>>;

public interface ICommandHandler<in TCommand> : IRequestHandler<TCommand, Result>
    where TCommand : ICommand;
public interface ICommandHandler<in TCommand, TResponse> : IRequestHandler<TCommand, Result<TResponse>>
    where TCommand : ICommand<TResponse>;
public interface IQueryHandler<in TQuery, TResponse> : IRequestHandler<TQuery, Result<TResponse>>
    where TQuery : IQuery<TResponse>;

// Runs the message's validators one at a time (they may share the scoped DbContext). Failures return as a
// validation Result, which ToHttpResult turns into 400 with errors per field; the handler never runs.
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : Result, IValidationResult<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var failures = new List<ValidationFailure>();
        foreach (var validator in validators)
            failures.AddRange((await validator.ValidateAsync(request, cancellationToken)).Errors);

        if (failures.Count == 0)
            return await next(cancellationToken);

        return TResponse.ValidationFailure(failures
            .GroupBy(failure => failure.PropertyName)
            .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorMessage).Distinct().ToArray()));
    }
}
