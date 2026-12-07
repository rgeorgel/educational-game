using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace EduGame.Api.Tests;

/// <summary>A conta é de quem joga: o cadastro com apelido e avatar já cria o perfil do dono.</summary>
[Collection(ApiCollection.Name)]
public class AccountOwnerTests(ApiFactory factory)
{
    private static string NewEmail() => $"dono-{Guid.NewGuid():N}@exemplo.com";

    [Fact]
    public async Task Register_with_nickname_creates_the_owner_profile_ready_to_play()
    {
        var client = factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/register", new { email = NewEmail(), password = "senha-segura-123", acceptTerms = true, nickname = "  Marta  ", avatar = "🦉" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var me = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(me.GetProperty("isGuest").GetBoolean());
        var profile = Assert.Single(me.GetProperty("profiles").EnumerateArray());
        Assert.Equal("Marta", profile.GetProperty("nickname").GetString());
        Assert.Equal("🦉", profile.GetProperty("avatar").GetString());

        // O mesmo perfil volta no /me e já dá para jogar.
        var again = await client.GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Equal(profile.GetProperty("id").GetGuid(), Assert.Single(again.GetProperty("profiles").EnumerateArray()).GetProperty("id").GetGuid());
        var map = await client.GetAsync($"/api/profiles/{profile.GetProperty("id").GetGuid()}/subjects/matematica/map");
        Assert.Equal(HttpStatusCode.OK, map.StatusCode);
    }

    [Fact]
    public async Task Register_without_nickname_still_works_and_starts_without_profiles()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { email = NewEmail(), password = "senha-segura-123", acceptTerms = true });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var me = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, me.GetProperty("profiles").GetArrayLength());
    }

    [Theory]
    [InlineData("A", "🦉")]          // apelido curto demais
    [InlineData("Marta", "🚀")]      // avatar fora da lista
    [InlineData("merda", "🦉")]      // palavra bloqueada
    public async Task Register_with_invalid_profile_data_creates_nothing(string nickname, string avatar)
    {
        var email = NewEmail();
        var client = factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/register", new { email, password = "senha-segura-123", acceptTerms = true, nickname, avatar });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        // Nada foi criado: o mesmo e-mail continua livre.
        var retry = await client.PostAsJsonAsync("/api/auth/register", new { email, password = "senha-segura-123", acceptTerms = true, nickname = "Marta", avatar = "🦉" });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }

    [Fact]
    public async Task Register_requires_the_age_and_terms_confirmation()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { email = NewEmail(), password = "senha-segura-123", acceptTerms = false, nickname = "Marta", avatar = "🦉" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("18 anos", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Owner_can_add_profiles_for_other_people_at_home()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/register", new { email = NewEmail(), password = "senha-segura-123", acceptTerms = true, nickname = "Marta", avatar = "👵" });

        var created = await client.PostAsJsonAsync("/api/profiles", new { nickname = "Teo", avatar = "🔭", schoolGrade = 4 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        // Avatares neutros (pessoas e símbolos) também valem.
        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Equal(["Marta", "Teo"], me.GetProperty("profiles").EnumerateArray().Select(p => p.GetProperty("nickname").GetString()));
        Assert.Equal(["👵", "🔭"], me.GetProperty("profiles").EnumerateArray().Select(p => p.GetProperty("avatar").GetString()));
    }
}
