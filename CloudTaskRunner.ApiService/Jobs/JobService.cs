using System.Collections.Concurrent;

namespace CloudTaskRunner.ApiService.Jobs;

public sealed class JobService(ILogger<JobService> logger)
{
    private static readonly TimeSpan SimulatedProcessingDelay = TimeSpan.FromMilliseconds(200);
    private readonly ConcurrentDictionary<Guid, Job> _jobs = new();

    public Job CreateJob(string name)
    {
        var job = new Job(
            Guid.NewGuid(),
            name.Trim(),
            JobStatus.Pending,
            DateTime.UtcNow,
            null,
            null,
            null,
            null);

        if (!_jobs.TryAdd(job.Id, job))
        {
            throw new InvalidOperationException("Could not create the job.");
        }

        _ = ProcessJobAsync(job.Id);

        return job;
    }

    public IReadOnlyList<Job> GetJobs() =>
        _jobs.Values
            .OrderBy(job => job.CreatedAtUtc)
            .ToArray();

    public Job? GetJob(Guid id) =>
        _jobs.TryGetValue(id, out var job) ? job : null;

    private async Task ProcessJobAsync(Guid jobId)
    {
        try
        {
            UpdateJob(jobId, job => job with
            {
                Status = JobStatus.Processing,
                StartedAtUtc = DateTime.UtcNow,
                CompletedAtUtc = null,
                Result = null,
                Error = null
            });

            await Task.Delay(SimulatedProcessingDelay);

            UpdateJob(jobId, job => job with
            {
                Status = JobStatus.Completed,
                CompletedAtUtc = DateTime.UtcNow,
                Result = $"Job '{job.Name}' completed successfully.",
                Error = null
            });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Job {JobId} failed during processing.", jobId);

            if (!TryUpdateJob(jobId, job => job with
                {
                    Status = JobStatus.Failed,
                    CompletedAtUtc = DateTime.UtcNow,
                    Result = null,
                    Error = exception.Message
                }))
            {
                logger.LogWarning("Unable to mark job {JobId} as failed because it no longer exists.", jobId);
            }
        }
    }

    private void UpdateJob(Guid jobId, Func<Job, Job> update)
    {
        if (!TryUpdateJob(jobId, update))
        {
            throw new InvalidOperationException($"Job '{jobId}' was not found.");
        }
    }

    private bool TryUpdateJob(Guid jobId, Func<Job, Job> update)
    {
        while (true)
        {
            if (!_jobs.TryGetValue(jobId, out var currentJob))
            {
                return false;
            }

            var updatedJob = update(currentJob);

            if (_jobs.TryUpdate(jobId, updatedJob, currentJob))
            {
                return true;
            }
        }
    }
}
