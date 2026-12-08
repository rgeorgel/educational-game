using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EduGame.Infrastructure;
using EduGame.Problems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EduGame.Api.Tests;

/// <summary>Desafio entre amigos: os mesmos problemas para todos que abrem o link, e um placar.</summary>
[Collection(ApiCollection.Name)]
public class DuelTests(ApiFactory factory)
{
    private async Task<(HttpClient Client, Guid ProfileId)> NewPlayerAsync(string nickname = "Luna")
    {
        var client = factory.CreateClient();
        var email = $"duelo-{Guid.NewGuid():N}@exemplo.com";
        var reg = await client.PostAsJsonAsync("/api/auth/register", new { email, password = "senha-segura-123", acceptTerms = true, nickname, avatar = "🦊" });
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        var me = await reg.Content.ReadFromJsonAsync<JsonElement>();
        return (client, me.GetProperty("profiles")[0].GetProperty("id").GetGuid());
    }

    private async Task<(HttpClient Client, Guid ProfileId)> NewGuestAsync(string nickname = "Pipoca")
    {
        var client = factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/guest", new { nickname, avatar = "🐼" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var me = await res.Content.ReadFromJsonAsync<JsonElement>();
        return (client, me.GetProperty("profiles")[0].GetProperty("id").GetGuid());
    }

    private async Task<string> CorrectAnswerAsync(Guid problemId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.SessionProblems.AsNoTracking().SingleAsync(p => p.Id == problemId)).Content.Answer;
    }

    private async Task<(string Code, Guid SessionId)> CreateDuelAsync(HttpClient client, Guid profileId, string subject = "matematica", string skill = "adicao-ate-100")
    {
        var res = await client.PostAsync($"/api/profiles/{profileId}/subjects/{subject}/games/{skill}/duel", null);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("duelo", body.GetProperty("mode").GetString());
        Assert.Equal(8, body.GetProperty("total").GetInt32());
        return (body.GetProperty("code").GetString()!, body.GetProperty("sessionId").GetGuid());
    }

    /// <summary>Joga a partida inteira; acerta os problemas em que <paramref name="correct"/> devolve true. Devolve os enunciados.</summary>
    private async Task<List<string>> PlayAsync(HttpClient client, Guid sessionId, Func<int, bool> correct)
    {
        var prompts = new List<string>();
        for (var i = 0; ; i++)
        {
            var next = await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{sessionId}/next");
            if (next.GetProperty("done").GetBoolean()) return prompts;
            var problem = next.GetProperty("problem");
            Assert.Equal("duelo", problem.GetProperty("mode").GetString());
            prompts.Add(problem.GetProperty("prompt").GetString()!);
            var id = problem.GetProperty("id").GetGuid();
            var answer = correct(i) ? await CorrectAnswerAsync(id) : "resposta-errada-123";
            var res = await client.PostAsJsonAsync($"/api/sessions/{sessionId}/problems/{id}/answer", new { answer });
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }
    }

    private static async Task<Guid> JoinAsync(HttpClient client, Guid profileId, string code)
    {
        var res = await client.PostAsync($"/api/profiles/{profileId}/duels/{code}", null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sessionId").GetGuid();
    }

    [Fact]
    public async Task Everyone_gets_the_same_problems_and_a_shared_scoreboard()
    {
        var (luna, lunaProfile) = await NewPlayerAsync("Luna");
        var (code, lunaSession) = await CreateDuelAsync(luna, lunaProfile);
        Assert.Matches("^[A-Z2-9]{8}$", code);
        var lunaPrompts = await PlayAsync(luna, lunaSession, i => i != 3); // 7 de 8

        // Quem recebe o link vê o desafio sem estar logado, mas sem o placar com apelidos.
        var anonymous = factory.CreateClient();
        var page = await anonymous.GetFromJsonAsync<JsonElement>($"/api/duels/{code}");
        Assert.Equal("Luna", page.GetProperty("creator").GetProperty("nickname").GetString());
        Assert.Equal("adicao-ate-100", page.GetProperty("game").GetProperty("slug").GetString());
        Assert.Equal(7, page.GetProperty("creatorResult").GetProperty("correct").GetInt32());
        Assert.True(page.GetProperty("open").GetBoolean());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("standings").ValueKind);
        Assert.Equal(0, page.GetProperty("mine").GetArrayLength());

        // Um convidado aceita (o código vale em minúsculas também) e recebe exatamente os mesmos problemas.
        var (rui, ruiProfile) = await NewGuestAsync("Rui");
        var ruiSession = await JoinAsync(rui, ruiProfile, code.ToLowerInvariant());
        var ruiPrompts = await PlayAsync(rui, ruiSession, _ => true); // 8 de 8
        Assert.Equal(lunaPrompts, ruiPrompts);

        // Chegar por um desafio não conta como começar a trilha: o convidado ainda pode fazer o nivelamento.
        var map = await rui.GetFromJsonAsync<JsonElement>($"/api/profiles/{ruiProfile}/subjects/matematica/map");
        Assert.True(map.GetProperty("progress").GetProperty("placementAvailable").GetBoolean());

        var board = await rui.GetFromJsonAsync<JsonElement>($"/api/duels/{code}");
        Assert.Equal(2, board.GetProperty("players").GetInt32());
        var standings = board.GetProperty("standings").EnumerateArray().ToList();
        Assert.Equal(2, standings.Count);
        Assert.Equal("Rui", standings[0].GetProperty("player").GetProperty("nickname").GetString());
        Assert.Equal(1, standings[0].GetProperty("rank").GetInt32());
        Assert.True(standings[0].GetProperty("isMine").GetBoolean());
        Assert.Equal(8, standings[0].GetProperty("correct").GetInt32());
        Assert.True(standings[1].GetProperty("isCreator").GetBoolean());
        Assert.Equal(2, standings[1].GetProperty("rank").GetInt32());
        Assert.Equal("erro", standings[1].GetProperty("marks")[3].GetString());

        // O resultado da partida aponta para o desafio.
        var summary = await rui.GetFromJsonAsync<JsonElement>($"/api/sessions/{ruiSession}/summary");
        Assert.Equal("duelo", summary.GetProperty("mode").GetString());
        Assert.Equal(code, summary.GetProperty("duelCode").GetString());
        Assert.Equal("adicao-ate-100", summary.GetProperty("game").GetProperty("slug").GetString());

        // "Seus desafios" de quem criou.
        var mine = await luna.GetFromJsonAsync<JsonElement>($"/api/profiles/{lunaProfile}/duels");
        var entry = mine.EnumerateArray().Single();
        Assert.Equal(code, entry.GetProperty("code").GetString());
        Assert.True(entry.GetProperty("isCreator").GetBoolean());
        Assert.Equal(2, entry.GetProperty("players").GetInt32());
        Assert.Equal(2, entry.GetProperty("rank").GetInt32());
    }

    [Fact]
    public async Task Each_profile_plays_a_duel_once_and_can_resume_it()
    {
        var (luna, lunaProfile) = await NewPlayerAsync();
        var (code, lunaSession) = await CreateDuelAsync(luna, lunaProfile);

        // Quem criou já está jogando: aceitar de novo continua a mesma partida.
        Assert.Equal(lunaSession, await JoinAsync(luna, lunaProfile, code));
        await PlayAsync(luna, lunaSession, _ => true);

        var again = await luna.PostAsync($"/api/profiles/{lunaProfile}/duels/{code}", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Expired_or_unknown_duels_cannot_be_joined()
    {
        var (luna, lunaProfile) = await NewPlayerAsync();
        var (code, _) = await CreateDuelAsync(luna, lunaProfile);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Duels.Where(d => d.Code == code).ExecuteUpdateAsync(d => d.SetProperty(x => x.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        var (rui, ruiProfile) = await NewGuestAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await rui.PostAsync($"/api/profiles/{ruiProfile}/duels/{code}", null)).StatusCode);
        Assert.False((await rui.GetFromJsonAsync<JsonElement>($"/api/duels/{code}")).GetProperty("open").GetBoolean());

        Assert.Equal(HttpStatusCode.NotFound, (await rui.PostAsync($"/api/profiles/{ruiProfile}/duels/NAOEXISTE", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await rui.GetAsync("/api/duels/NAOEXISTE")).StatusCode);

        // Só dá para jogar com um perfil próprio.
        Assert.Equal(HttpStatusCode.NotFound, (await rui.PostAsync($"/api/profiles/{lunaProfile}/duels/{code}", null)).StatusCode);
    }

    [Fact]
    public async Task Duels_work_with_handwritten_problems_and_in_other_languages()
    {
        var (luna, lunaProfile) = await NewPlayerAsync();
        var (code, lunaSession) = await CreateDuelAsync(luna, lunaProfile, "logica", "desafios-olimpicos");
        await PlayAsync(luna, lunaSession, _ => true);

        // Quem joga em inglês recebe os mesmos problemas (mesmas receitas), traduzidos.
        var (rui, ruiProfile) = await NewGuestAsync();
        rui.DefaultRequestHeaders.Add("X-Lang", "en");
        var ruiSession = await JoinAsync(rui, ruiProfile, code);
        await PlayAsync(rui, ruiSession, _ => true);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var recipes = async (Guid s) => await db.SessionProblems.AsNoTracking().Where(p => p.SessionId == s).OrderBy(p => p.Order)
            .Select(p => new { p.GeneratorKey, p.Seed }).ToListAsync();
        var lunaRecipes = await recipes(lunaSession);
        Assert.Equal(lunaRecipes, await recipes(ruiSession));
        Assert.All(lunaRecipes, r => Assert.Equal(ProblemFactory.CuratedKey, r.GeneratorKey));
        Assert.Equal(lunaRecipes.Count, lunaRecipes.Select(r => r.Seed).Distinct().Count());
    }
}
