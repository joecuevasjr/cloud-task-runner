namespace CloudTaskRunner.ApiService.Jobs;

public enum JobStatus
{
    Pending,
    Processing,
    Completed,
    Failed
}

public sealed record Job(
    Guid Id,
    string Name,
    JobStatus Status,
    DateTime CreatedAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    string? Result,
    string? Error);

public sealed class CreateJobRequest
{
    public string? Name { get; init; }
}

public sealed record CreateJobResponse(Guid Id, JobStatus Status, string StatusUrl);
