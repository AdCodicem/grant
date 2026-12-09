using Grant.Identity.Contracts;
using Grant.SharedKernel.Auditing;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Grant.Identity.Features.SearchPeople;

internal static class SearchPeopleEndpoint
{
    public static RouteHandlerBuilder MapSearchPeople(this RouteGroupBuilder group)
        => group.MapGet("/people", HandleAsync)
            .RequireAuthorization(IdentityModule.ReadPolicy)
            .WithName("SearchPeople")
            .WithSummary(
                $"Finds people who signed in, by name. ?search= matches a name or email that contains the text, or a subject "
                + $"that starts with it, case aside (at most {SearchPeople.MaxResults} people); repeated ?subject= resolves "
                + $"those subjects (at most {SearchPeople.MaxSubjects}). Both together search among the subjects.");

    private static async Task<Results<Ok<IReadOnlyList<PersonSummary>>, ValidationProblem>> HandleAsync(
        string? search,
        [FromQuery(Name = "subject")] UserId[]? subjects,
        ISender sender,
        CancellationToken cancellationToken)
    {
        subjects ??= [];
        var term = search?.Trim();
        if (term is null && subjects.Length == 0)
        {
            return Invalid("search", "Give a text to search for (?search=), or the subjects to resolve (?subject=).");
        }

        if (term is { Length: 0 or > SearchPeople.MaxTermLength })
        {
            return Invalid("search", $"The search text has 1 to {SearchPeople.MaxTermLength} characters.");
        }

        if (subjects.Length > SearchPeople.MaxSubjects)
        {
            return Invalid("subject", $"At most {SearchPeople.MaxSubjects} subjects are resolved at once.");
        }

        return TypedResults.Ok(await sender.Send(new SearchPeople(term, subjects), cancellationToken));
    }

    private static ValidationProblem Invalid(string parameter, string message)
        => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [parameter] = [message] });
}
