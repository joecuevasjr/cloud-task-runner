using Microsoft.AspNetCore.Http.HttpResults;

namespace CloudTaskRunner.ApiService.Jobs;

public static class JobEndpoints
{
    private const string GetJobByIdRouteName = "GetJobById";

    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var jobs = endpoints.MapGroup("/jobs").WithTags("Jobs");

        jobs.MapPost("/", CreateJob);
        jobs.MapGet("/", GetJobs);
        jobs.MapGet("/{id:guid}", GetJobById)
            .WithName(GetJobByIdRouteName);

        return endpoints;
    }

    private static Ok<IReadOnlyList<Job>> GetJobs(JobService jobService) =>
        TypedResults.Ok(jobService.GetJobs());

    private static Results<Ok<Job>, NotFound> GetJobById(Guid id, JobService jobService) =>
        jobService.GetJob(id) is { } job
            ? TypedResults.Ok(job)
            : TypedResults.NotFound();

    private static Results<Accepted<CreateJobResponse>, ValidationProblem> CreateJob(
        CreateJobRequest request,
        JobService jobService,
        LinkGenerator linkGenerator,
        HttpContext httpContext)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["name"] = ["Name is required."]
            });
        }

        var job = jobService.CreateJob(request.Name);
        var statusUrl = linkGenerator.GetUriByName(httpContext, GetJobByIdRouteName, new { id = job.Id })
            ?? $"/jobs/{job.Id}";

        return TypedResults.Accepted(statusUrl, new CreateJobResponse(job.Id, job.Status, statusUrl));
    }
}
