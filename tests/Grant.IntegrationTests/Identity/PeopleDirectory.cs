using Grant.Identity.Contracts;
using Grant.Identity.Features.RecordPerson;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Grant.IntegrationTests.Identity;

/// <summary>Records and reads people through the host's Mediator, as sign-in and other modules do.</summary>
internal static class PeopleDirectory
{
    public const string People = "/api/identity/people";

    /// <summary>Records a sign-in of <paramref name="subject"/>, with claims issued now, by the factory's clock.</summary>
    public static async Task RecordAsync(GrantApiFactory api, string subject, string? name, string? email, params string[] groups)
    {
        var command = new RecordPerson(
            UserId.Create(subject),
            name is null ? null : PersonName.Create(name),
            email is null ? null : EmailAddress.Create(email),
            [.. groups.Select(GroupName.Create)],
            api.Clock.GetUtcNow());
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, TestContext.Current.CancellationToken);
    }

    /// <summary>Asks the directory a contract query, as another module would.</summary>
    public static async Task<TResponse> QueryAsync<TResponse>(GrantApiFactory api, IQuery<TResponse> query)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(query, TestContext.Current.CancellationToken);
    }
}
