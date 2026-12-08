#!/usr/bin/env python3
"""Gera as páginas públicas dos jogos (uma por jogo, mais a lista) em português, inglês e espanhol.

- Português: frontend/jogos/        (/jogos e /jogos/<slug da habilidade>)
- Inglês:    frontend/en/games/     (/en/games e /en/games/<nome em inglês>)
- Espanhol:  frontend/es/juegos/    (/es/juegos e /es/juegos/<nombre en español>)

Os dados vêm de content/jogos/catalogo.json, exportado do backend (nomes, descrições, níveis, BNCC e exemplos
de desafios gerados pelos próprios geradores do jogo). Os ícones vêm de frontend/js/pages/games.js.
Cada página tem exemplos com a resposta, o alinhamento à BNCC, outros jogos do tópico e o botão "Jogar agora",
que abre o jogo direto (/jogar#/jogo/<slug>).

Rodar (depois de mudar o currículo ou os geradores):
    dotnet run --project backend/src/EduGame.Api -- catalogo exportar "$PWD/content/jogos/catalogo.json"
    python3 scripts/build_games.py
Atualiza também o sitemap.xml e o llms.txt. Só usa a biblioteca padrão do Python.

Os endereços em inglês e espanhol saem do nome do jogo no idioma: renomear um jogo muda o endereço.
"""

from __future__ import annotations

import hashlib
import html
import json
import math
import re
import sys
import unicodedata
from dataclasses import dataclass
from datetime import date
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_blog import BY_CODE, FRONTEND, LANGS, ROOT, SITE, SITEMAP, LLMS, Lang, footer, head, ld_json, replace_block  # noqa: E402

CATALOG = ROOT / "content" / "jogos" / "catalogo.json"
GAMES_JS = FRONTEND / "js" / "pages" / "games.js"

# Pasta e endereço da lista de jogos em cada idioma.
FOLDERS = {"pt": FRONTEND / "jogos", "en": FRONTEND / "en" / "games", "es": FRONTEND / "es" / "juegos"}

T = {
    "pt": {
        "index_title": "Jogos de matemática e lógica grátis para todas as idades · Educa Game",
        "index_h1": "Jogos de matemática e lógica",
        "index_description": "{n} jogos grátis de matemática e lógica, do básico ao avançado: tabuada, frações, equações, sudoku, enigmas e mais. Desafios novos a cada partida, com dicas e explicação.",
        "index_lead": "{n} jogos grátis, do básico ao avançado. Escolha um e jogue no celular ou no computador: os desafios são gerados na hora e a dificuldade se ajusta a você.",
        "title": "{name}: jogo de {subject} grátis · Educa Game",
        "description": "{desc} Jogo de {subject} grátis, nível {level}: {n} desafios por partida, com dicas e explicação. Sem anúncios e sem cadastro para começar.",
        "kicker": "Jogo de {subject}",
        "level": "Nível {level}",
        "free": "Grátis, sem anúncios e sem cadastro para começar.",
        "examples": "Exemplos de desafios",
        "examples_lead": "Cada partida traz {n} desafios novos, gerados na hora. Tente resolver estes:",
        "example": "Desafio {i}",
        "show_answer": "Ver resposta",
        "answer": "Resposta:",
        "solution": "Solução:",
        "order": "Coloque na ordem:",
        "options_label": "Opções:",
        "options": "Opções",
        "paint": "Quantas partes pintar?",
        "figure": "Figura dividida em {parts} partes iguais, com {filled} pintadas",
        "how": "Como funciona",
        "how_items": [
            "Os desafios mudam a cada partida e a dificuldade acompanha você: fica mais difícil quando você acerta e mais fácil quando erra.",
            "Errou? Você vê a explicação passo a passo e ganha um desafio parecido para tentar de novo.",
            "Tem dicas quando precisar, leitura em voz alta e opção de texto grande.",
        ],
        "how_clock": "Modo contra o relógio: {s} segundos para acertar o máximo que conseguir.",
        "how_duel": "Desafie amigos: mande um link e todos jogam os mesmos desafios.",
        "how_all": "Para todas as idades, a partir de 7 anos. Grátis e sem anúncios.",
        "bncc": "Habilidades da BNCC",
        "bncc_lead": "Este jogo trabalha estas habilidades da Base Nacional Comum Curricular:",
        "related": "Outros jogos de {subject}",
        "all_games": "Ver todos os jogos",
        "cta_title": "Pronto para jogar?",
        "cta_text": "Comece agora, sem cadastro. Se quiser guardar o progresso, crie uma conta depois.",
    },
    "en": {
        "index_title": "Free math and logic games for all ages · Educa Game",
        "index_h1": "Math and logic games",
        "index_description": "{n} free math and logic games, from basic to advanced: times tables, fractions, equations, sudoku, puzzles and more. New challenges every game, with hints and explanations.",
        "index_lead": "{n} free games, from basic to advanced. Pick one and play on your phone or computer: challenges are generated on the spot and the difficulty adapts to you.",
        "title": "{name}: free {subject} game · Educa Game",
        "description": "{desc} Free {subject} game, {level} level: {n} challenges per game, with hints and explanations. No ads and no sign-up to get started.",
        "kicker": "{Subject} game",
        "level": "{level} level",
        "free": "Free, no ads and no sign-up to get started.",
        "examples": "Sample challenges",
        "examples_lead": "Every game brings {n} new challenges, generated on the spot. Try these:",
        "example": "Challenge {i}",
        "show_answer": "Show answer",
        "answer": "Answer:",
        "solution": "Solution:",
        "order": "Put in order:",
        "options_label": "Options:",
        "options": "Options",
        "paint": "How many parts should be shaded?",
        "figure": "Shape divided into {parts} equal parts, with {filled} shaded",
        "how": "How it works",
        "how_items": [
            "Challenges change every game and the difficulty follows you: harder when you get it right, easier when you miss.",
            "Got it wrong? You see a step-by-step explanation and get a similar challenge to try again.",
            "Hints when you need them, read-aloud and a large-text option.",
        ],
        "how_clock": "Time attack mode: {s} seconds to get as many right as you can.",
        "how_duel": "Challenge friends: send a link and everyone plays the same challenges.",
        "how_all": "For all ages, from 7 up. Free and ad-free.",
        "bncc": "Brazilian curriculum (BNCC)",
        "bncc_lead": "This game covers these skills from Brazil's national curriculum (BNCC):",
        "related": "More {subject} games",
        "all_games": "See all games",
        "cta_title": "Ready to play?",
        "cta_text": "Start now, no sign-up needed. If you want to keep your progress, create an account later.",
    },
    "es": {
        "index_title": "Juegos de matemáticas y lógica gratis para todas las edades · Educa Game",
        "index_h1": "Juegos de matemáticas y lógica",
        "index_description": "{n} juegos gratis de matemáticas y lógica, de lo básico a lo avanzado: tablas, fracciones, ecuaciones, sudoku, acertijos y más. Desafíos nuevos en cada partida, con pistas y explicación.",
        "index_lead": "{n} juegos gratis, de lo básico a lo avanzado. Elige uno y juega en el móvil o en el ordenador: los desafíos se generan al momento y la dificultad se adapta a ti.",
        "title": "{name}: juego de {subject} gratis · Educa Game",
        "description": "{desc} Juego de {subject} gratis, nivel {level}: {n} desafíos por partida, con pistas y explicación. Sin anuncios y sin registro para empezar.",
        "kicker": "Juego de {subject}",
        "level": "Nivel {level}",
        "free": "Gratis, sin anuncios y sin registro para empezar.",
        "examples": "Ejemplos de desafíos",
        "examples_lead": "Cada partida trae {n} desafíos nuevos, generados al momento. Intenta resolver estos:",
        "example": "Desafío {i}",
        "show_answer": "Ver respuesta",
        "answer": "Respuesta:",
        "solution": "Solución:",
        "order": "Ponlos en orden:",
        "options_label": "Opciones:",
        "options": "Opciones",
        "paint": "¿Cuántas partes hay que pintar?",
        "figure": "Figura dividida en {parts} partes iguales, con {filled} pintadas",
        "how": "Cómo funciona",
        "how_items": [
            "Los desafíos cambian en cada partida y la dificultad te acompaña: sube cuando aciertas y baja cuando fallas.",
            "¿Fallaste? Ves la explicación paso a paso y recibes un desafío parecido para intentarlo de nuevo.",
            "Pistas cuando las necesites, lectura en voz alta y opción de texto grande.",
        ],
        "how_clock": "Modo contrarreloj: {s} segundos para acertar todo lo que puedas.",
        "how_duel": "Reta a tus amigos: envía un enlace y todos juegan los mismos desafíos.",
        "how_all": "Para todas las edades, desde los 7 años. Gratis y sin anuncios.",
        "bncc": "Currículo de Brasil (BNCC)",
        "bncc_lead": "Este juego trabaja estas habilidades del currículo nacional de Brasil (BNCC):",
        "related": "Más juegos de {subject}",
        "all_games": "Ver todos los juegos",
        "cta_title": "¿Listo para jugar?",
        "cta_text": "Empieza ahora, sin registro. Si quieres guardar tu progreso, crea una cuenta después.",
    },
}

# Quantos jogos aparecem em "Outros jogos de …".
RELATED_MAX = 6


@dataclass
class Game:
    data: dict
    icon: str
    slugs: dict[str, str]  # idioma → slug do endereço

    @property
    def slug(self) -> str:
        return self.data["slug"]

    def name(self, code: str) -> str:
        return self.data["name"][code]

    def path(self, code: str) -> str:
        return f"{BY_CODE[code].pages['games']}/{self.slugs[code]}"

    def url(self, code: str) -> str:
        return f"{SITE}{self.path(code)}"


def slugify(text: str) -> str:
    text = text.replace("×", "x").replace("º", "").replace("ª", "")
    text = unicodedata.normalize("NFKD", text).encode("ascii", "ignore").decode("ascii").lower()
    return re.sub(r"[^a-z0-9]+", "-", text).strip("-")


def load_icons() -> dict[str, str]:
    """GAME_ICONS do menu de jogos (frontend/js/pages/games.js): mesmo ícone no jogo e no site."""
    src = GAMES_JS.read_text(encoding="utf-8")
    block = re.search(r"const GAME_ICONS = \{(.*?)\n\};", src, re.S)
    if not block:
        sys.exit(f"{GAMES_JS.relative_to(ROOT)}: GAME_ICONS não encontrado")
    return {m.group(1): m.group(2) for m in re.finditer(r'^\s*"?([a-z0-9-]+)"?:\s*"([^"]+)",', block.group(1), re.M)}


def load() -> tuple[dict, list[Game]]:
    if not CATALOG.exists():
        sys.exit(f"{CATALOG.relative_to(ROOT)} não existe: exporte com  dotnet run --project backend/src/EduGame.Api -- catalogo exportar \"$PWD/content/jogos/catalogo.json\"")
    catalog = json.loads(CATALOG.read_text(encoding="utf-8"))
    icons = load_icons()
    subject_icon = {s["slug"]: s["icon"] for s in catalog["subjects"]}
    games = []
    for g in catalog["games"]:
        slugs = {"pt": g["slug"], "en": slugify(g["name"]["en"]), "es": slugify(g["name"]["es"])}
        games.append(Game(g, icons.get(g["slug"], subject_icon[g["subject"]]), slugs))
    for code in ("pt", "en", "es"):
        seen: dict[str, str] = {}
        for game in games:
            other = seen.setdefault(game.slugs[code], game.slug)
            if other != game.slug:
                sys.exit(f"{code}: \"{other}\" e \"{game.slug}\" teriam o mesmo endereço ({game.slugs[code]})")
    return catalog, games


# ---------- Exemplos de desafios ----------


def text_html(text: str) -> str:
    return html.escape(text).replace("\n", "<br />")


def figure_svg(figure: dict, label: str) -> str:
    """Barra ou círculo dividido em partes iguais (só atributos SVG: a CSP não aceita estilos inline)."""
    parts, filled = figure["parts"], figure["filled"]
    fill = lambda i: "#2f6fde" if i < filled else "#ffffff"  # noqa: E731
    shapes = []
    if figure["shape"] == "circulo":
        if parts == 1:
            shapes.append(f'<circle cx="60" cy="60" r="56" fill="{fill(0)}" stroke="#1d2a44" stroke-width="2" />')
        for i in range(parts if parts > 1 else 0):
            a0, a1 = 2 * math.pi * i / parts - math.pi / 2, 2 * math.pi * (i + 1) / parts - math.pi / 2
            x0, y0, x1, y1 = 60 + 56 * math.cos(a0), 60 + 56 * math.sin(a0), 60 + 56 * math.cos(a1), 60 + 56 * math.sin(a1)
            large = 1 if a1 - a0 > math.pi else 0
            shapes.append(f'<path d="M60 60 L{x0:.2f} {y0:.2f} A56 56 0 {large} 1 {x1:.2f} {y1:.2f} Z" fill="{fill(i)}" stroke="#1d2a44" stroke-width="2" />')
        box = "0 0 120 120"
    else:
        width = 240 / parts
        for i in range(parts):
            shapes.append(f'<rect x="{2 + i * width:.2f}" y="2" width="{width:.2f}" height="56" fill="{fill(i)}" stroke="#1d2a44" stroke-width="2" />')
        box = "0 0 244 60"
    return f'<svg class="gp-figure" viewBox="{box}" role="img" aria-label="{html.escape(label)}">{"".join(shapes)}</svg>'


def grid_html(grid: dict, values: list | None = None) -> str:
    size = grid["size"]
    cells = values if values is not None else grid["cells"]
    rows = []
    for r in range(size):
        tds = []
        for c in range(size):
            v = cells[r * size + c]
            classes = ["gp-cell"]
            if grid["kind"] == "sudoku":
                if (c + 1) % grid["boxCols"] == 0 and c + 1 < size:
                    classes.append("gp-box-right")
                if (r + 1) % grid["boxRows"] == 0 and r + 1 < size:
                    classes.append("gp-box-bottom")
            if grid["cells"][r * size + c] is None:
                classes.append("gp-empty")
            tds.append(f'<td class="{" ".join(classes)}">{"" if v is None else v}</td>')
        rows.append(f"<tr>{''.join(tds)}</tr>")
    return f'<table class="gp-grid gp-grid-{size}"><tbody>{"".join(rows)}</tbody></table>'


def example_html(example: dict, index: int, code: str) -> str:
    tx = T[code]
    kind = example["type"]
    body = [f'<p class="gp-prompt">{text_html(example["prompt"])}</p>']
    if example.get("visual"):
        body.append(f'<p class="gp-visual">{text_html(example["visual"])}</p>')
    if example.get("code"):
        body.append(f'<pre class="gp-code">{html.escape(example["code"])}</pre>')
    if example.get("figure"):
        f = example["figure"]
        body.append(figure_svg(f, tx["figure"].format(parts=f["parts"], filled=f["filled"])))
    if example.get("sequence"):
        items = "".join(f'<li class="gp-gap">?</li>' if item is None else f"<li>{html.escape(item)}</li>" for item in example["sequence"])
        body.append(f'<ol class="gp-sequence">{items}</ol>')
    if example.get("grid"):
        body.append(grid_html(example["grid"]))
    choices = example.get("choices")
    if choices and kind != "verdadeiro-falso":
        # Depois de uma sequência, as opções ficariam parecendo a continuação dela: ganham um rótulo.
        label = tx["order"] if kind == "ordenar" else tx["options_label"] if example.get("sequence") else None
        if label:
            body.append(f'<p class="gp-label">{label}</p>')
        body.append(f'<ul class="gp-choices" aria-label="{tx["options"]}">' + "".join(f"<li>{html.escape(c)}</li>" for c in choices) + "</ul>")
    if kind == "verdadeiro-falso":
        body.append('<ul class="gp-choices">' + "".join(f"<li>{html.escape(c)}</li>" for c in choices or []) + "</ul>")

    answer = example["answer"]
    if kind == "grade" and example.get("grid"):
        solved = [int(v) for v in answer.split(",")]
        answer_html = f'<p><strong>{tx["solution"]}</strong></p>{grid_html(example["grid"], solved)}'
    elif kind == "ordenar":
        answer_html = f'<p><strong>{tx["answer"]}</strong> {" → ".join(html.escape(a) for a in answer.split("|"))}</p>'
    else:
        answer_html = f'<p><strong>{tx["answer"]}</strong> {html.escape(answer)}</p>'
    explanation = f'<p class="gp-explanation">{text_html(example["explanation"])}</p>' if example.get("explanation") else ""

    return f"""          <li class="gp-example">
            <h3>{tx["example"].format(i=index)}</h3>
            {"".join(body)}
            <details class="gp-answer">
              <summary>{tx["show_answer"]}</summary>
              {answer_html}{explanation}
            </details>
          </li>"""


# ---------- Páginas ----------


def lookups(catalog: dict) -> tuple[dict, dict]:
    """Níveis e tópicos pelo slug."""
    levels = {l["slug"]: l for l in catalog["levels"]}
    subjects = {s["slug"]: s for s in catalog["subjects"]}
    return levels, subjects


def game_card(game: Game, catalog: dict, code: str, show_level: bool = True) -> str:
    """Cartão de um jogo. Na lista, o nível já está no título da seção (show_level=False)."""
    levels, _ = lookups(catalog)
    level = levels[game.data["level"]]
    meta = f'\n              <p class="lp-post-meta">{level["icon"]} {html.escape(T[code]["level"].format(level=level["name"][code]))}</p>' if show_level else ""
    return f"""          <li class="lp-post-card gp-card">
            <span class="lp-post-emoji" aria-hidden="true">{game.icon}</span>
            <div>
              <h3><a href="{game.path(code)}">{html.escape(game.name(code))}</a></h3>
              <p>{html.escape(game.data["description"][code])}</p>{meta}
            </div>
          </li>"""


def play_link(lang: Lang, game: Game) -> str:
    """Abre o jogo direto. Os botões usam data-cta="game": o landing.js não troca o link (como faz com "play")."""
    return lang.game(f"/jogo/{game.slug}")


def game_page(lang: Lang, game: Game, games: list[Game], catalog: dict) -> str:
    code, tx = lang.code, T[lang.code]
    levels, subjects = lookups(catalog)
    level, subject = levels[game.data["level"]], subjects[game.data["subject"]]
    level_name, subject_name = level["name"][code], subject["name"][code]
    subject_lower = subject_name.lower()
    name = game.name(code)
    desc = game.data["description"][code]
    n = catalog["problemsPerGame"]
    title = tx["title"].format(name=name, subject=subject_lower)
    description = tx["description"].format(desc=desc, subject=subject_lower, level=level_name.lower(), n=n)
    alternates = {c: game.path(c) for c in ("pt", "en", "es")}
    index_url = f"{SITE}{lang.pages['games']}"
    bncc = game.data["bncc"]

    structured = {
        "@context": "https://schema.org",
        "@graph": [
            {
                "@type": ["LearningResource", "Game"],
                "@id": f"{game.url(code)}#jogo",
                "name": name,
                "description": desc,
                "url": game.url(code),
                "inLanguage": lang.html_lang,
                "image": f"{SITE}/assets/og-image.png",
                "isAccessibleForFree": True,
                "learningResourceType": "Game",
                "interactivityType": "active",
                "educationalLevel": level_name,
                "about": subject_name,
                "teaches": desc,
                "audience": {"@type": "Audience", "audienceType": tx["how_all"]},
                "provider": {"@type": "Organization", "name": "Educa Game", "url": f"{SITE}/"},
                **(
                    {
                        "educationalAlignment": [
                            {
                                "@type": "AlignmentObject",
                                "alignmentType": "teaches",
                                "educationalFramework": "BNCC",
                                "targetName": b["code"],
                                "targetDescription": b["summary"][code],
                            }
                            for b in bncc
                        ]
                    }
                    if bncc
                    else {}
                ),
            },
            {
                "@type": "BreadcrumbList",
                "itemListElement": [
                    {"@type": "ListItem", "position": 1, "name": lang.t["home"], "item": f"{SITE}{lang.pages['home']}"},
                    {"@type": "ListItem", "position": 2, "name": lang.t["games"], "item": index_url},
                    {"@type": "ListItem", "position": 3, "name": name, "item": game.url(code)},
                ],
            },
        ],
    }

    examples = "\n".join(example_html(e, i, code) for i, e in enumerate(game.data["examples"][code], 1))
    how = list(tx["how_items"])
    if game.data["timeAttack"]:
        how.append(tx["how_clock"].format(s=catalog["timeAttackSeconds"]))
    how += [tx["how_duel"], tx["how_all"]]
    how_html = "\n".join(f"          <li>{html.escape(item)}</li>" for item in how)

    bncc_html = ""
    if bncc:
        rows = "\n".join(
            f'          <li><strong>{b["code"]}</strong> ({html.escape(b["grade"][code])}): {html.escape(b["summary"][code])}</li>' for b in bncc
        )
        bncc_html = f"""
        <section aria-labelledby="bncc">
          <h2 id="bncc">{tx["bncc"]}</h2>
          <p>{tx["bncc_lead"]}</p>
          <ul>
{rows}
          </ul>
        </section>
"""

    # Outros jogos do tópico: primeiro os do mesmo nível, depois os mais próximos na trilha.
    same_subject = [g for g in games if g.data["subject"] == game.data["subject"] and g.slug != game.slug]
    order = {l["slug"]: l["order"] for l in catalog["levels"]}
    related = sorted(
        same_subject,
        key=lambda g: (abs(order[g.data["level"]] - order[game.data["level"]]), abs(g.data["order"] - game.data["order"])),
    )[:RELATED_MAX]
    related.sort(key=lambda g: g.data["order"])
    related_html = "\n".join(game_card(g, catalog, code) for g in related)

    return (
        head(lang, title, description, game.url(code), "website", structured, alternates, current="games")
        + f"""
    <main id="conteudo" class="lp-legal lp-article gp-page">
      <div class="lp-container">
        <nav class="lp-breadcrumb" aria-label="{lang.t["breadcrumb"]}"><a href="{lang.pages["home"]}">{lang.t["home"]}</a> › <a href="{lang.pages["games"]}">{lang.t["games"]}</a></nav>
        <article>
        <header class="gp-hero">
          <span class="gp-icon" aria-hidden="true">{game.icon}</span>
          <div>
            <p class="gp-kicker">{subject["icon"]} {html.escape(tx["kicker"].format(subject=subject_lower, Subject=subject_name))} · {level["icon"]} {html.escape(tx["level"].format(level=level_name))}</p>
            <h1>{html.escape(name)}</h1>
          </div>
        </header>
        <p class="lp-lead">{html.escape(desc)}</p>
        <p class="gp-play">
          <a href="{play_link(lang, game)}" class="lp-btn lp-btn-primary lp-btn-big" data-cta="game">▶ {lang.t["play_now"]}</a>
          <span class="gp-free">{tx["free"]}</span>
        </p>

        <section aria-labelledby="exemplos">
          <h2 id="exemplos">{tx["examples"]}</h2>
          <p>{tx["examples_lead"].format(n=n)}</p>
          <ol class="gp-examples">
{examples}
          </ol>
        </section>

        <section aria-labelledby="como-funciona">
          <h2 id="como-funciona">{tx["how"]}</h2>
          <ul>
{how_html}
          </ul>
        </section>
{bncc_html}        </article>

        <aside class="lp-article-cta">
          <h2>{tx["cta_title"]}</h2>
          <p>{tx["cta_text"]}</p>
          <a href="{play_link(lang, game)}" class="lp-btn lp-btn-primary" data-cta="game">{lang.t["play_now"]}</a>
        </aside>

        <section class="lp-related" aria-labelledby="outros-jogos">
          <h2 id="outros-jogos">{html.escape(tx["related"].format(subject=subject_lower))}</h2>
          <ul class="lp-post-list">
{related_html}
          </ul>
          <p><a href="{lang.pages["games"]}">{tx["all_games"]} →</a></p>
        </section>
      </div>
    </main>
"""
        + footer(lang, alternates)
    )


def index_page(lang: Lang, games: list[Game], catalog: dict) -> str:
    code, tx = lang.code, T[lang.code]
    levels, _ = lookups(catalog)
    n = len(games)
    url = f"{SITE}{lang.pages['games']}"
    alternates = {c: BY_CODE[c].pages["games"] for c in ("pt", "en", "es")}
    structured = {
        "@context": "https://schema.org",
        "@type": "CollectionPage",
        "@id": f"{url}#jogos",
        "name": tx["index_h1"],
        "url": url,
        "inLanguage": lang.html_lang,
        "description": tx["index_description"].format(n=n),
        "mainEntity": {
            "@type": "ItemList",
            "numberOfItems": n,
            "itemListElement": [{"@type": "ListItem", "position": i, "url": g.url(code), "name": g.name(code)} for i, g in enumerate(games, 1)],
        },
    }
    sections = []
    for subject in catalog["subjects"]:
        subject_games = [g for g in games if g.data["subject"] == subject["slug"]]
        if not subject_games:
            continue
        blocks = []
        for level in catalog["levels"]:
            level_games = [g for g in subject_games if g.data["level"] == level["slug"]]
            if not level_games:
                continue
            cards = "\n".join(game_card(g, catalog, code, show_level=False) for g in level_games)
            blocks.append(
                f"""          <h3 class="gp-level">{level["icon"]} {html.escape(tx["level"].format(level=level["name"][code]))}</h3>
          <ul class="lp-post-list gp-list">
{cards}
          </ul>"""
            )
        sid = f"jogos-{subject['slug']}"
        sections.append(
            f"""        <section aria-labelledby="{sid}">
          <h2 id="{sid}">{subject["icon"]} {html.escape(subject["name"][code])}</h2>
{chr(10).join(blocks)}
        </section>"""
        )
    return (
        head(lang, tx["index_title"], tx["index_description"].format(n=n), url, "website", structured, alternates, current="games")
        + f"""
    <main id="conteudo" class="lp-legal lp-article gp-page">
      <div class="lp-container">
        <h1>{tx["index_h1"]}</h1>
        <p class="lp-lead">{tx["index_lead"].format(n=n)}</p>
        <p class="gp-play">
          <a href="{lang.game("/entrar")}" class="lp-btn lp-btn-primary" data-cta="play">{lang.t["play_now"]}</a>
          <span class="gp-free">{tx["free"]}</span>
        </p>
{chr(10).join(sections)}
      </div>
    </main>
"""
        + footer(lang, alternates)
    )


def main() -> None:
    catalog, games = load()
    for lang in LANGS:
        out = FOLDERS[lang.code]
        out.mkdir(parents=True, exist_ok=True)
        for old in out.glob("*.html"):
            old.unlink()
        for game in games:
            (out / f"{game.slugs[lang.code]}.html").write_text(game_page(lang, game, games, catalog), encoding="utf-8")
        (out / "index.html").write_text(index_page(lang, games, catalog), encoding="utf-8")

    # O lastmod só muda quando o catálogo muda; sem isso, mudaria a cada build.
    lastmod = catalog_lastmod()
    urls = []
    for lang in LANGS:
        urls.append((f"{SITE}{lang.pages['games']}", "weekly", "0.8"))
        urls += [(g.url(lang.code), "monthly", "0.7") for g in games]
    replace_block(
        SITEMAP,
        "  <!-- jogos:inicio (gerado por scripts/build_games.py) -->",
        "  <!-- jogos:fim -->",
        "".join(f"  <url>\n    <loc>{u}</loc>\n    <lastmod>{lastmod}</lastmod>\n    <changefreq>{f}</changefreq>\n    <priority>{p}</priority>\n  </url>\n" for u, f, p in urls),
    )
    llms = "".join(f"- [{g.name('pt')}]({g.url('pt')}): {g.data['description']['pt']}\n" for g in games)
    for code, label in (("en", "Em inglês"), ("es", "Em espanhol")):
        llms += f"\n{label} ({SITE}{BY_CODE[code].pages['games']}):\n\n" + "".join(
            f"- [{g.name(code)}]({g.url(code)}): {g.data['description'][code]}\n" for g in games
        )
    replace_block(LLMS, "<!-- jogos:inicio (gerado por scripts/build_games.py) -->", "<!-- jogos:fim -->", llms)
    print(f"{len(games)} jogos em " + ", ".join(f"{FOLDERS[l.code].relative_to(ROOT)}/" for l in LANGS))


def catalog_lastmod() -> str:
    """Data da última mudança do catálogo, guardada em content/jogos/catalogo.lastmod junto com o hash do arquivo."""
    stamp = CATALOG.with_suffix(".lastmod")
    digest = hash_catalog()
    if stamp.exists():
        saved_digest, _, saved_date = stamp.read_text(encoding="utf-8").strip().partition(" ")
        if saved_digest == digest:
            return saved_date
    today = date.today().isoformat()
    stamp.write_text(f"{digest} {today}\n", encoding="utf-8")
    return today


def hash_catalog() -> str:
    return hashlib.sha256(CATALOG.read_bytes()).hexdigest()[:16]


if __name__ == "__main__":
    main()
