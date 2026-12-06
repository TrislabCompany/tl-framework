using Trislab.Framework.Core.Exceptions;
using Trislab.Framework.Web.Exceptions;
using Framework.Tests.Localization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;

namespace Framework.Tests.Web;

public sealed class GlobalExceptionHandlerTests
{
    private static async Task<HttpContext> HandleAsync(Exception exception, ILogger<GlobalExceptionHandler>? logger = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/identity/forgot-password";
        context.Response.Body = new MemoryStream();

        var handler = new GlobalExceptionHandler(
            logger ?? NullLogger<GlobalExceptionHandler>.Instance,
            SharedResourcesLocalizerFactory.Create(),
            SharedResourcesLocalizerFactory.CreateFactory());
        await handler.TryHandleAsync(context, exception, CancellationToken.None);
        return context;
    }

    // Regression for #1245: a missing required `tenant` header surfaces as a BadHttpRequestException
    // during binding and must render with its own status (400), not the generic 500 fallback.
    [Fact]
    public async Task TryHandleAsync_Should_Map_BadHttpRequestException_To_ItsStatusCode()
    {
        var exception = new BadHttpRequestException(
            "Required parameter \"string tenant\" was not provided from header.");

        var context = await HandleAsync(exception);

        exception.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        context.Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task TryHandleAsync_Should_Honour_NonDefault_BadHttpRequestException_StatusCode()
    {
        var exception = new BadHttpRequestException(
            "Request body too large.", StatusCodes.Status413PayloadTooLarge);

        var context = await HandleAsync(exception);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status413PayloadTooLarge);
    }

    [Fact]
    public async Task TryHandleAsync_Should_Map_CustomException_To_ItsStatusCode()
    {
        var context = await HandleAsync(
            new CustomException("conflict", errors: null, HttpStatusCode.Conflict));

        context.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
    }

    [Fact]
    public async Task TryHandleAsync_Should_Default_To_500_For_UnknownException()
    {
        var context = await HandleAsync(new InvalidOperationException("boom"));

        context.Response.StatusCode.ShouldBe(StatusCodes.Status500InternalServerError);
    }

    // A client error is the caller's mistake (a wrong password, a validation failure): a warning. Only a server
    // error is logged as an error, so the logs show an error only for something to fix.
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, LogLevel.Warning)]
    [InlineData(HttpStatusCode.Locked, LogLevel.Warning)]
    [InlineData(HttpStatusCode.InternalServerError, LogLevel.Error)]
    public async Task TryHandleAsync_Should_Log_A_Client_Error_As_A_Warning(HttpStatusCode status, LogLevel expected)
    {
        var logger = new RecordingLogger();

        await HandleAsync(new CustomException("failed", errors: null, status), logger);

        logger.Levels.ShouldBe([expected]);
    }

    private sealed class RecordingLogger : ILogger<GlobalExceptionHandler>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Levels.Add(logLevel);
    }
}
