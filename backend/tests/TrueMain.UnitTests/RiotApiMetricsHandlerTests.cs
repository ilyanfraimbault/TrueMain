using System.Net;
using AwesomeAssertions;
using Ingestor.Riot;
using Ingestor.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Observability.Metrics;

namespace TrueMain.UnitTests;

public sealed class RiotApiMetricsHandlerTests
{
    [Fact]
    public async Task SendAsync_SuccessfulResponse_RecordsEndpointStatusAndRateLimitHeaders()
    {
        var recorder = Substitute.For<IRiotApiCallRecorder>();
        RiotApiCallRecord? captured = null;
        recorder.Record(Arg.Do<RiotApiCallRecord>(record => captured = record));
        var callerContext = Substitute.For<ICallerContext>();
        callerContext.CurrentCaller.Returns("Discovery");

        var response = new HttpResponseMessage(HttpStatusCode.OK);
        response.Headers.TryAddWithoutValidation("X-App-Rate-Limit", "20:1,100:120");
        response.Headers.TryAddWithoutValidation("X-App-Rate-Limit-Count", "3:1,57:120");

        // `handler` owns the inner stub; the invoker is told not to dispose the
        // handler (disposeHandler: false) so each disposable is released exactly
        // once by its own `using`.
        using var handler = new RiotApiMetricsHandler(recorder, callerContext, TimeProvider.System, NullLogger<RiotApiMetricsHandler>.Instance) { InnerHandler = new StubHandler(response) };
        using var invoker = new HttpMessageInvoker(handler, disposeHandler: false);
        using var request = RiotCall.Get(RiotEndpoint.Match, "europe", "/lol/match/v5/matches/EUW1_1");

        using var result = await invoker.SendAsync(request, CancellationToken.None);

        result.StatusCode.Should().Be(HttpStatusCode.OK);
        captured.Should().NotBeNull();
        captured!.Endpoint.Should().Be("match-v5.match");
        captured.Route.Should().Be("europe");
        captured.Method.Should().Be("GET");
        captured.StatusCode.Should().Be(200);
        captured.AppRateLimit.Should().Be("20:1,100:120");
        captured.AppRateLimitCount.Should().Be("3:1,57:120");
        captured.CallerProcess.Should().Be("Discovery");
    }

    [Fact]
    public async Task SendAsync_With429_CapturesRetryAfterSeconds()
    {
        var recorder = Substitute.For<IRiotApiCallRecorder>();
        RiotApiCallRecord? captured = null;
        recorder.Record(Arg.Do<RiotApiCallRecord>(record => captured = record));
        var callerContext = Substitute.For<ICallerContext>();
        callerContext.CurrentCaller.Returns("MatchIngestion");

        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.TryAddWithoutValidation("Retry-After", "5");
        response.Headers.TryAddWithoutValidation("X-Rate-Limit-Type", "application");

        using var handler = new RiotApiMetricsHandler(recorder, callerContext, TimeProvider.System, NullLogger<RiotApiMetricsHandler>.Instance) { InnerHandler = new StubHandler(response) };
        using var invoker = new HttpMessageInvoker(handler, disposeHandler: false);
        using var request = RiotCall.Get(RiotEndpoint.MatchTimeline, "europe", "/lol/match/v5/matches/EUW1_1/timeline");

        using var result = await invoker.SendAsync(request, CancellationToken.None);

        captured.Should().NotBeNull();
        captured!.StatusCode.Should().Be(429);
        captured.RetryAfterSeconds.Should().Be(5);
        captured.RateLimitType.Should().Be("application");
        captured.CallerProcess.Should().Be("MatchIngestion");
    }

    [Fact]
    public async Task SendAsync_WhenInnerThrows_RecordsStatusZeroAndRethrows()
    {
        var recorder = Substitute.For<IRiotApiCallRecorder>();
        RiotApiCallRecord? captured = null;
        recorder.Record(Arg.Do<RiotApiCallRecord>(record => captured = record));
        var callerContext = Substitute.For<ICallerContext>();
        // Unlike the two tests above: no scope is open, matching a real
        // CallerContext's CurrentCaller outside a tracked pass. NSubstitute
        // defaults an unconfigured string member to "", so this must be explicit.
        callerContext.CurrentCaller.Returns((string?)null);

        using var handler = new RiotApiMetricsHandler(recorder, callerContext, TimeProvider.System, NullLogger<RiotApiMetricsHandler>.Instance)
        {
            InnerHandler = new StubHandler(new HttpRequestException("boom"))
        };
        using var invoker = new HttpMessageInvoker(handler, disposeHandler: false);
        using var request = RiotCall.Get(RiotEndpoint.SummonerByPuuid, "euw1", "/lol/summoner/v4/summoners/by-puuid/PUUID");

        var act = async () => await invoker.SendAsync(request, CancellationToken.None);

        // The fault must propagate to the caller unchanged...
        await act.Should().ThrowAsync<HttpRequestException>();
        // ...while still being recorded as a real attempt with status 0 (no response).
        captured.Should().NotBeNull();
        captured!.Endpoint.Should().Be("summoner-v4.byPuuid");
        captured.StatusCode.Should().Be(0);
        // No caller context was set up here (unlike the two tests above), so the
        // record reflects "outside a tracked pass" rather than a stubbed name.
        captured.CallerProcess.Should().BeNull();
    }

    /// <summary>Inner handler that returns a fixed response or faults the send.</summary>
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpResponseMessage? _response;
        private readonly Exception? _exception;

        public StubHandler(HttpResponseMessage response) => _response = response;

        public StubHandler(Exception exception) => _exception = exception;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => _exception is not null
                ? Task.FromException<HttpResponseMessage>(_exception)
                : Task.FromResult(_response!);
    }
}
