using System.Security.Claims;
using System.Text;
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

public class ResilienceAndConcurrencyTests
{
    private sealed class NoOpHubContext : IHubContext<GradingHub>
    {
        public IHubClients Clients { get; } = new NoOpClients();
        public IGroupManager Groups { get; } = null!;
        private sealed class NoOpClients : IHubClients
        {
            private static readonly IClientProxy Proxy = new NoOpProxy();
            public IClientProxy All => Proxy;
            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy;
            public IClientProxy Client(string connectionId) => Proxy;
            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy;
            public IClientProxy Group(string groupName) => Proxy;
            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Proxy;
            public IClientProxy Groups(IReadOnlyList<string> groupNames) => Proxy;
            public IClientProxy User(string userId) => Proxy;
            public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy;
        }
        private sealed class NoOpProxy : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
    }

    private sealed class DummyAi : IAiGraderService
    {
        public Task<AiGradeResult> GradeEssayAsync(AiGradeRequest req, CancellationToken ct = default)
            => Task.FromResult(new AiGradeResult(5m, "ok", "mock", ""));
    }

    [Fact]
    public async Task SubmissionQueue_DeduplicatesIds_AndTracksPendingCount()
    {
        var q = new SubmissionQueue();
        Assert.True(q.TryEnqueue(10));
        Assert.False(q.TryEnqueue(10));
        var pos = await q.EnqueueAsync(10);
        Assert.Equal(1, pos);
        Assert.Equal(1, q.PendingCount);
        Assert.True(q.TryEnqueue(11));
        Assert.Equal(2, q.PendingCount);

        using var cts = new CancellationTokenSource();
        var drained = new List<int>();
        await foreach (var id in q.DequeueAllAsync(cts.Token))
        {
            drained.Add(id);
            if (drained.Count == 2) break;
        }
        Assert.Equal(new[] { 10, 11 }, drained);
        Assert.Equal(0, q.PendingCount);
    }

    [Fact]
    public async Task SubmissionWorker_RecoverStaleSubmissions_RequeuesPendingAndStaleGradingOnly()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName));
        var provider = services.BuildServiceProvider();

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Submissions.AddRange(
                new Submission { Id = 1, QuestionId = 1, StudentId = 1, Status = SubmissionStatus.Pending, SubmittedAt = DateTime.UtcNow },
                new Submission { Id = 2, QuestionId = 1, StudentId = 1, Status = SubmissionStatus.Grading, SubmittedAt = DateTime.UtcNow.AddMinutes(-10) },
                new Submission { Id = 3, QuestionId = 1, StudentId = 1, Status = SubmissionStatus.Grading, SubmittedAt = DateTime.UtcNow },
                new Submission { Id = 4, QuestionId = 1, StudentId = 1, Status = SubmissionStatus.Accepted, SubmittedAt = DateTime.UtcNow.AddMinutes(-10) }
            );
            await db.SaveChangesAsync();
        }

        var queue = new SubmissionQueue();
        var worker = new SubmissionWorker(
            queue,
            provider.GetRequiredService<IServiceScopeFactory>(),
            new NoOpHubContext(),
            new SqlGraderService(),
            new DockerCodeRunner(new TestCaseStorageService(new ConfigurationBuilder().Build())),
            new DummyAi(),
            NullLogger<SubmissionWorker>.Instance);

        var recovered = await worker.RecoverStaleSubmissionsAsync(TimeSpan.FromMinutes(3), CancellationToken.None);
        Assert.Equal(2, recovered);
        Assert.Equal(2, queue.PendingCount);
        // Running again must not duplicate already queued IDs
        Assert.Equal(0, await worker.RecoverStaleSubmissionsAsync(TimeSpan.FromMinutes(3), CancellationToken.None));
    }

    [Fact]
    public async Task UploadFile_DeletesOrphanFile_WhenSubmitIsRejected()
    {
        var tempSubDir = Path.Combine(Path.GetTempPath(), "wct_orphan_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
            db.Questions.Add(new Question { Id = 1, Title = "PyOnly", Type = QuestionType.Code, AllowedLanguages = "python" });
            await db.SaveChangesAsync();

            var cfg = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:SubmissionDir"] = tempSubDir })
                .Build();
            var ctrl = new SubmissionsController(db, new SubmissionQueue(), cfg)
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

            // Large (>512KB) disallowed language (.cpp) triggers disk write then Submit 400 -> must clean up file
            var bytes = Encoding.UTF8.GetBytes(new string('/', 600 * 1024));
            var stream = new MemoryStream(bytes);
            var formFile = new FormFile(stream, 0, bytes.Length, "File", "solution.cpp");

            var result = await ctrl.UploadFile(new SubmissionsController.UploadSubmissionRequest(1, "cpp", formFile), CancellationToken.None);
            Assert.IsType<BadRequestObjectResult>(result);
            Assert.True(!Directory.Exists(tempSubDir) || Directory.GetFiles(tempSubDir).Length == 0);
        }
        finally
        {
            if (Directory.Exists(tempSubDir)) Directory.Delete(tempSubDir, recursive: true);
        }
    }
}

