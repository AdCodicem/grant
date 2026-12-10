using AdCodicem.ValueObjects.AspNetCore.Http;
using AdCodicem.ValueObjects.OpenApi;
using Grant.Access;
using Grant.Audit;
using Grant.Credentials;
using Grant.Host.Authentication;
using Grant.Host.Networking;
using Grant.Identity;
using Grant.Inventory;
using Grant.SharedKernel.Auditing;
using Grant.SharedKernel.Identity;
using Grant.SharedKernel.Modules;
using Grant.SharedKernel.Secrets;
using Grant.SharedKernel.Serialization;
using Microsoft.AspNetCore.Authorization;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddNpgsqlDataSource("grantdb");

builder.Services.AddSingleton(TimeProvider.System);
// The client's address and scheme from the trusted reverse proxies only, none unless configured.
builder.Services.AddTrustedProxies();
// Clients that are not signed in are limited per address: each refusal reaches the audit trail.
builder.Services.AddAnonymousRateLimiting();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentActor, HttpCurrentActor>();
builder.Services.AddSingleton<IAuditSourceAccessor, HttpAuditSourceAccessor>();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<AuditInterceptor>();
// Grant's privileged credentials for the governed servers, from configuration until M10.
builder.Services.AddSingleton<IConnectionSecretStore, ConfigurationConnectionSecretStore>();
builder.Services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped);

builder.Services.AddProblemDetails();
// A security event the audit trail cannot record answers 503, not 500.
builder.Services.AddExceptionHandler<Grant.Host.Auditing.SecurityEventNotRecordedHandler>();
builder.Services.AddValueObjectHttpProblemDetails();
// A refused JSON body reaches the value-object problem details instead of a bare 400.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(WireNames.Converter());
    // A missing or null member is a 400, never a default value that reaches the domain.
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
    options.SerializerOptions.RespectNullableAnnotations = true;
});
builder.Services.AddOpenApi(options => options.AddValueObjects());

builder.AddBffAuthentication();
builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, Grant.Host.Auditing.AuditingAuthorizationResultHandler>();
builder.Services.AddAuthorizationBuilder()
    // Deny by default: every endpoint needs a signed-in user unless it says otherwise.
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.AddIdentityModule();
builder.Services
    .AddInventoryModule()
    .AddAccessModule()
    .AddAuditModule()
    .AddCredentialsModule();

var app = builder.Build();

// First: everything after it, the audit's client address included, sees the client's view.
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// The SPA's files are public; the data behind /api is not.
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimitedSignInCallbacks();
app.UseAuthentication();
app.UseRateLimitedAnonymousCalls();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapBffEndpoints();

var api = app.MapGroup(ModuleEndpoints.ApiPrefix)
    .WithValueObjectProblemDetails()
    .AddEndpointFilter<CsrfHeaderFilter>()
    // Outside the reads filter: a refused call is recorded once, as security.call.refused.
    .AddEndpointFilter<Grant.Host.Auditing.RefusedCallFilter>()
    .AddEndpointFilter<Grant.Audit.Features.RecordReads.AuditReadsFilter>();
api.MapInventoryEndpoints();
api.MapAccessEndpoints();
api.MapAuditEndpoints();
api.MapCredentialsEndpoints();
api.MapIdentityEndpoints();
// An unknown API route is a 404, never the SPA's page.
api.MapFallback(() => TypedResults.NotFound());

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.MapFallbackToFile("index.html").AllowAnonymous();

await app.RunAsync();
