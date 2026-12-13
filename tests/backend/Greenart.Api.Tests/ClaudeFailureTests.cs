using System.Net;
using Greenart.Api.Models;
using Greenart.Api.Services.AI;
using Xunit;

namespace Greenart.Api.Tests;

public class ClaudeFailureTests
{
    [Theory]
    [InlineData(529, AiFailureKind.UpstreamServerError)]
    [InlineData(503, AiFailureKind.UpstreamServerError)]
    [InlineData(403, AiFailureKind.AuthenticationFailure)]
    [InlineData(429, AiFailureKind.QuotaExhausted)]
    [InlineData(400, AiFailureKind.ProviderError)]
    public void OnlyTransientServerFailuresTriggerRetry(int status, AiFailureKind expected)
    {
        var result = ClaudeValuationProvider.MapHttpFailure((HttpStatusCode)status, "test", 100);
        Assert.Equal(expected, result.FailureKind);
    }
}
