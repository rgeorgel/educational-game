// Desafio entre amigos: a página do link. Quem recebe vê quem desafiou e em qual jogo, aceita
// (com a conta ou como convidado, sem cadastro) e joga os mesmos problemas. Depois, o placar.
import { api } from "../api.js";
import { errorMessage, formData, h } from "../dom.js";
import { navigate } from "../router.js";
import { store } from "../store.js";
import { t } from "../i18n.js";
import { duelShareBox } from "../share.js";
import { avatarPicker } from "./auth.js";
import { gameIcon } from "./games.js";
import { avatarView, levelBadge } from "./shared.js";

const SQUARES = { certo: "🟩", dica: "🟨", erro: "🟥" };
const MEDALS = { 1: "🥇", 2: "🥈", 3: "🥉" };

export async function duelPage({ code }) {
  let duel;
  try {
    duel = await api.duel(code);
  } catch (err) {
    if (err.status !== 404) throw err;
    return notFound(errorMessage(err));
  }

  const me = store.state.me;
  const profile = store.profile;
  const icon = gameIcon(duel.game.slug, duel.game.subjectIcon);
  const error = h("p", { class: "form-error", role: "alert", hidden: true });
  const showError = (msg) => {
    error.textContent = msg;
    error.hidden = false;
  };

  const entry = profile ? duel.mine.find((m) => m.profileId === profile.id) : null;
  const iAmCreator = Boolean(duel.standings?.some((s) => s.isCreator && s.isMine));
  // Resultado de um perfil desta conta que já terminou (pode ser outro perfil da casa, não o escolhido).
  const myStanding = duel.standings?.find((s) => s.isMine && s.finished);

  /** Aceita com um perfil desta conta e vai para a partida. */
  const accept = async (profileId, button) => {
    button.disabled = true;
    error.hidden = true;
    try {
      const session = await api.joinDuel(profileId, duel.code);
      location.hash = `#/jogar/${session.sessionId}`;
    } catch (err) {
      // Já jogou (409): recarrega para mostrar o placar.
      if (err.status === 409) return navigate(`/desafio/${duel.code}`, { replace: true });
      showError(errorMessage(err));
      button.disabled = false;
    }
  };

  // ---------- Cabeçalho: quem desafiou e em qual jogo ----------
  const title = iAmCreator ? t("Seu desafio") : t("{nome} desafiou você!", { nome: duel.creator.nickname });
  const head = h(
    "div",
    { class: "card center result duel-head" },
    h("p", { class: "duel-vs", "aria-hidden": "true" }, avatarView(duel.creator, "lg"), h("span", { class: "duel-swords" }, "⚔️"), h("span", { class: "result-icon" }, icon)),
    h("p", { class: "muted" }, t("⚔️ Desafio entre amigos")),
    h("h1", {}, title),
    h("p", { class: "duel-game" }, h("strong", {}, duel.game.name), " ", levelBadge(duel.game.level)),
    h("p", { class: "muted" }, t("{n} desafios, os mesmos para todo mundo. Ganha quem acertar mais; no empate, quem usou menos dicas e depois quem foi mais rápido.", { n: duel.problemCount })),
    duel.creatorResult.finished && !iAmCreator && !myStanding
      ? h("p", { class: "summary-score" }, t("{nome} acertou {a} de {b}.", { nome: duel.creator.nickname, a: duel.creatorResult.correct, b: duel.problemCount }), " ", h("strong", {}, t("Consegue fazer melhor?")))
      : null,
  );

  // ---------- O que dá para fazer agora ----------
  let action = null;
  if (entry?.finished) {
    action = null; // o placar abaixo já mostra o resultado
  } else if (entry) {
    action = h("div", { class: "actions" }, h("a", { href: `#/jogar/${entry.sessionId}`, class: "btn btn-primary btn-big" }, t("▶️ Continuar o desafio")));
  } else if (!duel.open) {
    action = h("p", { class: "muted center" }, t("Este desafio já terminou: cada link vale por 7 dias."));
  } else if (duel.full) {
    action = h("p", { class: "muted center" }, t("Este desafio já está lotado. Que tal criar um novo no menu de jogos?"));
  } else if (!me) {
    action = await guestForm(duel, accept, showError);
  } else if (!profile) {
    action = h(
      "div",
      { class: "stack" },
      h("h2", {}, t("Quem vai jogar?")),
      h(
        "div",
        { class: "actions" },
        me.profiles.map((p) => {
          const b = h("button", { type: "button", class: "btn" }, avatarView(p, "sm"), ` ${p.nickname}`);
          b.addEventListener("click", () => {
            store.setProfile(p.id);
            accept(p.id, b);
          });
          return b;
        }),
      ),
    );
  } else {
    const b = h("button", { type: "button", class: "btn btn-primary btn-big" }, t("⚔️ Aceitar o desafio"));
    b.addEventListener("click", () => accept(profile.id, b));
    action = h("div", { class: "actions" }, b);
  }

  return h(
    "section",
    { class: "page-narrow duel-page" },
    head,
    action ? h("div", { class: "card" }, action, error) : error,
    duel.standings ? h("section", { class: "card" }, h("h2", {}, t("🏆 Placar")), standingsList(duel.standings, duel.problemCount)) : null,
    myStanding || iAmCreator
      ? h(
          "section",
          { class: "card" },
          h("h2", {}, t("Chame mais gente")),
          duel.open
            ? duelShareBox({
                code: duel.code,
                game: duel.game.name,
                icon,
                total: duel.problemCount,
                correct: myStanding?.correct ?? null,
                marks: myStanding?.marks ?? [],
              })
            : h("p", { class: "muted" }, t("Este desafio já terminou: cada link vale por 7 dias.")),
        )
      : null,
    me ? h("div", { class: "actions" }, h("a", { href: "#/jogos", class: "btn" }, t("🎮 Outros jogos"))) : null,
  );
}

/** Sem conta neste aparelho: apelido e avatar e já joga como convidado (ou entra na conta). */
async function guestForm(duel, accept, showError) {
  const avatars = await api.avatars().catch(() => ["🦊", "🐼", "🐯", "🐸"]);
  const button = h("button", { type: "submit", class: "btn btn-primary btn-block btn-big" }, t("⚔️ Aceitar o desafio"));
  const form = h(
    "form",
    {
      class: "stack",
      novalidate: true,
      onSubmit: async (e) => {
        e.preventDefault();
        const data = formData(form);
        if (!data.nickname?.trim()) return showError(t("Escolha um apelido para começar."));
        button.disabled = true;
        try {
          const me = await api.startAsGuest(data.nickname.trim(), data.avatar);
          store.setMe(me);
          store.setProfile(me.profiles[0].id);
          await accept(me.profiles[0].id, button);
        } catch (err) {
          showError(errorMessage(err));
          button.disabled = false;
        }
      },
    },
    h("h2", {}, t("Bora jogar!")),
    h("label", { class: "field" }, h("span", {}, t("Como você quer ser chamado?")), h("input", { name: "nickname", maxlength: "20", autocomplete: "off", placeholder: t("Ex.: Luna"), required: true })),
    h("small", { class: "muted" }, t("Use um apelido, não o nome completo. Ele aparece no placar do desafio.")),
    avatarPicker(avatars),
    button,
  );
  const login = h("a", { href: "#/conta" }, t("Entrar na conta"));
  login.addEventListener("click", () => store.setReturnTo(`/desafio/${duel.code}`));
  return h("div", { class: "stack" }, form, h("p", { class: "muted small center" }, t("Já tem conta?"), " ", login));
}

/** Placar do desafio: posição, avatar, apelido, quadradinhos e acertos. */
export function standingsList(standings, total) {
  return h(
    "div",
    { class: "duel-board-wrap" },
    h(
      "ol",
      { class: "duel-board" },
      standings.map((s) => {
        const position = s.rank ? (MEDALS[s.rank] ?? t("{n}º", { n: s.rank })) : "⏳";
        const score = s.finished ? t("{a} de {b}", { a: s.correct, b: total }) : t("jogando… {a} de {b}", { a: s.answered, b: total });
        const extra = s.finished ? [formatTime(s.timeMs), s.hintsUsed ? t("💡 {n} dicas", { n: s.hintsUsed }) : null].filter(Boolean).join(" · ") : "";
        return h(
          "li",
          { class: `duel-row${s.isMine ? " is-mine" : ""}${s.finished ? "" : " is-playing"}` },
          h("span", { class: "duel-rank", "aria-hidden": "true" }, position),
          avatarView(s.player, "sm"),
          h(
            "span",
            { class: "duel-name" },
            h("strong", {}, s.player.nickname),
            s.isMine ? h("span", { class: "muted small" }, ` ${t("(você)")}`) : null,
            s.isCreator ? h("span", { class: "duel-tag" }, t("criou")) : null,
            h("span", { class: "duel-marks", "aria-hidden": "true" }, s.marks.map((m) => SQUARES[m]).join("")),
          ),
          h("span", { class: "duel-score" }, h("strong", {}, score), extra ? h("span", { class: "muted small" }, extra) : null),
          h("span", { class: "visually-hidden" }, s.rank ? t("Posição {n}.", { n: s.rank }) : t("Ainda jogando.")),
        );
      }),
    ),
  );
}

/** "42 s" ou "2 min 05 s". */
function formatTime(ms) {
  const total = Math.max(1, Math.round(ms / 1000));
  if (total < 60) return t("{s} s", { s: total });
  const m = Math.floor(total / 60);
  const s = String(total % 60).padStart(2, "0");
  return t("{m} min {s} s", { m, s });
}

function notFound(message) {
  return h(
    "section",
    { class: "card page-narrow center" },
    h("p", { class: "result-icon", "aria-hidden": "true" }, "🔍"),
    h("h1", {}, t("Desafio não encontrado")),
    h("p", { class: "muted" }, message),
    h("div", { class: "actions" }, h("a", { href: "#/", class: "btn btn-primary" }, t("Ir para o jogo"))),
  );
}
