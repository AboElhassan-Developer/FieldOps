using FieldOps.Api.Hosting;
using FieldOps.Api.Http;
using FieldOps.Modules.Customers;
using FieldOps.Modules.Identity;
using FieldOps.Modules.Operations;
using FieldOps.SharedKernel;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddObservability();
builder.Services.AddTrustedForwardedHeaders();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddSharedKernel();
builder.Services.AddApiConventions();
builder.Services.AddOpenApi(options => options.AddBearerSecurityScheme());

builder.Services.AddIdentityModule();
builder.Services.AddCustomersModule();
builder.Services.AddOperationsModule();

var app = builder.Build();

app.UseTrustedForwardedHeaders();
app.UseRequestLogging();
app.UseApiConventions();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}
else
{
    // Browsers remember to use HTTPS only for this host.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Liveness: the process is running. Does not check dependencies, so a short
// database outage does not cause the host to restart the application.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
    .AllowAnonymous();

// Readiness: the application can serve requests (database reachable).
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains(HealthCheckTags.Ready),
}).AllowAnonymous();

app.MapControllers();

app.Run();
