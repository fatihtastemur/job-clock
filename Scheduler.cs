using System.Security.Cryptography;
using System.Text;

public record NewJob(string Kind, string Text, int DelaySeconds);
public record Job(Guid Id, string Kind, DateTimeOffset DueAt, string Status, string? Result);

/// <summary>A single-process scheduler. All state changes share one lock.</summary>
public sealed class Scheduler : BackgroundService
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, Job> jobs = new();
    private readonly Dictionary<Guid, string> payloads = new();

    public Job? Add(NewJob input)
    {
        lock (gate)
        {
            if (jobs.Count >= 10000) return null;
            var job = new Job(Guid.NewGuid(), input.Kind,
                DateTimeOffset.UtcNow.AddSeconds(input.DelaySeconds), "queued", null);
            jobs.Add(job.Id, job);
            payloads.Add(job.Id, input.Text);
            return job;
        }
    }

    public Job? Get(Guid id)
    {
        lock (gate) return jobs.GetValueOrDefault(id);
    }

    public bool Cancel(Guid id)
    {
        lock (gate)
        {
            if (!jobs.TryGetValue(id, out var job) || job.Status != "queued") return false;
            jobs[id] = job with { Status = "cancelled" };
            payloads.Remove(id);
            return true;
        }
    }

    public void Tick(DateTimeOffset now)
    {
        lock (gate)
        {
            foreach (var job in jobs.Values.Where(job => job.Status == "queued" && job.DueAt <= now).ToArray())
            {
                var result = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payloads[job.Id])))
                    .ToLowerInvariant();
                jobs[job.Id] = job with { Status = "completed", Result = result };
                payloads.Remove(job.Id);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken)) Tick(DateTimeOffset.UtcNow);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    public static Task SelfTest()
    {
        var scheduler = new Scheduler();
        var input = new NewJob("sha256", "abc", 60);
        var job = scheduler.Add(input)!;
        scheduler.Tick(job.DueAt.AddSeconds(-1));
        if (scheduler.Get(job.Id)!.Status != "queued") throw new Exception("ran early");
        scheduler.Tick(job.DueAt);
        if (scheduler.Get(job.Id)!.Result != "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")
            throw new Exception("wrong digest");
        var cancelled = scheduler.Add(input)!;
        if (!scheduler.Cancel(cancelled.Id)) throw new Exception("cancel failed");
        scheduler.Tick(cancelled.DueAt);
        if (scheduler.Get(cancelled.Id)!.Status != "cancelled") throw new Exception("cancelled job ran");
        Console.WriteLine("3 scheduler checks passed");
        return Task.CompletedTask;
    }
}
