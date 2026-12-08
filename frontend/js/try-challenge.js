// "Experimente agora": 3 desafios de verdade no topo da landing, sem sair da página e sem conta.
// - Os problemas são gerados aqui mesmo (sem API): a landing continua funcionando se o servidor cair.
// - A dificuldade se ajusta como no jogo: começa no Médio, sobe um nível depois de um acerto e desce
//   depois de um erro. No fim, sugere um ponto de partida e convida para continuar no jogo.
// - Nada é salvo nem enviado; só eventos anônimos do Google Analytics, se a pessoa aceitou os cookies.
// Sem JavaScript (ou se este arquivo falhar), fica a prévia estática que já está no HTML.

const LANG = (document.documentElement.lang || "pt").slice(0, 2);
const QUESTIONS = 3;
const START_LEVEL = 1;

const TEXT = {
  pt: {
    region: "Experimente agora: 3 desafios rápidos",
    title: "Experimente agora",
    counter: "{n} de {total}",
    next: "Próximo",
    finish: "Ver resultado",
    right: ["Mandou bem!", "Isso aí!", "Certinho!"],
    wrong: "Quase! A resposta é {answer}.",
    score: "Você acertou {n} de {total}!",
    start: "Um bom ponto de partida para você:",
    startNote: "No jogo, a dificuldade continua se ajustando a cada resposta, e o teste de nivelamento confirma o seu nível.",
    play: "Continuar no jogo",
    again: "Tentar outros 3",
    levels: ["🌱 Iniciante", "🌿 Médio", "🌳 Avançado", "🏔️ Expert"],
    money: (v) => `R$ ${v.toLocaleString("pt-BR")}`,
    skills: {
      add: "Adição",
      seq: "Sequências",
      mult: "Tabuada",
      double: "Padrões",
      fraction: "Frações",
      percent: "Porcentagem",
      equation: "Equações",
      pythagoras: "Teorema de Pitágoras",
      interest: "Juros compostos",
    },
    prompts: {
      add: (a, b) => `Quanto é ${a} + ${b}?`,
      seq: (list) => `Qual número vem depois? ${list}, ?`,
      mult: (a, b) => `Quanto é ${a} × ${b}?`,
      double: (list) => `Qual número continua o padrão? ${list}, ?`,
      fraction: (d, n) => `Quanto é 1/${d} de ${n}?`,
      percent: (p, n) => `Quanto é ${p}% de ${n}?`,
      equation: (a, b, c) => `Se ${a}x + ${b} = ${c}, quanto vale x?`,
      pythagoras: (a, b) => `Um triângulo retângulo tem catetos ${a} e ${b}. Quanto mede a hipotenusa?`,
      interest: (p, r) => `${p} rendendo ${r}% ao ano, com juros compostos. Quanto vira em 2 anos?`,
    },
    explain: {
      add: (a, b, r) => `${a} + ${b} = ${r}.`,
      seq: (step) => `Cada número é o anterior mais ${step}.`,
      mult: (a, b, r) => `${a} × ${b} = ${r}.`,
      double: () => "Cada número é o dobro do anterior.",
      fraction: (d, n, r) => `Dividir ${n} em ${d} partes iguais: ${n} ÷ ${d} = ${r}.`,
      percent: (p, n, r) => `${p}% de ${n} = ${n} × ${p} ÷ 100 = ${r}.`,
      equation: (a, b, c, x) => `${a}x = ${c} − ${b} = ${c - b}, então x = ${c - b} ÷ ${a} = ${x}.`,
      pythagoras: (a, b, c) => `${a}² + ${b}² = ${a * a + b * b} = ${c}², então a hipotenusa é ${c}.`,
      interest: (p1, p2) => `1º ano: ${p1}. 2º ano: os juros incidem sobre ${p1}, e vira ${p2}.`,
    },
  },
  en: {
    region: "Try it now: 3 quick challenges",
    title: "Try it now",
    counter: "{n} of {total}",
    next: "Next",
    finish: "See result",
    right: ["Nice one!", "That's it!", "Spot on!"],
    wrong: "Almost! The answer is {answer}.",
    score: "You got {n} of {total} right!",
    start: "A good starting point for you:",
    startNote: "In the game, the difficulty keeps adjusting with every answer, and the placement test confirms your level.",
    play: "Keep going in the game",
    again: "Try 3 more",
    levels: ["🌱 Beginner", "🌿 Intermediate", "🌳 Advanced", "🏔️ Expert"],
    money: (v) => `$${v.toLocaleString("en-US")}`,
    skills: {
      add: "Addition",
      seq: "Sequences",
      mult: "Times tables",
      double: "Patterns",
      fraction: "Fractions",
      percent: "Percentages",
      equation: "Equations",
      pythagoras: "Pythagorean theorem",
      interest: "Compound interest",
    },
    prompts: {
      add: (a, b) => `What is ${a} + ${b}?`,
      seq: (list) => `Which number comes next? ${list}, ?`,
      mult: (a, b) => `What is ${a} × ${b}?`,
      double: (list) => `Which number continues the pattern? ${list}, ?`,
      fraction: (d, n) => `What is 1/${d} of ${n}?`,
      percent: (p, n) => `What is ${p}% of ${n}?`,
      equation: (a, b, c) => `If ${a}x + ${b} = ${c}, what is x?`,
      pythagoras: (a, b) => `A right triangle has legs ${a} and ${b}. How long is the hypotenuse?`,
      interest: (p, r) => `${p} earning ${r}% a year, compounded. How much after 2 years?`,
    },
    explain: {
      add: (a, b, r) => `${a} + ${b} = ${r}.`,
      seq: (step) => `Each number is the previous one plus ${step}.`,
      mult: (a, b, r) => `${a} × ${b} = ${r}.`,
      double: () => "Each number is double the previous one.",
      fraction: (d, n, r) => `Split ${n} into ${d} equal parts: ${n} ÷ ${d} = ${r}.`,
      percent: (p, n, r) => `${p}% of ${n} = ${n} × ${p} ÷ 100 = ${r}.`,
      equation: (a, b, c, x) => `${a}x = ${c} − ${b} = ${c - b}, so x = ${c - b} ÷ ${a} = ${x}.`,
      pythagoras: (a, b, c) => `${a}² + ${b}² = ${a * a + b * b} = ${c}², so the hypotenuse is ${c}.`,
      interest: (p1, p2) => `Year 1: ${p1}. Year 2: interest is earned on ${p1}, giving ${p2}.`,
    },
  },
  es: {
    region: "Pruébalo ahora: 3 desafíos rápidos",
    title: "Pruébalo ahora",
    counter: "{n} de {total}",
    next: "Siguiente",
    finish: "Ver resultado",
    right: ["¡Muy bien!", "¡Eso es!", "¡Exacto!"],
    wrong: "¡Casi! La respuesta es {answer}.",
    score: "¡Acertaste {n} de {total}!",
    start: "Un buen punto de partida para ti:",
    startNote: "En el juego, la dificultad se sigue ajustando con cada respuesta, y la prueba de nivel confirma tu nivel.",
    play: "Seguir en el juego",
    again: "Probar otros 3",
    levels: ["🌱 Principiante", "🌿 Intermedio", "🌳 Avanzado", "🏔️ Experto"],
    money: (v) => `$${v.toLocaleString("es-ES", { useGrouping: "always" })}`,
    skills: {
      add: "Suma",
      seq: "Secuencias",
      mult: "Tablas de multiplicar",
      double: "Patrones",
      fraction: "Fracciones",
      percent: "Porcentajes",
      equation: "Ecuaciones",
      pythagoras: "Teorema de Pitágoras",
      interest: "Interés compuesto",
    },
    prompts: {
      add: (a, b) => `¿Cuánto es ${a} + ${b}?`,
      seq: (list) => `¿Qué número sigue? ${list}, ?`,
      mult: (a, b) => `¿Cuánto es ${a} × ${b}?`,
      double: (list) => `¿Qué número continúa el patrón? ${list}, ?`,
      fraction: (d, n) => `¿Cuánto es 1/${d} de ${n}?`,
      percent: (p, n) => `¿Cuánto es el ${p} % de ${n}?`,
      equation: (a, b, c) => `Si ${a}x + ${b} = ${c}, ¿cuánto vale x?`,
      pythagoras: (a, b) => `Un triángulo rectángulo tiene catetos ${a} y ${b}. ¿Cuánto mide la hipotenusa?`,
      interest: (p, r) => `${p} al ${r} % anual, con interés compuesto. ¿Cuánto será en 2 años?`,
    },
    explain: {
      add: (a, b, r) => `${a} + ${b} = ${r}.`,
      seq: (step) => `Cada número es el anterior más ${step}.`,
      mult: (a, b, r) => `${a} × ${b} = ${r}.`,
      double: () => "Cada número es el doble del anterior.",
      fraction: (d, n, r) => `Repartir ${n} en ${d} partes iguales: ${n} ÷ ${d} = ${r}.`,
      percent: (p, n, r) => `El ${p} % de ${n} = ${n} × ${p} ÷ 100 = ${r}.`,
      equation: (a, b, c, x) => `${a}x = ${c} − ${b} = ${c - b}, así que x = ${c - b} ÷ ${a} = ${x}.`,
      pythagoras: (a, b, c) => `${a}² + ${b}² = ${a * a + b * b} = ${c}², así que la hipotenusa es ${c}.`,
      interest: (p1, p2) => `Año 1: ${p1}. Año 2: el interés se calcula sobre ${p1} y queda ${p2}.`,
    },
  },
}[LANG] ?? null;

// ---------- Problemas ----------

const rand = (min, max) => min + Math.floor(Math.random() * (max - min + 1));
const pick = (list) => list[Math.floor(Math.random() * list.length)];

function shuffle(list) {
  const copy = [...list];
  for (let i = copy.length - 1; i > 0; i--) {
    const j = Math.floor(Math.random() * (i + 1));
    [copy[i], copy[j]] = [copy[j], copy[i]];
  }
  return copy;
}

/** 4 alternativas: a certa e as erradas mais plausíveis (sem repetir e sem negativos). */
function options(answer, wrongs, fallbackStep = 1) {
  const set = new Set([answer]);
  for (const w of wrongs) if (set.size < 4 && w > 0 && Number.isInteger(w)) set.add(w);
  for (let k = 1; set.size < 4; k++) {
    set.add(answer + k * fallbackStep);
    if (set.size < 4 && answer - k * fallbackStep > 0) set.add(answer - k * fallbackStep);
  }
  return shuffle([...set]);
}

// Cada nível (0 = Iniciante … 3 = Expert) tem alguns tipos de problema, de Matemática e de Lógica.
const GENERATORS = [
  [
    () => {
      const a = rand(12, 49);
      const b = rand(4, 9);
      const r = a + b;
      return { kind: "add", args: [a, b], answer: r, wrongs: [r - 1, r + 1, r + 10, r - 10], explain: [a, b, r] };
    },
    () => {
      const step = rand(2, 5);
      const first = rand(1, 9);
      const list = [0, 1, 2, 3].map((i) => first + i * step);
      const r = first + 4 * step;
      return { kind: "seq", args: [list.join(", ")], answer: r, wrongs: [r + 1, r - 1, r + step], explain: [step] };
    },
  ],
  [
    () => {
      const a = rand(6, 9);
      const b = rand(6, 9);
      const r = a * b;
      return { kind: "mult", args: [a, b], answer: r, wrongs: [a * (b - 1), a * (b + 1), r + 2, r - 2], explain: [a, b, r] };
    },
    () => {
      const first = rand(2, 5);
      const list = [1, 2, 4, 8].map((m) => first * m);
      const r = first * 16;
      // Erro comum: somar a última diferença (8a + 4a) em vez de dobrar.
      return { kind: "double", args: [list.join(", ")], answer: r, wrongs: [first * 12, first * 10, r + 2], explain: [] };
    },
    () => {
      const d = rand(3, 6);
      const r = rand(4, 12);
      const n = d * r;
      return { kind: "fraction", args: [d, n], answer: r, wrongs: [n - d, r + 1, r - 1, d * 2], explain: [d, n, r] };
    },
  ],
  [
    () => {
      const p = pick([10, 15, 20, 25, 30, 40]);
      const n = pick([40, 60, 80, 120, 160, 200]);
      const r = (p * n) / 100;
      // Erros comuns: o que sobra depois do desconto, ou trocar a porcentagem de lugar.
      return { kind: "percent", args: [p, n], answer: r, wrongs: [n - r, r + n / 10, r * 2, p], explain: [p, n, r] };
    },
    () => {
      const a = rand(2, 5);
      const x = rand(3, 9);
      const b = rand(2, 12);
      const c = a * x + b;
      const plus = (c + b) / a; // erro comum: somar b em vez de subtrair
      return { kind: "equation", args: [a, b, c], answer: x, wrongs: [plus, c - b, x + 1, x - 1], explain: [a, b, c, x] };
    },
  ],
  [
    () => {
      const [a, b, c] = pick([[3, 4, 5], [6, 8, 10], [5, 12, 13], [8, 15, 17], [9, 12, 15], [12, 16, 20]]);
      return { kind: "pythagoras", args: [a, b], answer: c, wrongs: [a + b, c + 1, c - 1, c + 2], explain: [a, b, c] };
    },
    () => {
      const p = pick([1000, 2000, 5000]);
      const r = pick([10, 20]);
      const p1 = (p * (100 + r)) / 100;
      const p2 = (p1 * (100 + r)) / 100;
      const simple = p + (2 * p * r) / 100; // erro comum: juros simples
      return {
        kind: "interest",
        args: [TEXT.money(p), r],
        answer: p2,
        wrongs: [simple, p1, p2 + (p * r) / 100],
        explain: [TEXT.money(p1), TEXT.money(p2)],
        money: true,
        step: (p * r) / 100,
      };
    },
  ],
];

function makeProblem(level, usedKinds) {
  const pool = GENERATORS[level];
  for (let tries = 0; tries < 10; tries++) {
    const problem = pick(pool)();
    if (!usedKinds.has(problem.kind) || tries === 9) {
      const format = problem.money ? TEXT.money : (v) => String(v);
      return {
        level,
        kind: problem.kind,
        skill: TEXT.skills[problem.kind],
        prompt: TEXT.prompts[problem.kind](...problem.args),
        explain: TEXT.explain[problem.kind](...problem.explain),
        answer: problem.answer,
        options: options(problem.answer, problem.wrongs, problem.step ?? 1),
        format,
      };
    }
  }
  return null; // não acontece: o laço sempre devolve na última tentativa
}

// ---------- Tela ----------

function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text != null) node.textContent = text;
  return node;
}

function track(name, params = {}) {
  // gtag só existe se a pessoa aceitou os cookies (ver analytics.js).
  try {
    window.gtag?.("event", name, { language: LANG, ...params });
  } catch {
    /* sem analytics: segue normal */
  }
}

/** Liga o desafio no cartão [data-try] (se houver). `playHref` devolve o link atual do botão "Jogar". */
export function initTryChallenge(playHref) {
  const card = document.querySelector("[data-try]");
  if (!card || !TEXT) return;

  card.classList.add("is-live");
  card.removeAttribute("aria-hidden");
  card.setAttribute("role", "region");
  card.setAttribute("aria-label", TEXT.region);

  let state;

  function reset() {
    state = { index: 0, level: START_LEVEL, results: [], used: new Set(), started: false };
    renderQuestion();
  }

  function header() {
    const top = el("div", "lp-problem-top");
    top.append(el("strong", "lp-try-title", TEXT.title));
    const dots = el("span", "lp-dots");
    dots.setAttribute("aria-hidden", "true");
    for (let i = 0; i < QUESTIONS; i++) {
      const dot = el("i");
      const result = state.results[i];
      if (result) dot.className = result.correct ? "ok" : "bad";
      else if (i === state.index) dot.className = "now";
      dots.append(dot);
    }
    top.append(dots);
    const counter = Math.min(state.index + 1, QUESTIONS);
    top.append(el("span", "lp-muted", TEXT.counter.replace("{n}", counter).replace("{total}", QUESTIONS)));
    return top;
  }

  function renderQuestion() {
    const problem = makeProblem(state.level, state.used);
    state.used.add(problem.kind);

    const skill = el("p", "lp-skill", problem.skill);
    const prompt = el("p", "lp-prompt lp-try-prompt", problem.prompt);
    prompt.id = "lp-try-prompt";

    const grid = el("div", "lp-try-options");
    grid.setAttribute("role", "group");
    grid.setAttribute("aria-labelledby", prompt.id);
    const feedback = el("div", "lp-try-feedback");
    feedback.setAttribute("aria-live", "polite");

    const buttons = problem.options.map((value) => {
      const button = el("button", "lp-try-option", problem.format(value));
      button.type = "button";
      button.addEventListener("click", () => answer(value, button));
      return button;
    });
    grid.append(...buttons);

    function answer(value, chosen) {
      if (!state.started) {
        state.started = true;
        track("experimente_inicio");
      }
      const correct = value === problem.answer;
      for (const button of buttons) {
        button.disabled = true;
        if (button.textContent === problem.format(problem.answer)) button.classList.add("is-right");
      }
      if (!correct) chosen.classList.add("is-wrong");
      chosen.setAttribute("aria-pressed", "true");

      state.results.push({ correct, level: problem.level });
      state.level = Math.max(0, Math.min(GENERATORS.length - 1, problem.level + (correct ? 1 : -1)));

      feedback.className = `lp-try-feedback ${correct ? "is-right" : "is-wrong"}`;
      feedback.replaceChildren(
        el("strong", null, correct ? `✅ ${pick(TEXT.right)}` : `💡 ${TEXT.wrong.replace("{answer}", problem.format(problem.answer))}`),
        el("span", null, ` ${problem.explain}`),
      );

      const last = state.results.length === QUESTIONS;
      const next = el("button", "lp-btn lp-btn-primary lp-try-next", last ? TEXT.finish : `${TEXT.next} →`);
      next.type = "button";
      next.addEventListener("click", () => {
        state.index++;
        if (last) renderResult();
        else renderQuestion();
      });
      card.replaceChildren(header(), skill, prompt, grid, feedback, next);
      next.focus({ preventScroll: true });
    }

    card.replaceChildren(header(), skill, prompt, grid, feedback);
  }

  function renderResult() {
    const hits = state.results.filter((r) => r.correct).length;
    // Ponto de partida: o nível mais alto em que a pessoa acertou (ou Iniciante).
    const start = Math.max(0, ...state.results.filter((r) => r.correct).map((r) => r.level));
    track("experimente_fim", { acertos: hits, nivel: start });

    const score = el("p", "lp-try-score", TEXT.score.replace("{n}", hits).replace("{total}", QUESTIONS));
    const squares = el("p", "lp-try-squares", state.results.map((r) => (r.correct ? "🟩" : "🟥")).join(""));
    squares.setAttribute("aria-hidden", "true");

    const level = el("p", "lp-try-level");
    level.append(el("span", null, TEXT.start), " ", el("span", `lp-badge ${["lvl-iniciante", "lvl-medio", "lvl-avancado", "lvl-expert"][start]}`, TEXT.levels[start]));
    const note = el("p", "lp-try-note lp-muted", TEXT.startNote);

    const play = el("a", "lp-btn lp-btn-primary lp-try-play", `${TEXT.play} →`);
    play.href = playHref();
    play.addEventListener("click", () => track("experimente_jogar", { acertos: hits }));
    const again = el("button", "lp-btn lp-btn-ghost lp-try-again", TEXT.again);
    again.type = "button";
    again.addEventListener("click", reset);
    const actions = el("div", "lp-try-actions");
    actions.append(play, again);

    card.replaceChildren(header(), score, squares, level, note, actions);
    score.setAttribute("tabindex", "-1");
    score.focus({ preventScroll: true });
  }

  reset();
}
