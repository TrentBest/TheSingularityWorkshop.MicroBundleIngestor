using System.Net;
using System.Text;
using System.Text.Json;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class OpenApiUrlIngestorFailureTests
{
    private static readonly Uri SourceUrl = new("https://example.test/openapi.json");

    [Fact]
    public async Task IngestAsync_ThrowsWhenHttpResponseIsNotSuccessful()
    {
        using var client = new HttpClient(new StubHandler(
            HttpStatusCode.ServiceUnavailable,
            """{"error":"temporarily unavailable"}"""));
        var ingestor = new OpenApiUrlIngestor(client);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => ingestor.IngestAsync(SourceUrl));
    }

    [Fact]
    public async Task IngestAsync_ThrowsWhenResponseIsMalformedJson()
    {
        using var client = new HttpClient(new StubHandler(
            HttpStatusCode.OK,
            """{"openapi": "3.0.3", "info": """));
        var ingestor = new OpenApiUrlIngestor(client);

        await Assert.ThrowsAnyAsync<JsonException>(
            () => ingestor.IngestAsync(SourceUrl));
    }

    [Fact]
    public async Task IngestAsync_ThrowsWhenJsonIsNotAnOpenApiDocument()
    {
        using var client = new HttpClient(new StubHandler(
            HttpStatusCode.OK,
            """{"title":"Not an API description"}"""));
        var ingestor = new OpenApiUrlIngestor(client);

        await Assert.ThrowsAsync<InvalidDataException>(
            () => ingestor.IngestAsync(SourceUrl));
    }

    private sealed class StubHandler(
        HttpStatusCode statusCode,
        string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }
}
