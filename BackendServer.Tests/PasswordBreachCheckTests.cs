using System.Net;
using BackendServer.Services;

namespace BackendServer.Tests;

public class PasswordBreachCheckTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(42, true)]
    public async Task LooksUpOnlyTheHashPrefixAndIgnoresPadding(int count, bool expected)
    {
        using var client = new HttpClient(new RangeHandler(count))
        {
            BaseAddress = new Uri("https://api.pwnedpasswords.com/"),
        };
        Assert.Equal(expected, await new PasswordBreachCheck(client).IsBreachedAsync("password"));
    }

    private sealed class RangeHandler(int count) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.pwnedpasswords.com/range/5BAA6", request.RequestUri?.AbsoluteUri);
            Assert.Equal("true", Assert.Single(request.Headers.GetValues("Add-Padding")));
            Assert.Null(request.Content);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"1E4C9B93F3F0682250B6CF8331B7EE68FD8:{count}\r\n"),
            });
        }
    }
}
