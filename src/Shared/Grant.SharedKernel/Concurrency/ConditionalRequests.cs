using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Grant.SharedKernel.Concurrency;

/// <summary>
/// Versions over HTTP (RFC 9110, conditional requests): a read answers the version as an
/// <c>ETag</c>, a change sends it back in <c>If-Match</c>, and a change without it answers
/// <c>428</c>, with another one <c>412</c>, as RFC 9457 problem details.
/// </summary>
/// <example>
/// <code>
/// group.MapPut("/things/{id}", async ([FromHeader(Name = ConditionalRequests.IfMatchHeader)] string? ifMatch, ...) =>
///     await sender.Send(new ChangeThing(id, ConditionalRequests.ParseIfMatch(ifMatch)), cancellationToken) switch
///     {
///         ThingChanged changed => ...response.SetETag(changed.Version)...,
///         VersionRequired => ConditionalRequests.VersionRequiredProblem(),
///         VersionStale => ConditionalRequests.VersionStaleProblem(),
///     }).ProducesVersionProblems();
/// </code>
/// </example>
public static class ConditionalRequests
{
    /// <summary>The request header that carries the version a change was made from.</summary>
    public const string IfMatchHeader = "If-Match";

    /// <summary>
    /// The version an <c>If-Match</c> header names: one strong entity tag holding a version
    /// (<c>"1234"</c>). <see langword="null"/> for anything else, absent, <c>*</c>, a weak tag or a
    /// list: none of them says which version the change was made from.
    /// </summary>
    public static ResourceVersion? ParseIfMatch(string? ifMatch)
        => ifMatch.AsSpan().Trim() is ['"', .. var tag, '"']
            && ResourceVersion.TryParse(tag, CultureInfo.InvariantCulture, out var version)
                ? version
                : null;

    /// <summary>The strong entity tag of <paramref name="version"/>: <c>"1234"</c>.</summary>
    public static string EntityTag(ResourceVersion version) => $"\"{version}\"";

    /// <summary>Answers <paramref name="version"/> as the response's <c>ETag</c>.</summary>
    public static void SetETag(this HttpResponse response, ResourceVersion version)
        => response.Headers.ETag = EntityTag(version);

    /// <summary>The <c>428</c> answer to a <see cref="Concurrency.VersionRequired"/> outcome.</summary>
    public static ProblemHttpResult VersionRequiredProblem()
        => TypedResults.Problem(
            statusCode: StatusCodes.Status428PreconditionRequired,
            title: "Version required",
            detail: $"A change names the version it was made from: read the resource, then send its version in '{IfMatchHeader}: \"<version>\"'.");

    /// <summary>The <c>412</c> answer to a <see cref="Concurrency.VersionStale"/> outcome.</summary>
    public static ProblemHttpResult VersionStaleProblem()
        => TypedResults.Problem(
            statusCode: StatusCodes.Status412PreconditionFailed,
            title: "Version out of date",
            detail: "Someone else changed the resource since this version was read; nothing was changed. Read it again, then retry.");

    /// <summary>Documents the <c>412</c> and <c>428</c> answers of a versioned change.</summary>
    public static RouteHandlerBuilder ProducesVersionProblems(this RouteHandlerBuilder builder)
        => builder
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
}
