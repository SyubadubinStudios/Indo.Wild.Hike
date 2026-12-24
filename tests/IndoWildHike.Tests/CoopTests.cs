using IndoWildHike.Networking;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Xunit;

namespace IndoWildHike.Tests;

/// <summary>Real clients against the real server, over the in-memory test host.</summary>
public sealed class CoopTests(WebApplicationFactory<Program> server) : IClassFixture<WebApplicationFactory<Program>>
{
    private CoopClient Client(string room, string name, string model = "arga") =>
        new(server.Server.BaseAddress.ToString(), room, name, model, server.Server.CreateHandler());

    [Fact]
    public async Task Hikers_see_each_other_and_share_discoveries()
    {
        await using var ani = Client("KABUT2", "Ani", "kirana");
        await using var budi = Client("KABUT2", "Budi");
        var a = await ani.ConnectAsync(TestContext.Current.CancellationToken);
        var b = await budi.ConnectAsync(TestContext.Current.CancellationToken);
        Assert.Equal(a.Seed, b.Seed);
        Assert.Equal(2, b.Hikers.Length);

        var heard = new TaskCompletionSource<(string, string)>();
        budi.FactShared += (fact, by) => heard.TrySetResult((fact, by));
        await ani.MoveAsync(-600, 64, 700, 1, 2, true);
        await ani.ShareFactAsync("bridge.fixed");
        Assert.Equal(("bridge.fixed", "Ani"), await heard.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        await Until(() => budi.Others.Any(h => h is { Name: "Ani", Model: "kirana", Lamp: true, X: < -599 }));
    }

    [Fact]
    public async Task The_server_refuses_invented_facts_and_teleports()
    {
        await using var cheat = Client("CHEAT2", "Cheat");
        await using var witness = Client("CHEAT2", "Witness");
        await cheat.ConnectAsync(TestContext.Current.CancellationToken);
        await witness.ConnectAsync(TestContext.Current.CancellationToken);
        var facts = new List<string>();
        witness.FactShared += (fact, _) => { lock (facts) facts.Add(fact); };
        var corrected = new TaskCompletionSource<float>();
        cheat.Corrected += (x, _, _) => corrected.TrySetResult(x);

        await cheat.ShareFactAsync("i.win");
        await cheat.ShareFactAsync("found.lenscap");
        await cheat.MoveAsync(-600, 64, 700, 0, 2, false);
        await Task.Delay(120, TestContext.Current.CancellationToken);
        await cheat.MoveAsync(690, 252, -650, 0, 2, false);
        Assert.InRange(await corrected.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken), -601, -580);
        await Until(() => { lock (facts) return facts.Count > 0; });
        Assert.Equal(["found.lenscap"], facts);
    }

    [Fact]
    public async Task A_fifth_hiker_and_a_bad_code_are_turned_away()
    {
        var party = Enumerable.Range(0, 4).Select(i => Client("PENUH4", $"H{i}")).ToArray();
        foreach (var hiker in party) await hiker.ConnectAsync(TestContext.Current.CancellationToken);
        await using var fifth = Client("PENUH4", "Late");
        await Assert.ThrowsAsync<HubException>(() => fifth.ConnectAsync(TestContext.Current.CancellationToken));
        await using var typo = Client("nope", "Typo");
        await Assert.ThrowsAsync<HubException>(() => typo.ConnectAsync(TestContext.Current.CancellationToken));
        foreach (var hiker in party) await hiker.DisposeAsync();
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }
}
