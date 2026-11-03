using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Pms.Api.Extensions;
using Pms.Api.Filters;
using Pms.Api.Middleware;
using Pms.Api.Security;
using Pms.Application.Auth;
using Pms.Application.Common;
using Pms.Infrastructure;
using Pms.Infrastructure.Persistence;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/pms-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

builder.Services.AddPmsAuthentication();
builder.Services.AddPmsRateLimiting(builder.Configuration);
builder.Services.AddPmsCors(builder.Configuration);
builder.Services.AddPmsOpenApi();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddControllers(o => o.Filters.Add<ValidationFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateAndSeedOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<PmsDbContext>().Database.MigrateAsync();
    await DbSeeder.SeedAsync(scope.ServiceProvider);
    if (app.Configuration.GetValue<bool>("Seed:SampleData"))
        await SampleDataSeeder.SeedAsync(scope.ServiceProvider);
}

app.UseSerilogRequestLogging(); // outside the handler so it logs the final status code
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous(); // Development only; the fallback policy would otherwise lock the document
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "PMS API v1"));
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseCors(ApiServiceExtensions.CorsPolicy);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<PasswordChangeRequiredMiddleware>();

app.MapControllers();

app.Run();

public partial class Program;
