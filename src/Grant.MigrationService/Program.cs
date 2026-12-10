using Grant.Access;
using Grant.Audit;
using Grant.Identity;
using Grant.Inventory;
using Grant.MigrationService;
using Grant.SharedKernel.Auditing;

// Applies every module's pending migrations once, then exits. Aspire runs it before
// the host (WaitForCompletion); a deployment runs it once per release, never at each
// replica's startup, with a database account that may change the schema.
var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddNpgsqlDataSource("grantdb");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ICurrentActor, SystemActor>();
builder.Services.AddScoped<AuditInterceptor>();
builder.Services.AddInventoryData();
builder.Services.AddAccessData();
builder.Services.AddIdentityData();
builder.Services.AddAuditData();
builder.Services.AddHostedService<MigrationWorker>();

await builder.Build().RunAsync();
