"""
Redibuja los PNG de la UI con el look de docs/ARTE.md ("Potrero y Fileteado"):
formas redondeadas, color plano y sin resplandores de neón.

Por que reescribe en el lugar: los PNG estan referenciados desde escenas y prefabs, y el
.meta guarda el borde de 9-slice en pixeles. Mismo archivo y mismo tamaño = mismo GUID y
mismo 9-slice. El respaldo es git (los PNG estan commiteados): `git checkout -- <archivo>`.

El dibujo de cada icono (el glifo) no se inventa: se saca del PNG que ya estaba, por
umbral de luminancia dentro del area central, y se vuelve a pintar plano. Por eso el
script NO es idempotente sobre su propia salida: correrlo dos veces vuelve a extraer el
glifo de un icono ya redondo. Si hace falta re-correrlo, primero
`git checkout -- com.unity.multiplayer.samples.coop/Assets/Textures/UI`.

Uso:  python Tools/ui-textures/redondear.py [--preview salida.png]
"""

import os
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

RAIZ = os.path.join(os.path.dirname(__file__), "..", "..",
                    "com.unity.multiplayer.samples.coop", "Assets", "Textures", "UI")

# ── Paleta maestra (docs/ARTE.md) ────────────────────────────────────────────────────────
NOCHE = (15, 26, 51)
AZUL_BOCA = (27, 63, 139)
ORO = (242, 183, 5)
CREMA = (244, 233, 210)
ROJO = (214, 56, 45)
CELESTE = (116, 172, 223)
VERDE = (62, 155, 79)
TINTA = (10, 14, 26)

CLASE = {"archer": CELESTE, "mage": ORO, "rogue": VERDE, "tank": ROJO}

SS = 4  # supersampling para bordes suaves


def luma(c):
    return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]


def sobre(color):
    """Color de un glifo sobre un fondo: tinta sobre claro, crema sobre oscuro."""
    return TINTA if luma(color) > 140 else CREMA


def rgba(c, a=255):
    return (c[0], c[1], c[2], a)


# ── Primitivas ──────────────────────────────────────────────────────────────────────────

def lienzo(w, h):
    return Image.new("RGBA", (w * SS, h * SS), (0, 0, 0, 0))


def bajar(im, w, h):
    return im.resize((w, h), Image.LANCZOS)


def caja(d, box, radio, fill=None, borde=None, ancho=0):
    d.rounded_rectangle([v * SS for v in box], radius=radio * SS, fill=fill,
                        outline=borde, width=int(ancho * SS))


def sombra_suave(w, h, box, radio, alfa, blur):
    """Sombra neutra (tinta) para despegar una chapa del fondo. Nunca de color."""
    capa = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(capa).rounded_rectangle(box, radius=radio, fill=rgba(TINTA, alfa))
    return capa.filter(ImageFilter.GaussianBlur(blur))


def chapa(w, h, radio, fill, alfa=255, filo=0.28, ancho_filo=3, margen=2):
    """Rectangulo redondeado plano con un filo crema fino. El radio entra en el 9-slice."""
    im = lienzo(w, h)
    d = ImageDraw.Draw(im)
    box = (margen, margen, w - 1 - margen, h - 1 - margen)
    caja(d, box, radio, fill=rgba(fill, alfa))
    if filo > 0:
        caja(d, box, radio, borde=rgba(CREMA, int(255 * filo)), ancho=ancho_filo)
    return bajar(im, w, h)


# ── Extraccion de glifos ────────────────────────────────────────────────────────────────

def mascara_glifo(src, dentro, bajo, alto, canal="min"):
    """
    Alfa del glifo de un icono viejo: los pixeles claros dentro de la region central.
    `dentro(x, y)` dice si el pixel esta en la zona del glifo (fuera del marco viejo).
    Con canal "min" se mide el canal mas bajo, que separa el glifo lavanda/blanco del
    marco violeta saturado; con "luma" se mide la luminancia (para glifos de color).
    """
    src = src.convert("RGBA")
    w, h = src.size
    px = src.load()
    m = Image.new("L", (w, h), 0)
    mp = m.load()
    for y in range(h):
        for x in range(w):
            if not dentro(x, y):
                continue
            r, g, b, a = px[x, y]
            v = min(r, g, b) if canal == "min" else luma((r, g, b))
            v = v * a / 255.0
            t = (v - bajo) / (alto - bajo)
            mp[x, y] = int(255 * max(0.0, min(1.0, t)))
    # Un pixel de cierre para que el glifo no quede picado por el antialias del original.
    m = m.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.MinFilter(3))
    # Color plano: el degrade del original no pasa. Solo queda una rampa corta en el borde,
    # que despues se suaviza un poco para el antialias.
    m = m.point(lambda v: 0 if v < 50 else 255 if v > 120 else (v - 50) * 255 // 70)
    return m.filter(ImageFilter.GaussianBlur(0.6))


def en_rombo(w, h, frac):
    cx, cy = (w - 1) / 2, (h - 1) / 2
    return lambda x, y: abs(x - cx) / (w / 2) + abs(y - cy) / (h / 2) < frac


def en_caja(w, h, margen):
    mx, my = w * margen, h * margen
    return lambda x, y: mx <= x < w - mx and my <= y < h - my


def pintar_glifo(base, mascara, color, alfa=255, escala=1.0):
    w, h = base.size
    if escala != 1.0:
        mw, mh = int(w * escala), int(h * escala)
        chica = mascara.resize((mw, mh), Image.LANCZOS)
        mascara = Image.new("L", (w, h), 0)
        mascara.paste(chica, ((w - mw) // 2, (h - mh) // 2))
    if alfa != 255:
        mascara = mascara.point(lambda v: v * alfa // 255)
    capa = Image.new("RGBA", (w, h), rgba(color))
    capa.putalpha(mascara)
    return Image.alpha_composite(base, capa)


def centrar_mascara(m):
    """Lleva el glifo al centro (los rombos viejos tenian el glifo un poco corrido)."""
    caja_g = m.getbbox()
    if not caja_g:
        return m
    w, h = m.size
    gx = (caja_g[0] + caja_g[2]) / 2
    gy = (caja_g[1] + caja_g[3]) / 2
    return ImageChops.offset(m, int(round(w / 2 - gx)), int(round(h / 2 - gy)))


# ── Fichas redondas (iconos que eran rombos) ────────────────────────────────────────────

def ficha_redonda(src_path, fill, glifo=None, alfa_glifo=255, aro=0.30, frac=0.62,
                  bajo=120, alto=185, escala=1.0, canal="min"):
    src = Image.open(src_path)
    w, h = src.size
    m = centrar_mascara(mascara_glifo(src, en_rombo(w, h, frac), bajo, alto, canal))

    im = lienzo(w, h)
    d = ImageDraw.Draw(im)
    lado = min(w, h)
    r = lado * 0.44
    cx, cy = w / 2, h / 2
    box = (cx - r, cy - r, cx + r, cy + r)
    d.ellipse([v * SS for v in box], fill=rgba(fill))
    if aro > 0:
        d.ellipse([v * SS for v in box], outline=rgba(CREMA, int(255 * aro)),
                  width=max(SS, int(lado * 0.025 * SS)))
    base = bajar(im, w, h)
    sombra = sombra_suave(w, h, (int(cx - r), int(cy - r + lado * 0.03),
                                 int(cx + r), int(cy + r + lado * 0.03)), int(r), 110, lado * 0.025)
    base = Image.alpha_composite(sombra, base)
    return pintar_glifo(base, m, glifo or sobre(fill), alfa_glifo, escala)


def ficha_ancha(src_path, fill, glifo, alfa_glifo=255, alfa_fill=255):
    """Los simbolos de clase (327x225, rombo ancho) pasan a una pildora."""
    src = Image.open(src_path)
    w, h = src.size
    m = centrar_mascara(mascara_glifo(src, en_rombo(w, h, 0.62), 40, 120, "luma"))
    im = lienzo(w, h)
    d = ImageDraw.Draw(im)
    bh = h * 0.62
    bw = w * 0.80
    box = ((w - bw) / 2, (h - bh) / 2, (w + bw) / 2, (h + bh) / 2)
    caja(d, box, bh / 2, fill=rgba(fill, alfa_fill))
    caja(d, box, bh / 2, borde=rgba(CREMA, 70), ancho=w * 0.012)
    base = bajar(im, w, h)
    return pintar_glifo(base, m, glifo, alfa_glifo)


# ── Tarjetas redondeadas (iconos y retratos que eran neón) ───────────────────────────────

def tarjeta(src_path, fill, glifo_color=None, alfa_glifo=255, mascara=None, radio_frac=0.2,
            borde=None, alfa_fill=255, canal="min", bajo=150, alto=215):
    src = Image.open(src_path)
    w, h = src.size
    if mascara is None:
        # El nucleo blanco del neón: canal minimo alto. El halo de color queda afuera.
        mascara = mascara_glifo(src, en_caja(w, h, 0.12), bajo, alto, canal)
    im = lienzo(w, h)
    d = ImageDraw.Draw(im)
    m = max(2, int(min(w, h) * 0.04))
    box = (m, m, w - 1 - m, h - 1 - m)
    r = min(w, h) * radio_frac
    caja(d, box, r, fill=rgba(fill, alfa_fill))
    caja(d, box, r, borde=rgba(borde or CREMA, 90 if borde is None else 255),
         ancho=max(2, min(w, h) * 0.025))
    base = bajar(im, w, h)
    return pintar_glifo(base, mascara, glifo_color or sobre(fill), alfa_glifo), mascara


# ── Inventario ──────────────────────────────────────────────────────────────────────────

def ruta(*p):
    return os.path.join(RAIZ, *p)


def generar():
    salida = {}

    # Chapas con 9-slice. Radio <= borde del .meta.
    salida["button_Disabled.png"] = chapa(736, 162, 54, (70, 78, 96), filo=0.18)
    salida["ui_btn_disabled.png"] = chapa(736, 162, 54, (70, 78, 96), filo=0.18)
    salida["ui_btn_blank.png"] = chapa(736, 162, 54, AZUL_BOCA)
    salida["inputfield_Blank.png"] = chapa(736, 162, 54, (8, 14, 30), alfa=245, filo=0.22)
    salida["ui_btn_ready_up.png"] = chapa(452, 142, 50, ORO, filo=0.0)
    salida["ui_btn_ready_dwn.png"] = chapa(452, 142, 50, (196, 146, 4), filo=0.0)
    salida["ui_dialog.png"] = chapa(1083, 607, 40, NOCHE, alfa=235)
    salida["ui_char_info_frame.png"] = chapa(666, 795, 40, NOCHE, alfa=235)
    salida["ui_scroll_frame.png"] = chapa(704, 130, 38, NOCHE, alfa=235)
    salida["ui_hero_bg.png"] = chapa(209, 191, 30, NOCHE, alfa=235)
    salida["ui_char_box_bg_selected.png"] = chapa(241, 342, 42, AZUL_BOCA)
    salida["ui_char_box_ovr_avail.png"] = chapa(250, 342, 42, NOCHE, alfa=150, filo=0.30)
    salida["ui_char_box_ovr_selected.png"] = chapa(243, 342, 42, NOCHE, alfa=0, filo=1.0,
                                                  ancho_filo=6)
    # Recoloreo del filo seleccionado: oro, no crema.
    sel = lienzo(243, 342)
    caja(ImageDraw.Draw(sel), (3, 3, 239, 338), 42, borde=rgba(ORO), ancho=6)
    salida["ui_char_box_ovr_selected.png"] = bajar(sel, 243, 342)
    salida["ui_char_select_title.png"] = chapa(983, 150, 14, NOCHE, alfa=235, ancho_filo=2)
    salida["ui_char_select_title2.png"] = chapa(1473, 150, 14, NOCHE, alfa=235, ancho_filo=2)
    salida["ui_healthbar_bg.png"] = chapa(413, 70, 29, TINTA, alfa=220, filo=0.25)
    salida["ui_healthbar.png"] = chapa(355, 48, 22, VERDE, filo=0.0, margen=1)

    # Fondos: Noche plano con un degrade muy leve, sin violeta ni viñeta de color.
    for nombre, arriba in (("ui_bg_gradient.png", (22, 36, 68)), ("ui_bg_gradient2.png", (18, 32, 58))):
        im = Image.new("RGBA", (512, 512))
        d = ImageDraw.Draw(im)
        for y in range(512):
            t = y / 511
            d.line([(0, y), (511, y)], fill=rgba(tuple(int(a + (b - a) * t) for a, b in zip(arriba, NOCHE))))
        salida[nombre] = im

    # Los "glows" violetas: una sombra neutra suave en vez de una luz.
    salida["ui_blurred_square.png"] = sombra_suave(512, 512, (40, 48, 472, 472), 60, 150, 24)
    halo = lienzo(325, 422)
    caja(ImageDraw.Draw(halo), (22, 22, 302, 399), 46, borde=rgba(ORO), ancho=7)
    salida["ui_char_box_glow.png"] = bajar(halo, 325, 422)
    aro = lienzo(129, 129)
    ImageDraw.Draw(aro).ellipse([v * SS for v in (8, 8, 120, 120)], outline=rgba(ORO), width=6 * SS)
    salida["ui_ptag_glow.png"] = bajar(aro, 129, 129)

    # Fichas redondas.
    for clase in CLASE:
        for n in ("atk", "skill1", "skill2", "skill3"):
            f = f"ui_{clase}_{n}.png"
            if os.path.exists(ruta(f)):
                salida[f] = ficha_redonda(ruta(f), CLASE[clase])
    for f in ("ui_action_pickup.png", "ui_action_putdown.png", "ui_sound_settings.png",
              "ui_revive.png", "ui_emote_cheer.png", "ui_emote_dance.png", "ui_emote_sit.png",
              "ui_emote_wave.png"):
        salida[f] = ficha_redonda(ruta(f), AZUL_BOCA)
    for i in range(1, 9):
        f = f"ui_ptag_{i}.png"
        salida[f] = ficha_redonda(ruta(f), AZUL_BOCA)
    salida["ui_checkmark.png"] = ficha_redonda(ruta("ui_checkmark.png"), VERDE)
    salida["ui_connecting.png"] = ficha_redonda(ruta("ui_connecting.png"), CELESTE)
    salida["ui_btn_exit.png"] = ficha_redonda(ruta("ui_btn_exit.png"), ROJO)
    salida["ui_btn_randomize.png"] = ficha_redonda(ruta("ui_btn_randomize.png"), AZUL_BOCA, frac=0.7)
    salida["ui_dropdown_arrow.png"] = ficha_redonda(ruta("ui_dropdown_arrow.png"), AZUL_BOCA, frac=0.7)
    salida["ui_emote_btn.png"] = ficha_redonda(ruta("ui_emote_btn.png"), AZUL_BOCA, frac=0.55,
                                               bajo=120, alto=180, canal="luma")

    # Simbolos de clase: pildora; el inactivo, apagado.
    for clase, color in CLASE.items():
        a = f"ui_{clase}_symbol_active.png"
        i = f"ui_{clase}_symbol_inactive.png"
        salida[a] = ficha_ancha(ruta(a), color, sobre(color))
        salida[i] = ficha_ancha(ruta(a), NOCHE, color, alfa_glifo=150, alfa_fill=220)

    # Iconos de poder generados (128x128 neón) → tarjeta del color de la clase.
    for f in sorted(os.listdir(ruta("Generated"))):
        if not f.endswith(".png"):
            continue
        clase = f.split("_")[1]
        img, _ = tarjeta(ruta("Generated", f), CLASE.get(clase, AZUL_BOCA), radio_frac=0.22)
        salida[os.path.join("Generated", f)] = img

    # Retratos: tarjeta de Noche con el borde y el glifo de la clase. El inactivo usa el
    # glifo del activo (el suyo es demasiado tenue para extraerlo) y va apagado.
    for clase, color in CLASE.items():
        for g in ("F", "M"):
            act = f"ui_portrait_{clase}{g}_active.png"
            ina = f"ui_portrait_{clase}{g}_inactive.png"
            # El nucleo de estos glifos es de color, no blanco: se mide por luminancia.
            img, m = tarjeta(ruta(act), NOCHE, glifo_color=color, borde=color, radio_frac=0.16,
                             canal="luma", bajo=120, alto=185)
            salida[act] = img
            img2, _ = tarjeta(ruta(ina), NOCHE, glifo_color=color, alfa_glifo=90, mascara=m,
                              borde=tuple(int(c * 0.45 + n * 0.55) for c, n in zip(color, NOCHE)),
                              radio_frac=0.16, alfa_fill=230)
            salida[ina] = img2

    return salida


def main():
    preview = None
    if "--preview" in sys.argv:
        preview = sys.argv[sys.argv.index("--preview") + 1]

    salida = generar()
    for nombre, img in salida.items():
        destino = ruta(nombre)
        viejo = Image.open(destino).size
        if img.size != viejo:
            raise SystemExit(f"{nombre}: {img.size} != {viejo}. El 9-slice del .meta es en pixeles.")
        img.save(destino, optimize=True)
    print(f"{len(salida)} PNG redibujados en {os.path.normpath(RAIZ)}")

    if preview:
        celda, cols = 150, 10
        nombres = sorted(salida)
        filas = (len(nombres) + cols - 1) // cols
        hoja = Image.new("RGBA", (cols * celda, filas * celda), (90, 90, 90, 255))
        for k, n in enumerate(nombres):
            im = salida[n].copy()
            im.thumbnail((celda - 6, celda - 6))
            hoja.alpha_composite(im, ((k % cols) * celda + 3, (k // cols) * celda + 3))
        hoja.save(preview)


if __name__ == "__main__":
    main()
