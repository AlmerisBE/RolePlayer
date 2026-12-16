namespace RolePlayer.Tests.API.FFXIVCollect.Providers;

using Dalamud.Game;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.FFXIVCollect.Providers;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Logging.Contracts;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

public class FFXIVCollectUnlockSourceProviderTests {
    private sealed class StubHttpMessageHandler : HttpMessageHandler {
        private HttpStatusCode statusCode;
        private string content;

        public StubHttpMessageHandler(HttpStatusCode statusCode, string content) {
            this.statusCode = statusCode;
            this.content = content;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            var response = new HttpResponseMessage(this.statusCode) {
                Content = new StringContent(this.content, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task GetUnlockSource_WhenApiReturnsData_CachesSourceAndFiresSourcesUpdated() {
        var fallback = Substitute.For<IUnlockSourceProvider>();
        var clientState = Substitute.For<IClientState>();
        var logger = Substitute.For<ILoggerService>();
        clientState.ClientLanguage.Returns(ClientLanguage.French);

        string json = "{\"results\":[{\"id\":55,\"sources\":[{\"type\":\"Quest\",\"text\":\"Main Scenario\"}]}]}";
        using var httpClient = new HttpClient(new StubHttpMessageHandler(HttpStatusCode.OK, json));

        bool eventFired = false;
        using var provider = new FFXIVCollectUnlockSourceProvider(fallback, clientState, logger, httpClient);
        provider.SourcesUpdated += () => eventFired = true;

        await provider.InitializationTask;

        Assert.Equal("Main Scenario", provider.GetUnlockSource(55));
        Assert.True(eventFired);
    }

    [Fact]
    public async Task GetUnlockSource_WhenExternalRequestFails_FallsBackToInnerProvider() {
        var fallback = Substitute.For<IUnlockSourceProvider>();
        var clientState = Substitute.For<IClientState>();
        var logger = Substitute.For<ILoggerService>();

        fallback.GetUnlockSource(9999).Returns("Fallback Value");
        clientState.ClientLanguage.Returns(ClientLanguage.French);

        using var httpClient = new HttpClient(new StubHttpMessageHandler(HttpStatusCode.ServiceUnavailable, string.Empty));
        using var provider = new FFXIVCollectUnlockSourceProvider(fallback, clientState, logger, httpClient);

        await provider.InitializationTask;

        Assert.Equal("Fallback Value", provider.GetUnlockSource(9999));
    }
}