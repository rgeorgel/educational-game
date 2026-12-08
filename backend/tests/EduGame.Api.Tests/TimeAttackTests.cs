using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EduGame.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EduGame.Api.Tests;

/// <summary>Contra o relógio: 60 segundos para acertar o máximo de problemas de um jogo.</summary>
[Collection(ApiCollection.Name)]
public class TimeAttackTests(ApiFactory factory)
{
    private const string Game = "adicao-ate-100";

    private async Task<(HttpClient Client, Guid ProfileId)> NewPlayerAsync()
    {
        var client = factory.CreateClient();
        var email = $"relogio-{Guid.NewGuid():N}@exemplo.com";
        var reg = await client.PostAsJsonAsync("/api/auth/register", new { email, password = "senha-segura-123", acceptTerms = true });
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        var created = await client.PostAsJsonAsync("/api/profiles", new { nickname = "Luna", avatar = "🦊", schoolGrade = 3 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (client, (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
    }

    private async Task<string> CorrectAnswerAsync(Guid problemId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.SessionProblems.AsNoTracking().SingleAsync(p => p.Id == problemId)).Content.Answer;
    }

    /// <summary>Faz de conta que a partida começou há <paramref name="seconds"/> segundos.</summary>
    private async Task RewindAsync(Guid sessionId, int seconds)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.SessionProblems.Where(p => p.SessionId == sessionId)
            .ExecuteUpdateAsync(p => p.SetProperty(x => x.ServedAt, x => x.ServedAt.AddSeconds(-seconds)));
    }

    private static async Task<Guid> StartAsync(HttpClient client, Guid profileId)
    {
        var start = await client.PostAsync($"/api/profiles/{profileId}/subjects/matematica/games/{Game}/time-attack", null);
        Assert.Equal(HttpStatusCode.Created, start.StatusCode);
        var started = await start.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("relogio", started.GetProperty("mode").GetString());
        return started.GetProperty("sessionId").GetGuid();
    }

    /// <summary>Responde <paramref name="correct"/> problemas certos e <paramref name="wrong"/> errados.</summary>
    private async Task PlayAsync(HttpClient client, Guid sessionId, int correct, int wrong)
    {
        for (var i = 0; i < correct + wrong; i++)
        {
            var next = await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{sessionId}/next");
            Assert.False(next.GetProperty("done").GetBoolean());
            var problem = next.GetProperty("problem");
            var id = problem.GetProperty("id").GetGuid();
            var right = await CorrectAnswerAsync(id);
            var answer = i < correct ? right : (right == "999" ? "998" : "999");
            var res = await client.PostAsJsonAsync($"/api/sessions/{sessionId}/problems/{id}/answer", new { answer });
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }
    }

    [Fact]
    public async Task Menu_says_which_games_have_time_attack()
    {
        var (client, profileId) = await NewPlayerAsync();
        var res = await client.GetFromJsonAsync<JsonElement>($"/api/profiles/{profileId}/games");
        Assert.Equal(60, res.GetProperty("timeAttackSeconds").GetInt32());
        var games = res.GetProperty("games").EnumerateArray().ToDictionary(g => g.GetProperty("slug").GetString()!);

        Assert.True(games[Game].GetProperty("timeAttack").GetBoolean());
        Assert.Equal(JsonValueKind.Null, games[Game].GetProperty("timeAttackBest").ValueKind);
        // Sudoku pede calma: não tem contra o relógio.
        Assert.False(games["sudoku-6x6"].GetProperty("timeAttack").GetBoolean());

        var sudoku = await client.PostAsync($"/api/profiles/{profileId}/subjects/logica/games/sudoku-6x6/time-attack", null);
        Assert.Equal(HttpStatusCode.Forbidden, sudoku.StatusCode);
    }

    [Fact]
    public async Task Counts_correct_answers_until_time_runs_out_and_keeps_the_record()
    {
        var (client, profileId) = await NewPlayerAsync();
        var sessionId = await StartAsync(client, profileId);

        var first = (await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{sessionId}/next")).GetProperty("problem");
        Assert.Equal("relogio", first.GetProperty("mode").GetString());
        Assert.Equal(0, first.GetProperty("hintsTotal").GetInt32());
        Assert.InRange(first.GetProperty("secondsLeft").GetDouble(), 55, 60);
        var hint = await client.PostAsync($"/api/sessions/{sessionId}/problems/{first.GetProperty("id").GetGuid()}/hint", null);
        Assert.Equal(HttpStatusCode.Conflict, hint.StatusCode);

        await PlayAsync(client, sessionId, correct: 3, wrong: 1);

        // O tempo acaba: "próximo" fecha a partida.
        await RewindAsync(sessionId, 61);
        var done = await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{sessionId}/next");
        Assert.True(done.GetProperty("done").GetBoolean());

        var summary = await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{sessionId}/summary");
        Assert.True(summary.GetProperty("finished").GetBoolean());
        Assert.Equal(Game, summary.GetProperty("game").GetProperty("slug").GetString());
        var result = summary.GetProperty("timeAttack");
        Assert.Equal(60, result.GetProperty("seconds").GetInt32());
        Assert.Equal(3, result.GetProperty("score").GetInt32());
        // O problema servido e não respondido quando o tempo acabou não conta.
        Assert.Equal(4, result.GetProperty("answered").GetInt32());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("previousBest").ValueKind);
        Assert.True(result.GetProperty("newRecord").GetBoolean());
        Assert.Equal(3 * 3, summary.GetProperty("xpEarned").GetInt32());

        // Não mexe no domínio do jogo nem começa a trilha.
        var games = await client.GetFromJsonAsync<JsonElement>($"/api/profiles/{profileId}/games");
        var game = games.GetProperty("games").EnumerateArray().Single(g => g.GetProperty("slug").GetString() == Game);
        Assert.Equal(0, game.GetProperty("attempts").GetInt32());
        Assert.Equal(3, game.GetProperty("timeAttackBest").GetInt32());
        var map = await client.GetFromJsonAsync<JsonElement>($"/api/profiles/{profileId}/subjects/matematica/map");
        Assert.True(map.GetProperty("progress").GetProperty("placementAvailable").GetBoolean());

        // Segunda partida, pior: o recorde continua 3.
        var second = await StartAsync(client, profileId);
        await PlayAsync(client, second, correct: 1, wrong: 0);
        await RewindAsync(second, 61);
        await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{second}/next");
        var secondResult = (await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{second}/summary")).GetProperty("timeAttack");
        Assert.Equal(1, secondResult.GetProperty("score").GetInt32());
        Assert.Equal(3, secondResult.GetProperty("previousBest").GetInt32());
        Assert.False(secondResult.GetProperty("newRecord").GetBoolean());
    }

    [Fact]
    public async Task Answer_after_the_time_does_not_count()
    {
        var (client, profileId) = await NewPlayerAsync();
        var sessionId = await StartAsync(client, profileId);
        var problem = (await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{sessionId}/next")).GetProperty("problem");
        var id = problem.GetProperty("id").GetGuid();

        // Dentro da folga de rede (60 s + 2 s): ainda vale e fecha a partida.
        await RewindAsync(sessionId, 62);
        var inGrace = await client.PostAsJsonAsync($"/api/sessions/{sessionId}/problems/{id}/answer", new { answer = await CorrectAnswerAsync(id) });
        Assert.Equal(HttpStatusCode.OK, inGrace.StatusCode);
        var body = await inGrace.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("sessionFinished").GetBoolean());
        Assert.Equal(1, body.GetProperty("correctCount").GetInt32());

        // Bem depois do tempo: não conta.
        var late = await StartAsync(client, profileId);
        var lateProblem = (await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{late}/next")).GetProperty("problem");
        var lateId = lateProblem.GetProperty("id").GetGuid();
        await RewindAsync(late, 70);
        var res = await client.PostAsJsonAsync($"/api/sessions/{late}/problems/{lateId}/answer", new { answer = await CorrectAnswerAsync(lateId) });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        var summary = await client.GetFromJsonAsync<JsonElement>($"/api/sessions/{late}/summary");
        Assert.True(summary.GetProperty("finished").GetBoolean());
        Assert.Equal(0, summary.GetProperty("timeAttack").GetProperty("score").GetInt32());
        Assert.False(summary.GetProperty("timeAttack").GetProperty("newRecord").GetBoolean());
    }
}
