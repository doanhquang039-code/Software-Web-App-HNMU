using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Hubs;
using WebChamThi.API.Models;
using WebChamThi.API.Services;
using WebChamThi.API.Services.AI;
using WebChamThi.API.Services.Grading;
using WebChamThi.API.Services.Storage;
using WebChamThi.API.Workers;

namespace WebChamThi.Tests;

public class IntegrationAndBenchmarkTests
{
    private class DummyHubContext : IHubContext<GradingHub>
    {
        public IHubClients Clients => new DummyClients();
        public IGroupManager Groups => throw new NotImplementedException();
        private class DummyClients : IHubClients
        {
            public IClientProxy All => new DummyProxy();
            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => new DummyProxy();
            public IClientProxy Client(string connectionId) => new DummyProxy();
            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => new DummyProxy();
            public IClientProxy Group(string groupName) => new DummyProxy();
            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => new DummyProxy();
            public IClientProxy Groups(IReadOnlyList<string> groupNames) => new DummyProxy();
            public IClientProxy User(string userId) => new DummyProxy();
            public IClientProxy Users(IReadOnlyList<string> userIds) => new DummyProxy();
        }
        private class DummyProxy : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
    }

    private class DummyHttpFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    [Fact]
    public async Task Integration_SubmitToQueueAndWorker_GradesSqlAndPersistsOriginalScore()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName));
        var provider = services.BuildServiceProvider();

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Questions.Add(new Question
            {
                Id = 1, Title = "SQL Sum", Type = QuestionType.Code, MaxScore = 10m, AllowedLanguages = "sql",
                TestCases = new List<TestCase> { new() { Id = 1, Input = "", ExpectedOutput = "3", Weight = 1m } }
            });
            await db.SaveChangesAsync();
        }

        var queue = new SubmissionQueue();
        using var scopeSubmit = provider.CreateScope();
        var subCtrl = new SubmissionsController(scopeSubmit.ServiceProvider.GetRequiredService<AppDbContext>(), queue)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, "5"),
                        new Claim(ClaimTypes.Role, "Student")
                    }, "Test"))
                }
            }
        };

        var res = await subCtrl.Submit(new SubmissionsController.CreateSubmissionRequest(1, 5, "sql", "SELECT 1 + 2;", null), CancellationToken.None);
        Assert.IsType<AcceptedResult>(res);

        var ai = new AiGraderService(new ConfigurationBuilder().Build(), new DummyHttpFactory());
        var worker = new SubmissionWorker(
            queue,
            provider.GetRequiredService<IServiceScopeFactory>(),
            new DummyHubContext(),
            new SqlGraderService(),
            new DockerCodeRunner(new TestCaseStorageService(new ConfigurationBuilder().Build())),
            ai,
            NullLogger<SubmissionWorker>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await worker.StartAsync(cts.Token);
        await Task.Delay(600);
        await worker.StopAsync(CancellationToken.None);

        using var verifyScope = provider.CreateScope();
        var saved = await verifyScope.ServiceProvider.GetRequiredService<AppDbContext>().Submissions.SingleAsync();
        Assert.Equal(SubmissionStatus.Accepted, saved.Status);
        Assert.Equal(10m, saved.Score);
        Assert.Equal(10m, saved.OriginalScore);
    }

    [Fact]
    public async Task Benchmark_ConcurrentSqlGrading_MeasuresThroughput()
    {
        var grader = new SqlGraderService();
        var cases = new List<TestCase>
        {
            new() { Id = 1, Input = "CREATE TABLE T(x INT); INSERT INTO T VALUES (10),(20);", ExpectedOutput = "30", TimeLimitMs = 2000 }
        };

        const int totalJobs = 20;
        var sw = Stopwatch.StartNew();
        var tasks = Enumerable.Range(0, totalJobs)
            .Select(_ => grader.GradeAsync("SELECT SUM(x) FROM T;", cases, CancellationToken.None));
        var results = await Task.WhenAll(tasks);
        sw.Stop();

        Assert.All(results, r => Assert.Equal(SubmissionStatus.Accepted, r.OverallStatus));
        var avgMs = sw.Elapsed.TotalMilliseconds / totalJobs;
        var throughputPerMin = totalJobs / sw.Elapsed.TotalMinutes;
        Assert.True(throughputPerMin > 60, $"Expected >60 submissions/min, got {throughputPerMin:F0}");
        Assert.True(avgMs < 1000, $"Expected <1000ms avg latency, got {avgMs:F1}ms");
    }
}

