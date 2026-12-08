// Origem do primeiro acesso (primeiro toque): utm_source/medium/campaign (ou ?ref=) e o site de origem.
// Fica só neste aparelho até a pessoa começar a jogar ou criar conta; então vai junto no cadastro
// para o painel admin mostrar quais canais de divulgação trazem gente. Nada pessoal é guardado.
// Além disso, cada chegada por um link marcado conta uma visita anônima (uma vez por campanha neste
// aparelho), para o painel mostrar quantos clicaram mesmo sem jogar.
const KEY = "edugame-origem";
const COUNTED_KEY = "edugame-visitas-contadas";

function read() {
  try {
    return JSON.parse(localStorage.getItem(KEY) || "null");
  } catch {
    return null;
  }
}

/** Origem desta visita (utm/ref ou site de origem), ou null se for acesso direto. */
function originOfThisVisit() {
  const params = new URLSearchParams(location.search);
  const source = params.get("utm_source") || params.get("ref");
  let referrer = null;
  try {
    const ref = document.referrer ? new URL(document.referrer) : null;
    if (ref && ref.host !== location.host) referrer = ref.origin; // só o domínio, nunca a página
  } catch {
    /* referrer inválido: ignora */
  }
  if (!source && !referrer) return null;
  return {
    source: source || null,
    medium: params.get("utm_medium") || null,
    campaign: params.get("utm_campaign") || null,
    referrer,
  };
}

/** Conta a visita no servidor uma vez por campanha neste aparelho (sem esperar a resposta). */
function countVisit(origin) {
  const key = [origin.source, origin.medium, origin.campaign, origin.source ? "" : origin.referrer].join("|");
  let counted = [];
  try {
    counted = JSON.parse(localStorage.getItem(COUNTED_KEY) || "[]");
  } catch {
    /* lista corrompida: recomeça */
  }
  if (counted.includes(key)) return;
  try {
    localStorage.setItem(COUNTED_KEY, JSON.stringify([...counted, key].slice(-50)));
  } catch {
    /* modo privado: conta mesmo assim */
  }
  fetch("/api/visits", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(origin),
    keepalive: true,
  }).catch(() => {});
}

/** Guarda a origem desta visita se ainda não houver uma e conta a visita (chame ao abrir qualquer página). */
export function captureOrigin() {
  const origin = originOfThisVisit();
  if (!origin) return; // acesso direto: não guarda, para uma campanha futura ainda contar
  countVisit(origin);
  if (read()) return;
  try {
    localStorage.setItem(KEY, JSON.stringify(origin));
  } catch {
    /* modo privado: segue sem origem */
  }
}

/** Origem para enviar no cadastro (ou null = acesso direto). */
export function originForSignup() {
  return read();
}
