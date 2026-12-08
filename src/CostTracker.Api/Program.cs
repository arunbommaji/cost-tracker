using System.Diagnostics;
using CostTracker.Api.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddDbContext<CostTrackerDb>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

var app = builder.Build();

app.UseExceptionHandler();

// Structured request log: method, path, status, duration.
app.Use(async (ctx, next) =>
{
    var sw = Stopwatch.StartNew();
    await next();
    app.Logger.LogInformation("{Method} {Path} -> {Status} in {ElapsedMs} ms",
        ctx.Request.Method, ctx.Request.Path.Value, ctx.Response.StatusCode, sw.ElapsedMilliseconds);
});

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<CostTrackerDb>().Database.EnsureCreated();
}

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

public partial class Program { }
