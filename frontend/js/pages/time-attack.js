// Contra o relógio: 60 segundos para acertar o máximo de problemas de um jogo.
// O tempo é do servidor (conta a partir do primeiro problema servido); o cronômetro da tela se
// acerta com os segundos que a API manda em cada problema. Sem dicas e sem explicações: acertou ou
// errou, um instante de retorno e já vem o próximo.
import { api } from "../api.js";
import { errorMessage, h } from "../dom.js";
import { navigate } from "../router.js";
import { readOnlyFigure, renderAnswer } from "../problem-types/index.js";
import { loading } from "./shared.js";
import { readable } from "./session.js";
import { getPrefs } from "../prefs.js";
import { speak, voiceSupported } from "../voice.js";
import { floatText, reducedMotion } from "../effects.js";
import { t } from "../i18n.js";

/** Quanto tempo o retorno de certo/errado fica na tela antes do próximo problema. */
const CORRECT_PAUSE_MS = 250;
const WRONG_PAUSE_MS = 900;
// Ignora toques logo depois de um problema novo aparecer (o toque atrasado do anterior não vale como resposta).
const INPUT_GUARD_MS = 250;
const ENDING_SECONDS = 10;

const startedKey = (sessionId) => `edugame.relogio.${sessionId}`;

function markStarted(sessionId) {
  try {
    sessionStorage.setItem(startedKey(sessionId), "1");
  } catch {
    /* modo privado sem armazenamento: só mostra a introdução de novo */
  }
}

function wasStarted(sessionId) {
  try {
    return sessionStorage.getItem(startedKey(sessionId)) === "1";
  } catch {
    return false;
  }
}

export async function timeAttackPage({ sessionId }) {
  let deadline = null; // performance.now() em que o tempo acaba
  let total = 60;
  let score = 0;
  let current = null; // { answer, settling, busy }
  let ended = false;
  let tick = null;

  const bar = h("span", { class: "ta-bar-fill" });
  const clock = h("span", { class: "ta-clock", role: "timer", "aria-label": t("Tempo restante") }, "60");
  const scoreTag = h("span", { class: "ta-score", "aria-label": t("Acertos") }, "✅ 0");
  const body = h("div", { class: "play-body" });
  const live = h("div", { class: "visually-hidden", "aria-live": "polite" });

  const top = h(
    "header",
    { class: "play-top ta-top" },
    h("a", { href: "#/jogos", class: "btn btn-ghost btn-icon", "aria-label": t("Sair da partida"), onClick: exit }, "✕"),
    h("span", { class: "ta-bar", "aria-hidden": "true" }, bar),
    clock,
    scoreTag,
  );
  const root = h("section", { class: "play time-attack" }, top, body, live);

  function exit(e) {
    e.preventDefault();
    stopClock();
    navigate("/jogos");
  }

  // ---------- Cronômetro ----------

  function secondsLeft() {
    return deadline === null ? total : Math.max(0, (deadline - performance.now()) / 1000);
  }

  function renderClock() {
    const left = secondsLeft();
    const shown = Math.ceil(left);
    if (clock.textContent !== String(shown)) {
      clock.textContent = String(shown);
      if (shown === ENDING_SECONDS || shown === 30) live.textContent = t("{n} segundos", { n: shown });
    }
    bar.style.transform = `scaleX(${left / total})`;
    root.classList.toggle("is-ending", left <= ENDING_SECONDS);
    if (left <= 0) timeUp();
  }

  function startClock(seconds) {
    // Só acerta o relógio para trás (a rede só atrasa): evita o número "pular" para cima a cada problema.
    const serverDeadline = performance.now() + seconds * 1000;
    deadline = deadline === null ? serverDeadline : Math.min(deadline, serverDeadline);
    if (!tick) tick = setInterval(renderClock, 100);
    renderClock();
  }

  function stopClock() {
    clearInterval(tick);
    tick = null;
  }

  async function timeUp() {
    if (ended) return;
    ended = true;
    stopClock();
    current?.answer.lock();
    root.classList.add("is-over");
    body.append(h("div", { class: "ta-over", role: "status" }, h("strong", {}, t("⏰ Tempo!")), h("span", {}, t("{n} acertos", { n: score }))));
    // "Próximo" com o tempo esgotado fecha a partida no servidor.
    try {
      await api.next(sessionId);
    } catch {
      /* o resultado mostra o que foi salvo */
    }
    setTimeout(() => navigate(`/resultado/${sessionId}`, { replace: true }), 1100);
  }

  // ---------- Problemas ----------

  async function loadNext() {
    let next;
    try {
      next = await api.next(sessionId);
    } catch (err) {
      stopClock();
      body.replaceChildren(h("div", { class: "card" }, h("h1", {}, t("Ops!")), h("p", {}, errorMessage(err)), h("a", { href: "#/jogos", class: "btn" }, t("Voltar"))));
      return;
    }
    if (ended) return;
    if (next.done) {
      ended = true;
      stopClock();
      navigate(`/resultado/${sessionId}`, { replace: true });
      return;
    }
    markStarted(sessionId);
    showProblem(next.problem);
  }

  function showProblem(problem) {
    startClock(problem.secondsLeft ?? total);
    if (ended) return;

    const answer = renderAnswer(problem, { onSubmit: (value) => submit(value) });
    const readyAt = performance.now() + INPUT_GUARD_MS;
    current = { answer, settling: () => performance.now() < readyAt, busy: false };

    const answerArea = h("div", { class: "answer-area" }, answer.node);
    answerArea.addEventListener(
      "click",
      (e) => {
        if (!current.settling()) return;
        e.preventDefault();
        e.stopPropagation();
      },
      true,
    );

    const flash = h("p", { class: "ta-flash", "aria-live": "assertive" });
    const card = h(
      "article",
      { class: "card problem-card ta-card", "aria-labelledby": "prompt" },
      h("p", { class: "skill-tag" }, problem.skill.name),
      h("h1", { id: "prompt", class: "prompt", tabindex: "-1" }, problem.prompt),
      voiceSupported ? h("button", { type: "button", class: "btn btn-ghost btn-small listen-btn", onClick: () => speak(readable(problem)) }, t("🔊 Ouvir")) : null,
      problem.visual ? h("p", { class: problem.visual.includes("\n") ? "visual visual-lines" : "visual", "aria-label": t("Figura do problema") }, problem.visual) : null,
      problem.code ? h("pre", { class: "code-block", "aria-label": t("Programa") }, h("code", {}, problem.code)) : null,
      problem.figure && problem.type !== "fracao-visual" ? h("div", { class: "figure-wrap" }, readOnlyFigure(problem.figure)) : null,
      answerArea,
      flash,
    );

    async function submit(value) {
      if (current.busy || ended) return;
      current.busy = true;
      answer.lock();
      let result;
      try {
        result = await api.answer(sessionId, problem.id, value);
      } catch (err) {
        if (err.status === 409) return timeUp(); // chegou depois do tempo
        current.busy = false;
        answer.unlock();
        live.textContent = errorMessage(err);
        return;
      }
      answer.reveal(result, value);
      card.classList.add(result.correct ? "is-correct" : "is-wrong");
      if (result.correct) {
        score = result.correctCount;
        scoreTag.textContent = `✅ ${score}`;
        if (!reducedMotion()) floatText(scoreTag, "+1");
        flash.textContent = "✅";
      } else {
        flash.replaceChildren(t("Era "), h("strong", {}, result.correctAnswer));
      }
      if (result.sessionFinished) return timeUp();
      setTimeout(() => {
        if (!ended) loadNext();
      }, result.correct ? CORRECT_PAUSE_MS : WRONG_PAUSE_MS);
    }

    body.replaceChildren(card);
    window.scrollTo({ top: 0, behavior: "instant" });
    card.querySelector("#prompt").focus({ preventScroll: true });
    if (getPrefs().autoRead) speak(readable(problem));
  }

  function onKey(e) {
    if (!current || ended || current.busy || e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.target instanceof HTMLButtonElement && e.key === "Enter") return;
    if (current.settling()) return;
    if (current.answer.handleKey(e)) e.preventDefault();
  }

  // ---------- Introdução: 3, 2, 1… ----------

  function intro() {
    const go = h("button", { type: "button", class: "btn btn-primary btn-block" }, t("▶️ Começar"));
    go.addEventListener("click", countdown);
    body.replaceChildren(
      h(
        "div",
        { class: "card center ta-intro" },
        h("p", { class: "result-icon", "aria-hidden": "true" }, "⏱️"),
        h("h1", {}, t("Contra o relógio")),
        h("p", {}, t("Você tem {n} segundos. Acerte o máximo de desafios que conseguir!", { n: total })),
        h(
          "ul",
          { class: "ta-rules" },
          h("li", {}, t("Sem dicas: errou, vem o próximo.")),
          h("li", {}, t("Os desafios são um pouco mais fáceis que o seu nível: o segredo é a agilidade.")),
          h("li", {}, t("O tempo começa quando aparecer o primeiro desafio.")),
        ),
        go,
      ),
    );
    go.focus();
  }

  function countdown() {
    const n = h("p", { class: "ta-countdown", role: "status", "aria-live": "assertive" });
    body.replaceChildren(h("div", { class: "card center" }, n));
    let i = 3;
    const step = () => {
      if (!root.isConnected) return;
      if (i === 0) return loadNext();
      n.textContent = String(i);
      n.classList.remove("pop");
      void n.offsetWidth; // reinicia a animação
      n.classList.add("pop");
      i--;
      setTimeout(step, 700);
    };
    step();
  }

  document.addEventListener("keydown", onKey);
  if (wasStarted(sessionId)) {
    body.replaceChildren(loading(t("Voltando para a partida…")));
    loadNext();
  } else {
    intro();
  }

  return {
    node: root,
    cleanup: () => {
      stopClock();
      document.removeEventListener("keydown", onKey);
    },
  };
}
