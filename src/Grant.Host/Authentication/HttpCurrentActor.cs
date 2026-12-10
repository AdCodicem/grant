using Grant.SharedKernel.Auditing;

namespace Grant.Host.Authentication;

/// <summary>
/// The signed-in user, from the OIDC <c>sub</c> claim (kept as is: the handler runs
/// with <c>MapInboundClaims = false</c>), or <see cref="UserId.System"/> outside a request.
/// </summary>
internal sealed class HttpCurrentActor(IHttpContextAccessor accessor) : ICurrentActor
{
    public UserId Id => accessor.HttpContext switch
    {
        null => UserId.System,
        { User: var user } => user.FindFirst(BffClaims.Subject)?.Value is { } subject
            ? UserId.IsReserved(subject)
                ? throw new InvalidOperationException("A session cannot act under a subject reserved to Grant.")
                : UserId.Create(subject)
            : throw new InvalidOperationException("An anonymous request cannot change audited data."),
    };
}
