using System.Security.Cryptography;
using System.Text;

if (args.Contains("--self-test"))
{
    await Scheduler.SelfTest();
    return;
}

var token = Environment.GetEnvironmentVariable("API_TOKEN") ?? "";
if (token.Length < 16)
    throw new InvalidOperationException("API_TOKEN must contain at least 16 characters");

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 65536);
builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("LISTEN_URL") ?? "http://127.0.0.1:8081");
builder.Services.AddSingleton<Scheduler>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<Scheduler>());
var app = builder.Build();

app.Use(async (context, next) =>
{
    var expected = Encoding.UTF8.GetBytes("Bearer " + token);
    var actual = Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString());
    if (!CryptographicOperations.FixedTimeEquals(expected, actual))
    {
        context.Response.StatusCode = 401;
        return;
    }
    await next();
});

app.MapPost("/jobs", IResult (NewJob input, Scheduler scheduler) =>
{
    if (input.Kind != "sha256" || input.Text is null || input.Text.Length > 10000 ||
        input.DelaySeconds < 0 || input.DelaySeconds > 86400)
        return Results.BadRequest(new { error = "kind=sha256, text up to 10000 characters, delaySeconds 0..86400" });

    var job = scheduler.Add(input);
    return job is null ? Results.StatusCode(503) : Results.Accepted($"/jobs/{job.Id}", job);
});
app.MapGet("/jobs/{id:guid}", IResult (Guid id, Scheduler scheduler) =>
    scheduler.Get(id) is { } job ? Results.Ok(job) : Results.NotFound());
app.MapDelete("/jobs/{id:guid}", IResult (Guid id, Scheduler scheduler) =>
    scheduler.Cancel(id) ? Results.NoContent() : Results.Conflict(new { error = "job missing or no longer queued" }));

await app.RunAsync();
