// "Compartilhar resultado" (estilo Wordle): quadradinhos de acertos e erros, sem apelido,
// sem enunciados e sem respostas, mais o link do jogo. Ajuda o jogo a se espalhar por indicação.
import { h } from "./dom.js";
import { locale, sitePath, t } from "./i18n.js";

const SQUARES = { certo: "🟩", dica: "🟨", erro: "🟥" };
const dayFmt = new Intl.DateTimeFormat(locale(), { day: "2-digit", month: "2-digit", timeZone: "UTC" });

/** Link do jogo com a origem marcada (aparece no painel admin como "compartilhar"). */
export function shareUrl(campaign) {
  return `${location.origin}${sitePath("home")}?utm_source=compartilhar&utm_medium=app&utm_campaign=${encodeURIComponent(campaign)}`;
}

export function shareText(s) {
  const squares = s.marks.map((m) => SQUARES[m]).filter(Boolean).join("");
  const level = s.progress?.level ? `${s.progress.level.icon} ${s.progress.level.name}` : "";
  const subject = `${s.progress?.icon ?? ""} ${s.subjectName}`.trim();
  const score = t("{a} de {b}", { a: s.correct, b: s.total });

  if (s.mode === "diario") {
    const date = s.dailyDate ? ` ${dayFmt.format(new Date(`${s.dailyDate}T00:00:00Z`))}` : "";
    return [`🧭 Educa Game · ${t("Desafio do dia")}${date}`, [subject, level].filter(Boolean).join(" · "), `${squares} ${score}`, `${t("Consegue fazer melhor?")} ${shareUrl("desafio-do-dia")}`].join("\n");
  }
  if (s.mode === "guardiao") {
    return [
      `🧭 Educa Game · 🏆 ${t("Venci o Guardião!")}`,
      `${subject} · ${t("agora no nível {nivel}", { nivel: s.resultLevel ? `${s.resultLevel.icon} ${s.resultLevel.name}` : level })}`,
      `${squares} ${score}`,
      `${t("Jogue também:")} ${shareUrl("guardiao")}`,
    ].join("\n");
  }
  if (s.mode === "relogio" && s.timeAttack) {
    return [
      `🧭 Educa Game · ⏱️ ${t("Contra o relógio")}`,
      `${s.game?.name ?? subject}: ${t("{n} acertos em {s} segundos", { n: s.timeAttack.score, s: s.timeAttack.seconds })}${s.timeAttack.newRecord ? ` · ${t("🏆 novo recorde!")}` : ""}`,
      `${t("Consegue bater?")} ${shareUrl("contra-o-relogio")}`,
    ].join("\n");
  }
  const stars = "★".repeat(s.stars) + "☆".repeat(3 - s.stars);
  return [`🧭 Educa Game · ${subject}`, `${s.stage?.name ?? t("Etapa")}: ${stars} (${score})`, squares, `${t("Jogue também:")} ${shareUrl("etapa")}`].join("\n");
}

/** Vale a pena compartilhar? (resultado bom e sessão terminada) */
export function canShare(s) {
  if (!s.finished || !s.marks?.length) return false;
  if (s.mode === "diario") return true;
  if (s.mode === "guardiao") return Boolean(s.guardianPassed);
  if (s.mode === "etapa") return s.stars > 0;
  if (s.mode === "relogio") return s.correct > 0;
  return false;
}

export function shareBox(s) {
  return sharePanel(shareText(s), t("Não aparece seu apelido nem as respostas, só os acertos."));
}

/** Link de um desafio entre amigos (abre direto na página do desafio, com a origem marcada). */
export function duelUrl(code) {
  return `${location.origin}/jogar?utm_source=compartilhar&utm_medium=app&utm_campaign=duelo#/desafio/${code}`;
}

/** Texto do convite para um desafio. Com resultado (correct/marks), mostra os quadradinhos de quem convida. */
export function duelShareText({ code, game, icon, total, correct = null, marks = [] }) {
  const squares = marks.map((m) => SQUARES[m]).filter(Boolean).join("");
  return [
    `🧭 Educa Game · ⚔️ ${t("Desafio entre amigos")}`,
    `${icon} ${game} · ${t("{n} desafios", { n: total })}`,
    correct === null ? null : `${squares} ${t("{a} de {b}", { a: correct, b: total })}`,
    `${correct === null ? t("Topa o desafio?") : t("Consegue me vencer?")} ${duelUrl(code)}`,
  ]
    .filter(Boolean)
    .join("\n");
}

export function duelShareBox(params) {
  return sharePanel(duelShareText(params), t("Quem abrir o link joga os mesmos desafios e vê seu apelido e avatar no placar, nunca as suas respostas."));
}

/** Prévia do texto, botão de compartilhar (ou copiar) e WhatsApp como alternativa. */
function sharePanel(text, note) {
  const status = h("p", { class: "muted small share-status", role: "status" });
  const whatsapp = h("a", { class: "btn btn-small", href: `https://wa.me/?text=${encodeURIComponent(text)}`, target: "_blank", rel: "noopener noreferrer", hidden: true }, t("Enviar no WhatsApp"));
  const button = h("button", { type: "button", class: "btn btn-primary btn-small" }, t("📤 Compartilhar resultado"));

  button.addEventListener("click", async () => {
    if (navigator.share) {
      try {
        await navigator.share({ text });
        status.textContent = t("Obrigado por compartilhar!");
        return;
      } catch (err) {
        if (err?.name === "AbortError") return; // a pessoa fechou a janela de compartilhar
      }
    }
    try {
      await navigator.clipboard.writeText(text);
      status.textContent = t("Copiado! Cole no WhatsApp, Instagram ou onde quiser.");
    } catch {
      status.textContent = t("Não deu para copiar automaticamente. Use o botão do WhatsApp.");
    }
    whatsapp.hidden = false;
  });

  return h(
    "div",
    { class: "share-box" },
    h("pre", { class: "share-preview", "aria-label": t("Prévia do texto que será compartilhado") }, text),
    h("p", { class: "muted small" }, note),
    h("div", { class: "actions" }, button, whatsapp),
    status,
  );
}
