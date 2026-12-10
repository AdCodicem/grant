using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using Grant.SharedKernel.Serialization;

namespace Grant.SharedKernel.Messaging;

/// <summary>
/// The integration events the host knows, by their stable name, and how they are written to and
/// read from an outbox. Each module registers the events of its <c>Contracts</c> project.
/// </summary>
public sealed class IntegrationEventTypes
{
    private readonly ConcurrentDictionary<string, Type> _byName = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Type, string> _byType = new();

    /// <summary>
    /// How an event is serialized: the web defaults, enums by their wire names, value objects by
    /// their own converters.
    /// </summary>
    public static JsonSerializerOptions SerializerOptions { get; } = CreateSerializerOptions();

    /// <summary>Registers every concrete integration event of <paramref name="assembly"/>.</summary>
    /// <exception cref="InvalidOperationException">An event has no name, or two events share one.</exception>
    public void AddFrom(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        foreach (var type in assembly.GetTypes().Where(type => type is { IsAbstract: false, IsClass: true } && type.IsAssignableTo(typeof(IntegrationEvent))))
        {
            Add(type);
        }
    }

    /// <summary>Registers <paramref name="type"/>, a concrete integration event.</summary>
    /// <exception cref="InvalidOperationException">It has no name, or another event has its name.</exception>
    public void Add(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var name = type.GetCustomAttribute<IntegrationEventAttribute>()?.Name
            ?? throw new InvalidOperationException($"The integration event {type.FullName} has no [IntegrationEvent] name.");
        var registered = _byName.GetOrAdd(name, type);
        if (registered != type)
        {
            throw new InvalidOperationException($"The integration events {registered.FullName} and {type.FullName} share the name {name}.");
        }

        _byType[type] = name;
    }

    /// <summary>The stable name of <paramref name="type"/>.</summary>
    /// <exception cref="InvalidOperationException">The event was not registered.</exception>
    public string NameOf(Type type)
        => _byType.TryGetValue(type, out var name)
            ? name
            : throw new InvalidOperationException($"The integration event {type.FullName} is not registered: its module adds the events of its Contracts project.");

    /// <summary>The event named <paramref name="name"/>, read from <paramref name="payload"/>.</summary>
    /// <exception cref="InvalidOperationException">No event has that name, or the payload is empty.</exception>
    public IntegrationEvent Deserialize(string name, string payload)
    {
        if (!_byName.TryGetValue(name, out var type))
        {
            throw new InvalidOperationException($"No integration event is named {name}.");
        }

        return (IntegrationEvent?)JsonSerializer.Deserialize(payload, type, SerializerOptions)
            ?? throw new InvalidOperationException($"The payload of an event {name} is empty.");
    }

    /// <summary>The JSON form of <paramref name="integrationEvent"/>, by its runtime type.</summary>
    public static string Serialize(IntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), SerializerOptions);
    }

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        };
        options.Converters.Add(WireNames.Converter());
        options.MakeReadOnly();
        return options;
    }
}
