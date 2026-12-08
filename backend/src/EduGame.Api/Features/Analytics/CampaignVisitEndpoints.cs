using EduGame.Api.Common;
using EduGame.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace EduGame.Api.Features.Analytics;

/// <summary>
/// Conta quem chegou ao site por um link marcado (utm_*) ou vindo de outro site, mesmo que não jogue.
/// O navegador manda uma vez por campanha em cada aparelho (frontend/js/origin.js).
/// Só soma um contador por dia/canal/campanha: nada de IP, conta ou aparelho é guardado.
/// </summary>
public static class CampaignVisitEndpoints
{
    public static void MapCampaignVisits(this RouteGroupBuilder api)
    {
        api.MapPost("/visits", async (OriginRequest? req, HttpContext http, AppDbContext db, GameClock clock, CancellationToken ct) =>
        {
            var o = SignupOrigin.Resolve(req, http.Request.Host.Host);
            // Acesso direto (sem campanha nem site de origem) não diz nada sobre divulgação.
            if (o.Source == SignupOrigin.Direct) return Results.NoContent();

            var today = clock.Today;
            var medium = o.Medium ?? "";
            var campaign = o.Campaign ?? "";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO campaign_visits (date, source, medium, campaign, visits) VALUES ({today}, {o.Source}, {medium}, {campaign}, 1)
                ON CONFLICT (date, source, medium, campaign) DO UPDATE SET visits = campaign_visits.visits + 1
                """, ct);
            return Results.NoContent();
        })
        .RequireRateLimiting(RateLimits.Guest)
        .WithTags("Analytics");
    }
}
