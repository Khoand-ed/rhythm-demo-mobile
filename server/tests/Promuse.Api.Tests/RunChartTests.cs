using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Promuse.Api.Runs;
using Promuse.Contracts;
using Promuse.Contracts.Auth;
using Promuse.Contracts.Players;
using Promuse.Contracts.Runs;

namespace Promuse.Api.Tests;

/// <summary>A run on another chart than the server's is refused while it still costs nothing.</summary>
[Collection(ApiCollection.Name)]
public class RunChartTests(PromuseApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    private async Task<HttpResponseMessage> StartAsync(AuthSession player, string? chart)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/runs")
        {
            Content = JsonContent.Create(new StartRunRequest(Played.Stage, Played.Operator, ChartSha256: chart)),
        };
        request.Headers.Authorization = new("Bearer", player.Tokens.AccessToken);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await _client.SendAsync(request);
    }

    private async Task<int> StaminaAsync(AuthSession player)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/v1/players/me");
        request.Headers.Authorization = new("Bearer", player.Tokens.AccessToken);
        return (await (await _client.SendAsync(request)).Content.ReadFromJsonAsync<PlayerState>())!.Stamina.Current;
    }

    [Fact]
    public async Task AnotherChart_IsRefused_AndNothingIsCharged()
    {
        AuthSession player = await PlayerAsync();
        int before = await StaminaAsync(player);

        HttpResponseMessage response = await StartAsync(player, new string('0', 64));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ErrorCodes.ContentOutdated, (await response.Content.ReadFromJsonAsync<ApiProblem>())!.Code);
        Assert.Equal(before, await StaminaAsync(player));
    }

    [Fact]
    public async Task TheServersOwnChart_AndABuildThatDoesNotSay_AreLetThrough()
    {
        AuthSession player = await PlayerAsync();
        string mine = factory.Services.GetRequiredService<GameData>().ChartHashes[Played.Stage];

        Assert.True((await StartAsync(player, mine)).IsSuccessStatusCode);
        Assert.True((await StartAsync(player, null)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task AHashThatIsNotOne_IsAValidationError()
    {
        HttpResponseMessage response = await StartAsync(await PlayerAsync(), "abc");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    private async Task<AuthSession> PlayerAsync()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/guest")
        {
            Content = JsonContent.Create(new GuestSignInRequest(Guid.NewGuid().ToString("N"))),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        HttpResponseMessage response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthSession>())!;
    }
}
