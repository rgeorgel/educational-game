namespace EduGame.Infrastructure.Analytics;

/// <summary>
/// Quantos aparelhos chegaram ao site por cada canal/campanha em cada dia (fuso do jogo),
/// mesmo sem jogar nem criar conta. Cada aparelho conta uma vez por campanha.
/// Só contagem agregada: não guarda IP, aparelho, conta nem horário exato.
/// Mostra no painel quantos cliques um link de divulgação trouxe, antes do "jogaram" e "criaram conta".
/// </summary>
public class CampaignVisit
{
    public DateOnly Date { get; set; }
    public string Source { get; set; } = "";

    /// <summary>utm_medium; vazio quando não veio.</summary>
    public string Medium { get; set; } = "";

    /// <summary>utm_campaign; vazio quando não veio.</summary>
    public string Campaign { get; set; } = "";

    public int Visits { get; set; }
}
