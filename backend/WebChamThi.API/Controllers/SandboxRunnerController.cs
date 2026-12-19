using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using WebChamThi.API.Models;
using WebChamThi.API.Services.Grading;

namespace WebChamThi.API.Controllers;

[ApiController]
[Route("api/sandbox-runner")]
public class SandboxRunnerController : ControllerBase
{
    private readonly DockerCodeRunner _runner;
    private readonly string _apiKey;

    public SandboxRunnerController(DockerCodeRunner runner, IConfiguration config)
    {
        _runner = runner;
        _apiKey = config["SandboxRunner:ApiKey"] ?? "";
    }

    [HttpPost("run")]
    public async Task<IActionResult> Run([FromBody] SandboxRunRequest req, CancellationToken ct)
    {
        if (!HasValidApiKey()) return Unauthorized();

        var testCases = req.TestCases.Select(t => new TestCase
        {
            Id = t.Id,
            Input = t.Input,
            ExpectedOutput = t.ExpectedOutput,
            TimeLimitMs = t.TimeLimitMs,
            MemoryLimitMb = t.MemoryLimitMb
        });

        var result = await _runner.RunAsync(
            req.Language, req.SourceCode, testCases,
            req.CompareMode, req.FloatEpsilon, req.CheckerScript, ct);
        return Ok(result);
    }

    [HttpPost("run-custom")]
    public async Task<IActionResult> RunCustom([FromBody] SandboxRunCustomRequest req, CancellationToken ct)
    {
        if (!HasValidApiKey()) return Unauthorized();

        var result = await _runner.RunCustomAsync(
            req.Language, req.SourceCode, req.CustomInput, ct);
        return Ok(new SandboxRunCustomResponse(
            result.Status, result.Output, result.Error, result.ElapsedMs));
    }

    private bool HasValidApiKey()
    {
        var provided = Request.Headers["X-Sandbox-Key"].ToString();
        if (string.IsNullOrEmpty(_apiKey) || string.IsNullOrEmpty(provided))
            return false;

        var expectedBytes = Encoding.UTF8.GetBytes(_apiKey);
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        return expectedBytes.Length == providedBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }
}
