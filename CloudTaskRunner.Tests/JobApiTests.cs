using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace CloudTaskRunner.Tests;

public class JobApiTests
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task PostJobsCreatesJobAndReturnsAccepted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await ApiServiceTestHost.StartAsync(cancellationToken);

        var response = await host.HttpClient.PostAsJsonAsync("/jobs", new CreateJobRequest
        {
            Name = "example-job"
        }, cancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var createdJob = await response.Content.ReadFromJsonAsync<CreateJobResponse>(cancellationToken);
        Assert.NotNull(createdJob);
        Assert.NotEqual(Guid.Empty, createdJob.Id);
        Assert.Equal("Pending", createdJob.Status);
        Assert.False(string.IsNullOrWhiteSpace(createdJob.StatusUrl));
        Assert.Equal(createdJob.StatusUrl, response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task GetJobsReturnsCreatedJobs()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await ApiServiceTestHost.StartAsync(cancellationToken);

        var firstCreatedJob = await CreateJobAsync(host.HttpClient, "first-job", cancellationToken);
        var secondCreatedJob = await CreateJobAsync(host.HttpClient, "second-job", cancellationToken);

        var jobs = await host.HttpClient.GetFromJsonAsync<JobDto[]>("/jobs", cancellationToken);

        Assert.NotNull(jobs);
        Assert.Contains(jobs, job => job.Id == firstCreatedJob.Id && job.Name == "first-job");
        Assert.Contains(jobs, job => job.Id == secondCreatedJob.Id && job.Name == "second-job");
    }

    [Fact]
    public async Task GetJobByIdReturnsCreatedJob()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await ApiServiceTestHost.StartAsync(cancellationToken);

        var createdJob = await CreateJobAsync(host.HttpClient, "lookup-job", cancellationToken);
        var job = await WaitForCompletedJobAsync(host.HttpClient, createdJob.StatusUrl, cancellationToken);

        Assert.Equal(createdJob.Id, job.Id);
        Assert.Equal("lookup-job", job.Name);
        Assert.Equal("Completed", job.Status);
        Assert.NotNull(job.StartedAtUtc);
        Assert.NotNull(job.CompletedAtUtc);
        Assert.Equal("Job 'lookup-job' completed successfully.", job.Result);
        Assert.Null(job.Error);
    }

    private static async Task<CreateJobResponse> CreateJobAsync(HttpClient httpClient, string jobName, CancellationToken cancellationToken)
    {
        var response = await httpClient.PostAsJsonAsync("/jobs", new CreateJobRequest
        {
            Name = jobName
        }, cancellationToken);

        response.EnsureSuccessStatusCode();

        var createdJob = await response.Content.ReadFromJsonAsync<CreateJobResponse>(cancellationToken);
        return Assert.IsType<CreateJobResponse>(createdJob);
    }

    private static async Task<JobDto> WaitForCompletedJobAsync(HttpClient httpClient, string statusUrl, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);

        while (DateTime.UtcNow < deadline)
        {
            var job = await httpClient.GetFromJsonAsync<JobDto>(statusUrl, cancellationToken);
            Assert.NotNull(job);

            if (job.Status == "Completed")
            {
                return job;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }

        throw new Xunit.Sdk.XunitException("The job did not complete before the timeout elapsed.");
    }

    private sealed class ApiServiceTestHost(HttpClient httpClient, IAsyncDisposable application) : IAsyncDisposable
    {
        public HttpClient HttpClient { get; } = httpClient;

        public static async Task<ApiServiceTestHost> StartAsync(CancellationToken cancellationToken)
        {
            var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.CloudTaskRunner_AppHost>(cancellationToken);
            appHost.Services.AddLogging(logging =>
            {
                logging.SetMinimumLevel(LogLevel.Debug);
                logging.AddFilter(appHost.Environment.ApplicationName, LogLevel.Debug);
                logging.AddFilter("Aspire.", LogLevel.Debug);
            });
            appHost.Services.ConfigureHttpClientDefaults(clientBuilder =>
            {
                clientBuilder.AddStandardResilienceHandler();
            });

            var app = await appHost.BuildAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
            await app.StartAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
            await app.ResourceNotifications.WaitForResourceHealthyAsync("apiservice", cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);

            return new ApiServiceTestHost(app.CreateHttpClient("apiservice"), app);
        }

        public ValueTask DisposeAsync() => application.DisposeAsync();
    }

    private sealed class CreateJobRequest
    {
        public string Name { get; init; } = string.Empty;
    }

    private sealed class CreateJobResponse
    {
        public Guid Id { get; init; }
        public string Status { get; init; } = string.Empty;
        public string StatusUrl { get; init; } = string.Empty;
    }

    private sealed class JobDto
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public DateTime CreatedAtUtc { get; init; }
        public DateTime? StartedAtUtc { get; init; }
        public DateTime? CompletedAtUtc { get; init; }
        public string? Result { get; init; }
        public string? Error { get; init; }
    }
}
