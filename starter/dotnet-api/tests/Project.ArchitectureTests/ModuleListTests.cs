using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NetArchTest.Rules;
using Project.Common.Database;

namespace Project.ArchitectureTests;

public sealed partial class ArchitectureTests
{
    private const string AskTheOwner = "The owner approves .klynt/modules.md, so ask before you change it.";

    [Fact]
    public void Modules_are_the_ones_in_the_list()
    {
        string[] inCode = ModuleNames().Select(ShortName).ToArray();
        string[] inList = ModuleList().Keys.ToArray();
        Compare(
            [
                .. inCode.Except(inList).Select(module => $"{module} only in the code"),
                .. inList.Except(inCode).Select(module => $"{module} only in the list"),
            ],
            "is a difference between the modules and .klynt/modules.md. Klynt's Add-KlyntModule.ps1 creates a listed "
            + $"module. {AskTheOwner}");
    }

    [Fact]
    public void Tables_are_the_ones_the_list_gives_their_module() =>
        Compare(Contexts().SelectMany(db => OwnTables(db)
            .Except(ListOf(db.GetType()).Owns)
            .Select(table => $"{ModuleOf(db.GetType())}: {table}")),
            "is a table that .klynt/modules.md does not give this module. Data with its own rules, such as stock "
            + $"beside orders, is a module of its own. {AskTheOwner}");

    [Fact]
    public void Events_and_later_work_are_the_ones_in_the_list() =>
        Compare(
            [
                .. ModuleTypes().Where(type => DerivesFrom(type, "IntegrationEvent"))
                    .Where(type => !ListOf(type).Tells.Contains(ShortEventName(type)))
                    .Select(type => $"{ModuleOf(type)} tells {ShortEventName(type)}"),
                .. Listeners().Where(pair => !ListOf(pair.Handler).ListensTo.Contains(ShortEventName(pair.Event)))
                    .Select(pair => $"{ModuleOf(pair.Handler)} listens to {ShortEventName(pair.Event)}"),
                .. ModuleTypes().Where(type => type.GetInterface("IHostedService") is not null)
                    .Where(type => !ListOf(type).WorksLater)
                    .Select(type => $"{ModuleOf(type)} works later in {type.Name}"),
            ],
            $"is not in this module's row of .klynt/modules.md. {AskTheOwner}");

    [Fact]
    public void Every_event_is_raised_published_and_handled()
    {
        string code = string.Concat(Code().Select(Read));
        Type[] events = ModuleTypes().Where(type => DerivesFrom(type, "DomainEvent", "IntegrationEvent")).ToArray();
        Compare(
            [
                .. events.Where(type => !Regex.IsMatch(code, $@"\bnew {type.Name}\(|\b{type.Name} \w+ = new\("))
                    .Select(type => $"{type.Name} without a sender"),
                .. events.Where(type => DerivesFrom(type, "IntegrationEvent"))
                    .Where(type => Listeners().All(pair => pair.Event != type))
                    .Select(type => $"{type.Name} without a listener"),
            ],
            "is an event that does nothing. An entity raises a domain event in the method that changes it, its handler "
            + "publishes the integration event, and another module handles that.");
    }

    [Fact]
    public void Events_are_named_and_kept_where_others_look() =>
        Compare(
            [
                .. ModuleTypes().Where(type => DerivesFrom(type, "DomainEvent") && !IsGoodDomainEvent(type))
                    .Select(type => type.Name),
                .. ModuleTypes().Where(type => DerivesFrom(type, "IntegrationEvent"))
                    .Where(type => !IsContract(type) || !Regex.IsMatch(type.Name, "IntegrationEvent$"))
                    .Select(type => type.Name),
                .. HandlersOf("IDomainEventHandler`1", "IIntegrationEventHandler`1")
                    .Where(pair => pair.Handler.Name != $"{pair.Event.Name}Handler")
                    .Select(pair => pair.Handler.Name),
            ],
            "is not where others look for it. A domain event: Domain/{Area}/{Name}DomainEvent.cs with "
            + "[EventName(\"{schema}.{name-in-kebab-case}\")]. "
            + "An integration event: Contracts/{Name}IntegrationEvent.cs. "
            + "A handler: the event's name followed by Handler.");

    [Fact]
    public void Only_a_domain_event_handler_publishes() =>
        Check(Types.InAssembly(App)
            .That().DoNotHaveNameEndingWith("DomainEventHandler")
            .ShouldNot().HaveDependencyOnAny(
                Shared.GetTypes().Where(type => type.Name == "IEventBus").Select(type => type.FullName).ToArray()),
            "publishes an event before its change is stored, so the event is lost when the save fails. "
            + "Raise a domain event in the entity; its handler publishes.");

    [Fact]
    public void Every_module_is_set_up()
    {
        string program = Read($"src/{Root}/Program.cs");
        string[] modules = ModuleNames().Select(ShortName).ToArray();
        Compare(
            [
                .. modules.Where(module => !program.Contains($".Add{module}Module(", StringComparison.Ordinal)
                    || !program.Contains($".Map{module}Endpoints(", StringComparison.Ordinal))
                    .Select(module => $"{module} without its lines in Program.cs"),
                .. modules.Where(module =>
                    Contexts().Count(db => db is ModuleDbContext && ModuleOf(db.GetType()) == module) != 1)
                    .Select(module => $"{module} without one database context"),
                .. Contexts()
                    .Where(db => OwnTables(db).Any() || db.Database.GetMigrations().Any())
                    .Where(db => db.Database.HasPendingModelChanges())
                    .Select(db => $"{db.GetType().Name} without a migration for its last change"),
            ],
            "is not set up. Klynt's Add-KlyntModule.ps1 creates a module. A migration: dotnet ef migrations add <Name> "
            + $"--project src/{Root} --context <Context> --output-dir Modules/<Module>/Database/Migrations.");
    }

    [Fact]
    public void Every_module_with_a_use_case_has_its_own_tests() =>
        Compare(ModuleNames().Select(ShortName)
            .Where(module => Code().Any(file => Regex.IsMatch(file, $"/Modules/{module}/Features/")))
            .Where(module => !Files("*.cs").Any(file =>
                Regex.IsMatch(file, $"^tests/[^/]+IntegrationTests/{module}/")
                && Regex.IsMatch(Read(file), @"\[(Fact|Theory)\b"))),
            "has use cases and no tests of its own. Its routes and events are tested in "
            + "tests/{Project}.IntegrationTests/{Module}/, not in the folder of another module.");

    private sealed record ListedModule(string[] Owns, string[] Tells, string[] ListensTo, bool WorksLater);

    private static Dictionary<string, ListedModule> ModuleList() =>
        Read(".klynt/modules.md").Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith('|'))
            .Skip(2)
            .Select(line => line.Trim('|').Split('|', StringSplitOptions.TrimEntries))
            .Where(cells => cells.Length == 6)
            .ToDictionary(cells => cells[0], cells =>
                new ListedModule(Names(cells[1]), Names(cells[3]), Names(cells[4]), Names(cells[5]).Length > 0));

    private static string[] Names(string cell) =>
        cell.Split(',').Select(name => name.Trim(' ', '`')).Where(name => name is not ("" or "-")).ToArray();

    private static ListedModule ListOf(Type type) =>
        ModuleList().GetValueOrDefault(ModuleOf(type)!) ?? new ListedModule([], [], [], false);

    private static IEnumerable<string> OwnTables(DbContext db) =>
        db.Model.GetEntityTypes().Select(entity => entity.GetTableName()).OfType<string>()
            .Where(table => table is not ("outbox_messages" or "inbox_messages")).Distinct();

    private static IEnumerable<Type> ModuleTypes() => App.GetTypes().Where(type => ModuleOf(type) is not null);

    private static bool DerivesFrom(Type type, params string[] names) =>
        type.BaseType is { } parent && (names.Contains(parent.Name) || DerivesFrom(parent, names));

    private static IEnumerable<(Type Handler, Type Event)> Listeners() => HandlersOf("IIntegrationEventHandler`1");

    private static IEnumerable<(Type Handler, Type Event)> HandlersOf(params string[] interfaces) =>
        ModuleTypes().SelectMany(type => type.GetInterfaces()
            .Where(found => interfaces.Contains(found.Name))
            .Select(found => (type, found.GetGenericArguments()[0])));

    private static bool IsGoodDomainEvent(Type type) =>
        type.Name.EndsWith("DomainEvent", StringComparison.Ordinal)
        && type.Namespace!.Contains($".{ModuleOf(type)}.Domain", StringComparison.Ordinal)
        && type.GetCustomAttributesData()
            .Any(attribute => attribute.AttributeType.Name == "EventNameAttribute"
                && (string?)attribute.ConstructorArguments[0].Value
                    == $"{Schema(ModuleOf(type)!)}.{Schema(ShortEventName(type)).Replace('_', '-')}");

    private static string ShortEventName(Type type) => Regex.Replace(type.Name, "(Domain|Integration)Event$", "");

    private static string ShortName(string module) => module[(Modules.Length + 1)..];
}
