// Menu de jogos: cada habilidade do currículo é um jogo que dá para escolher e jogar a qualquer hora
// (ex.: "hoje só quero Sudoku"), fora da trilha do mapa. Filtros por tópico, A–Z e busca.
import { api } from "../api.js";
import { errorMessage, h } from "../dom.js";
import { getPrefs, setPrefs } from "../prefs.js";
import { store } from "../store.js";
import { levelBadge, playPath, statusChip } from "./shared.js";
import { t } from "../i18n.js";

/** Ícone de cada jogo (pelo slug da habilidade). Sem ícone, usa o do tópico. */
const GAME_ICONS = {
  // Matemática
  "contagem-comparacao": "🐥",
  "dezenas-unidades": "🧮",
  "adicao-ate-100": "➕",
  "subtracao-ate-100": "➖",
  "multiplicacao-grupos": "🍎",
  "dinheiro-e-horas": "🕰️",
  "tabuada-completa": "✖️",
  divisao: "➗",
  expressoes: "🧾",
  "fracoes-basicas": "🍕",
  "decimais-porcentagem": "💯",
  "perimetro-area": "📐",
  "numeros-inteiros": "🌡️",
  "potencias-raizes": "🚀",
  "mmc-mdc": "🔗",
  "fracoes-operacoes": "🥧",
  "proporcao-porcentagem": "🛒",
  "equacoes-1-grau": "❓",
  "sistemas-equacoes": "🔐",
  "equacoes-2-grau": "🏹",
  "juros-porcentagem": "💰",
  "geometria-pitagoras": "📏",
  combinatoria: "🎲",
  // Lógica
  "padroes-visuais": "🔷",
  "sequencias-simples": "🪜",
  "qual-e-diferente": "🔍",
  "maior-menor-igual": "🐊",
  "sequencias-compostas": "🌀",
  "grades-numericas": "🔢",
  "verdadeiro-ou-falso": "✅",
  balancas: "⚖️",
  "tabelas-logicas": "🗂️",
  "sudoku-6x6": "🧱",
  proposicoes: "💬",
  conjuntos: "⭕",
  "enigmas-simbolos": "🔣",
  "quem-e-quem": "🕵️",
  "tabelas-verdade": "📋",
  "cavaleiros-mentirosos": "🛡️",
  "pensamento-computacional": "💻",
  "desafios-olimpicos": "🏅",
  // Matemática do dia a dia
  "compras-e-troco": "🧺",
  "tabelas-e-graficos": "📊",
  "porcentagem-no-dia-a-dia": "🏷️",
  "media-mediana-moda": "📈",
  "compras-inteligentes": "🥫",
  probabilidade: "🪙",
  "financas-pessoais": "🐷",
  "probabilidade-combinada": "🌦️",
};

export function gameIcon(slug, fallback = "🎮") {
  return GAME_ICONS[slug] ?? fallback;
}

/** Para a busca: minúsculas e sem acentos ("Lógica" acha "logica"). */
const fold = (text) => text.normalize("NFD").replace(/\p{Diacritic}/gu, "").toLowerCase();

const RECENT_MAX = 10;

export async function gamesPage() {
  const profile = store.profile;
  const [data, duels] = await Promise.all([api.games(profile.id), api.myDuels(profile.id).catch(() => [])]);
  const subjects = new Map(data.subjects.map((s) => [s.slug, s]));
  const error = h("p", { class: "form-error", role: "alert", hidden: true });

  let filter = "todos"; // "todos" | slug do tópico | "az"
  let query = "";
  // Modo de jogo ao tocar num jogo: "" (jogo livre), "duelo" (desafio entre amigos, com link para mandar)
  // ou "relogio" (contra o relógio: só os jogos que têm esse modo ficam liberados).
  let mode = "";

  const play = async (game, card) => {
    card.disabled = true;
    card.classList.add("is-loading");
    error.hidden = true;
    try {
      const start = { duelo: api.startDuel, relogio: api.startTimeAttack }[mode] ?? api.startGame;
      const session = await start(profile.id, game.subjectSlug, game.slug);
      location.hash = playPath(session);
    } catch (err) {
      error.textContent = errorMessage(err);
      error.hidden = false;
      error.scrollIntoView({ behavior: "smooth", block: "center" });
      card.disabled = false;
      card.classList.remove("is-loading");
    }
  };

  const card = (game) => {
    const subject = subjects.get(game.subjectSlug);
    const stats = getPrefs().gameStats;
    const clock = mode === "relogio";
    const noClock = clock && !game.timeAttack;
    const label = [
      game.name,
      subject?.name,
      game.level.name,
      stats && game.attempts > 0 ? t("{p}% dominado", { p: game.percent }) : null,
      clock && game.timeAttackBest !== null ? t("Recorde: {n} acertos", { n: game.timeAttackBest }) : null,
      noClock ? t("Sem contra o relógio") : null,
    ]
      .filter(Boolean)
      .join(". ");
    const el = h(
      "button",
      { type: "button", class: "game-card", dataset: { subject: game.subjectSlug }, "aria-label": label, title: game.description, disabled: noClock },
      h("span", { class: "game-art", "aria-hidden": "true" }, h("span", { class: "game-icon" }, gameIcon(game.slug, subject?.icon))),
      h(
        "span",
        { class: "game-info" },
        h("strong", { class: "game-name" }, game.name),
        h("span", { class: "game-desc" }, game.description),
        h(
          "span",
          { class: "game-meta" },
          levelBadge(game.level),
          stats && game.attempts > 0 ? statusChip(game.status) : null,
          clock && game.timeAttack ? h("span", { class: "record-chip" }, game.timeAttackBest !== null ? t("🏆 Recorde: {n}", { n: game.timeAttackBest }) : t("⏱️ Sem recorde ainda")) : null,
          noClock ? h("span", { class: "muted small" }, t("Pede calma: sem relógio")) : null,
        ),
        stats
          ? h(
              "span",
              { class: "game-stats" },
              h("progress-bar", { value: String(game.percent), level: game.level.slug, label: t("{p}% dominado", { p: game.percent }) }),
              h(
                "span",
                { class: "muted small" },
                game.attempts > 0 ? t("{a} de {b} certas", { a: game.correct, b: game.attempts }) : t("Ainda não jogado"),
              ),
            )
          : null,
      ),
    );
    el.addEventListener("click", () => play(game, el));
    return el;
  };

  /** Fileira com rolagem lateral (como numa loja de jogos). */
  const row = (title, games, { id } = {}) =>
    games.length
      ? h(
          "section",
          { class: "game-row", "aria-labelledby": id },
          h("h2", { id, class: "game-row-title" }, title),
          h("div", { class: "game-scroller" }, games.map(card)),
        )
      : null;

  const grid = (games) => h("div", { class: "game-grid" }, games.map(card));

  const recent = () =>
    data.games
      .filter((g) => g.lastPlayedAt && (filter === "todos" || filter === g.subjectSlug))
      .sort((a, b) => b.lastPlayedAt.localeCompare(a.lastPlayedAt))
      .slice(0, RECENT_MAX);

  /** Uma fileira por nível de cada tópico, na ordem do currículo. */
  const byLevel = (subjectSlug, withSubjectName) => {
    const games = data.games.filter((g) => g.subjectSlug === subjectSlug);
    const levels = [...new Map(games.map((g) => [g.level.slug, g.level])).values()];
    const subject = subjects.get(subjectSlug);
    return levels.map((level) =>
      row(
        withSubjectName ? `${subject.icon} ${subject.name} · ${level.icon} ${level.name}` : `${level.icon} ${level.name}`,
        games.filter((g) => g.level.slug === level.slug),
        { id: `jogos-${subjectSlug}-${level.slug}` },
      ),
    );
  };

  const content = h("div", { class: "games-content" });

  const render = () => {
    const q = fold(query.trim());
    if (q) {
      const found = data.games.filter((g) => fold(`${g.name} ${g.description}`).includes(q));
      content.replaceChildren(
        found.length
          ? h("section", { class: "game-row" }, h("h2", { class: "game-row-title" }, t("Resultados da busca")), grid(found))
          : h("p", { class: "muted center games-empty" }, t("Nenhum jogo encontrado. Tente outra palavra.")),
      );
      return;
    }
    if (filter === "az") {
      const sorted = [...data.games].sort((a, b) => a.name.localeCompare(b.name));
      content.replaceChildren(grid(sorted));
      return;
    }
    if (filter === "todos") {
      content.replaceChildren(
        ...[
          row(t("🔁 Jogue de novo"), recent(), { id: "jogos-recentes" }),
          row(t("⭐ No seu nível"), data.games.filter((g) => g.currentLevel), { id: "jogos-nivel" }),
          ...data.subjects.flatMap((s) => byLevel(s.slug, true)),
        ].filter(Boolean),
      );
      return;
    }
    content.replaceChildren(...[row(t("🔁 Jogue de novo"), recent(), { id: "jogos-recentes" }), ...byLevel(filter, false)].filter(Boolean));
  };

  // ---------- Filtros ----------
  const chipDefs = [{ id: "todos", label: t("Todos") }, ...data.subjects.map((s) => ({ id: s.slug, label: `${s.icon} ${s.name}` })), { id: "az", label: t("A–Z") }];
  const chips = chipDefs.map((c) => {
    const chip = h("button", { type: "button", class: "filter-chip", "aria-pressed": String(c.id === filter) }, c.label);
    chip.addEventListener("click", () => {
      filter = c.id;
      chips.forEach((other, i) => other.setAttribute("aria-pressed", String(chipDefs[i].id === filter)));
      render();
    });
    return chip;
  });

  const search = h("input", {
    type: "search",
    class: "games-search",
    placeholder: t("Buscar um jogo (ex.: sudoku, frações)"),
    "aria-label": t("Buscar um jogo"),
    autocomplete: "off",
    enterkeyhint: "search",
  });
  search.addEventListener("input", () => {
    query = search.value;
    render();
  });

  const statsToggle = h(
    "label",
    { class: "games-stats-toggle" },
    h("span", {}, t("Mostrar estatísticas")),
    h("input", {
      type: "checkbox",
      role: "switch",
      class: "switch",
      checked: getPrefs().gameStats,
      onChange: (e) => {
        setPrefs({ gameStats: e.target.checked });
        render();
      },
    }),
  );

  // ---------- Modos: desafio entre amigos e contra o relógio ----------
  const modeHints = {
    duelo: t("⚔️ Escolha o jogo do desafio. Você joga primeiro e depois manda o link: quem abrir joga os mesmos desafios."),
    relogio: t("⏱️ Escolha um jogo: você tem {n} segundos para acertar o máximo que conseguir. Bata o seu recorde!", { n: data.timeAttackSeconds }),
  };
  const modeHint = h("p", { class: "challenge-hint", role: "status", hidden: true });
  const modeButtons = {
    duelo: { on: t("⚔️ Desafiar amigos"), off: t("✕ Cancelar desafio") },
    relogio: { on: t("⏱️ Contra o relógio"), off: t("✕ Sair do contra o relógio") },
  };
  const modeBtn = (id) => {
    const btn = h("button", { type: "button", class: `btn btn-small mode-toggle mode-toggle-${id}`, "aria-pressed": "false" }, modeButtons[id].on);
    btn.addEventListener("click", () => setMode(mode === id ? "" : id));
    return btn;
  };
  const challengeBtn = modeBtn("duelo");
  const clockBtn = modeBtn("relogio");
  const setMode = (next) => {
    mode = next;
    for (const [id, btn] of [["duelo", challengeBtn], ["relogio", clockBtn]]) {
      btn.setAttribute("aria-pressed", String(mode === id));
      btn.textContent = mode === id ? modeButtons[id].off : modeButtons[id].on;
    }
    modeHint.textContent = modeHints[mode] ?? "";
    modeHint.dataset.mode = mode;
    modeHint.hidden = !mode;
    root.classList.toggle("is-challenging", mode === "duelo");
    root.classList.toggle("is-clock", mode === "relogio");
    render();
  };

  render();

  const root = h(
    "section",
    { class: "page games-page" },
    h(
      "header",
      { class: "games-head" },
      h("h1", {}, t("🎮 Jogos")),
      h("p", { class: "muted" }, t("Escolha um jogo e jogue quanto quiser. Cada partida tem {n} desafios, no seu ritmo.", { n: data.problemsPerGame })),
    ),
    search,
    h("div", { class: "games-toolbar" }, h("div", { class: "filter-chips", role: "group", "aria-label": t("Filtrar jogos") }, chips), clockBtn, challengeBtn, statsToggle),
    modeHint,
    error,
    duels.length ? myDuels(duels) : null,
    content,
  );
  return root;
}

/**
 * Link direto para um jogo (#/jogo/sudoku-6x6), usado pelo "Jogar agora" das páginas públicas de cada jogo
 * (/jogos/…): começa uma partida livre desse jogo e vai para ela. Sem conta ou sem perfil escolhido,
 * o guarda (main.js) passa antes por "Jogar agora" ou "Quem vai jogar?" e volta para cá.
 */
export async function gameLinkPage({ slug }) {
  const profile = store.profile;
  const data = await api.games(profile.id);
  const game = data.games.find((g) => g.slug === slug);
  if (!game) {
    location.replace("#/jogos");
    return h("section", { class: "page" });
  }
  try {
    const session = await api.startGame(profile.id, game.subjectSlug, game.slug);
    // replace: o "voltar" do navegador não passa de novo por aqui (começaria outra partida).
    location.replace(playPath(session));
    return h("section", { class: "page" }, h("p", { class: "muted center" }, t("Abrindo o jogo…")));
  } catch (err) {
    return h(
      "section",
      { class: "page center" },
      h("h1", {}, `${gameIcon(game.slug)} ${game.name}`),
      h("p", { class: "form-error", role: "alert" }, errorMessage(err)),
      h("a", { href: "#/jogos", class: "btn btn-primary" }, t("Ver todos os jogos")),
    );
  }
}

/** "Seus desafios": os desafios recentes com a posição no placar. */
function myDuels(duels) {
  return h(
    "section",
    { class: "game-row", "aria-labelledby": "jogos-desafios" },
    h("h2", { id: "jogos-desafios", class: "game-row-title" }, t("⚔️ Seus desafios")),
    h(
      "div",
      { class: "game-scroller" },
      duels.map((d) =>
        h(
          "a",
          { href: `#/desafio/${d.code}`, class: "duel-card" },
          h("span", { class: "duel-card-icon", "aria-hidden": "true" }, gameIcon(d.game.slug, d.game.subjectIcon)),
          h(
            "span",
            { class: "duel-card-info" },
            h("strong", {}, d.game.name),
            h("span", { class: "muted small" }, d.players === 1 ? t("Só você até agora") : t("{n} jogadores", { n: d.players })),
            h(
              "span",
              { class: "small" },
              d.finished ? (d.rank === 1 && d.players > 1 ? t("🥇 Você está na frente") : t("Você: {n}º lugar", { n: d.rank })) : t("▶️ Termine sua partida"),
              d.open ? null : ` · ${t("encerrado")}`,
            ),
          ),
        ),
      ),
    ),
  );
}
