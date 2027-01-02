using System.Reflection;
using Project.Common.Database;
using Project.Common.Domain;
using Project.Common.Outbox;

namespace Project.Common.EventBus;

public sealed class EventRegistry
{
    private readonly Dictionary<string, (Type Event, Type Handler)> domainEvents;
    private readonly ILookup<Type, (Type Handler, Type Context)> integrationEventHandlers;

    public EventRegistry(Assembly modules)
    {
        Type[] types = modules.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false }).ToArray();
        Contexts = types.Where(type => type.IsSubclassOf(typeof(EventDbContext))).ToArray();
        domainEvents = types.Where(type => type.IsSubclassOf(typeof(DomainEvent)))
            .ToDictionary(NameOf, type => (type, OnlyHandlerOf(type, types)));
        integrationEventHandlers = types
            .SelectMany(type => EventsHandledBy(type, typeof(IIntegrationEventHandler<>))
                .Select(handled => (Event: handled, Handler: type)))
            .ToLookup(pair => pair.Event, pair => (pair.Handler, ContextOf(pair.Handler)));
    }

    public IReadOnlyList<Type> Contexts { get; }

    public IReadOnlyCollection<string> Names => domainEvents.Keys;

    public (Type Event, Type Handler) Find(string name) => domainEvents[name];

    public IEnumerable<(Type Handler, Type Context)> HandlersOf(Type integrationEvent) =>
        integrationEventHandlers[integrationEvent];

    public static string NameOf(Type domainEvent) =>
        domainEvent.GetCustomAttribute<EventNameAttribute>()?.Name
        ?? throw new InvalidOperationException(
            $"{domainEvent.Name} needs [EventName(\"...\")]: the name it is stored under.");

    private Type OnlyHandlerOf(Type domainEvent, Type[] types)
    {
        Type[] handlers = types
            .Where(type => EventsHandledBy(type, typeof(IDomainEventHandler<>)).Contains(domainEvent)).ToArray();
        return handlers.Length == 1 && ContextOf(handlers[0]) is not null
            ? handlers[0]
            : throw new InvalidOperationException($"{domainEvent.Name} needs one handler and has {handlers.Length}.");
    }

    private static IEnumerable<Type> EventsHandledBy(Type type, Type handlerInterface) =>
        type.GetInterfaces()
            .Where(found => found.IsGenericType && found.GetGenericTypeDefinition() == handlerInterface)
            .Select(found => found.GetGenericArguments()[0]);

    private Type ContextOf(Type handler) =>
        Contexts.SingleOrDefault(context => handler.FullName!.StartsWith(ModuleOf(context), StringComparison.Ordinal))
        ?? throw new InvalidOperationException(
            $"The module of {handler.Name} handles an event without an EventDbContext.");

    private static string ModuleOf(Type context) =>
        context.Namespace![..(context.Namespace!.LastIndexOf('.') + 1)];
}
