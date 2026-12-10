using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

namespace Grant.IntegrationTests.Messaging;

/// <summary>A thing a test module changes, raising <see cref="ThingRenamed"/>.</summary>
public sealed class Thing : IPublishesEvents
{
    private readonly PendingEvents _events = new();

    private Thing()
    {
        Name = string.Empty;
    }

    public Thing(Guid id, string name)
    {
        Id = id;
        Name = name;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public void Rename(string name, DateTimeOffset at)
    {
        Name = name;
        _events.Raise(new ThingRenamed(Id, name) { Id = Guid.CreateVersion7(at), Actor = UserId.Create("alice"), OccurredAt = at });
    }

    public IReadOnlyList<IntegrationEvent> DequeueEvents() => _events.Dequeue();
}

[IntegrationEvent("tests.thing.renamed")]
public sealed record ThingRenamed(Guid ThingId, string Name) : IntegrationEvent;

/// <summary>A module's context, with its outbox.</summary>
public sealed class ThingsDbContext(DbContextOptions<ThingsDbContext> options) : DbContext(options)
{
    public const string Schema = "things";

    public DbSet<Thing> Things => Set<Thing>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<Thing>().ToTable("things");
        modelBuilder.AddOutbox();
    }
}

/// <summary>Records what it hears; fails as many times as asked first.</summary>
public sealed class RecordingSubscriber<TEvent> : IIntegrationEventSubscriber<TEvent>
    where TEvent : IntegrationEvent
{
    private readonly List<TEvent> _heard = [];

    public int FailuresLeft { get; set; }

    public IReadOnlyList<TEvent> Heard
    {
        get
        {
            lock (_heard)
            {
                return [.. _heard];
            }
        }
    }

    public ValueTask HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken)
    {
        lock (_heard)
        {
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("The subscriber is down.");
            }

            _heard.Add(integrationEvent);
        }

        return ValueTask.CompletedTask;
    }

    public void Reset()
    {
        lock (_heard)
        {
            _heard.Clear();
            FailuresLeft = 0;
        }
    }
}

/// <summary>
/// A test module's outbox against a real PostgreSQL in a container, with a typed subscriber and
/// one that hears every event, and a fixed clock.
/// </summary>
public sealed class OutboxDatabase : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;

    public bool IsAvailable { get; private set; }

    public FakeTimeProvider Clock { get; } = new(GrantApiFactory.Now);

    public RecordingSubscriber<ThingRenamed> Renames { get; } = new();

    public RecordingSubscriber<IntegrationEvent> Everything { get; } = new();

    public ServiceProvider Services { get; private set; } = new ServiceCollection().BuildServiceProvider();

    public async ValueTask InitializeAsync()
    {
        try
        {
            _postgres = new PostgreSqlBuilder("postgres:18.7").Build();
            await _postgres.StartAsync();
        }
        catch (Exception) when (Environment.GetEnvironmentVariable("CI") is not ("true" or "1"))
        {
            return;
        }

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddIntegrationEvents(typeof(ThingRenamed).Assembly);
        services.AddDbContext<ThingsDbContext>((provider, options) => options
            .UseNpgsql(_postgres.GetConnectionString())
            .AddInterceptors(provider.GetRequiredService<OutboxInterceptor>()));
        services.AddOptions<OutboxOptions>();
        services.AddScoped<OutboxRelay<ThingsDbContext>>();
        services.AddSingleton<IIntegrationEventSubscriber<ThingRenamed>>(Renames);
        services.AddSingleton<IIntegrationEventSubscriber<IntegrationEvent>>(Everything);
        Services = services.BuildServiceProvider();

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ThingsDbContext>();
        await db.Database.EnsureCreatedAsync();
        IsAvailable = true;
    }

    public async Task ResetAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ThingsDbContext>();
        await db.Database.ExecuteSqlRawAsync("TRUNCATE things.things, things.outbox");
        Clock.AdjustTime(GrantApiFactory.Now);
        Renames.Reset();
        Everything.Reset();
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }
}
