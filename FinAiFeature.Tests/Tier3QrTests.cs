using System.Net;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Parsers;
using EfcToXamarinAndroid.Core.Services;
using FluentAssertions;
using Moq;
using Xunit;

namespace FinAiFeature.Tests;

public class Tier3QrTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public List<string?> SeenTestHeaders { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            SeenTestHeaders.Add(request.Headers.TryGetValues("X-Test", out var v) ? string.Join(",", v) : null);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"success\":true,\"total\":1}")
            });
        }
    }

    [Fact]
    public async Task ApiHeaders_ArePerRequest_NotLeakedToSharedClient()
    {
        var handler = new CapturingHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler));

        var config = new AppConfiguration();
        var parser = new ReceiptParser(new List<ReceiptConfiguration>());
        var service = new QrCodeService(config, parser, factory.Object);

        ReceiptConfiguration MakeConfig(bool withHeader) => new()
        {
            Name = "t", IsActive = true, IsDefault = true,
            QrCodePattern = "^(?<code>.*)$",
            ApiConfig = new ReceiptApiConfig
            {
                Url = "https://api.example/receipt",
                Method = "GET",
                ParameterMapping = new Dictionary<string, string> { ["code"] = "code" },
                Headers = withHeader
                    ? new Dictionary<string, string> { ["X-Test"] = "one" }
                    : new Dictionary<string, string>()
            },
            JsonPaths = new ReceiptJsonPaths { TotalSum = "$.total" }
        };

        await service.GetReceiptByQrCodeAsync("CODE1", MakeConfig(true));
        await service.GetReceiptByQrCodeAsync("CODE2", MakeConfig(false));

        handler.SeenTestHeaders.Should().HaveCount(2);
        handler.SeenTestHeaders[0].Should().Be("one");
        handler.SeenTestHeaders[1].Should().BeNull("headers must not leak between requests via shared defaults");
    }
}
