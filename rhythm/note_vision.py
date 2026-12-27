"""Reads note discs and hold trails out of the captured pixels (no Windows calls).

Each lane becomes a column of codes, top to bottom:  0 nothing, 1 hold trail, 2 note disc.
A disc is ~27px wide, a hold trail is a dimmer ~8px bar in the same colour.
In Star Power every note and trail takes one colour that depends on the instrument
(guitar cyan, keyboard gold, ...). So a note is also recognised by shape alone: a flat,
vivid disc with a dark ring around it. Its colour is then learned for the trails.
While a hold is being played its trail turns into a solid white, ~14px wide bar.
"""
import colorsys

NOTHING, TRAIL, DISC = 0, 1, 2
_SHAPE = 3  # maybe a disc in the Star Power colour, checked by _confirm_shapes
STAR_FRAMES = 500  # how long a learned Star Power colour is kept
HUES = ((75, 145), (342, 15), (36, 68), (185, 222), (16, 36))
DISC_SV = ((0.22, 0.28), (0.42, 0.32), (0.38, 0.36), (0.28, 0.3), (0.42, 0.34))
STAR_HUE = (172, 200)

_cache: dict = {}
_order = {"lower_in_front": True}
_star = {"hue": None, "sat": 0.0, "left": 0}


def _in(deg, span):
    lo, hi = span
    return lo <= deg <= hi if lo <= hi else deg >= lo or deg <= hi


def classify(lane: int, b: int, g: int, r: int) -> int:
    """Bit 1: could be disc colour. Bit 2: could be trail colour."""
    key = lane << 24 | r << 16 | g << 8 | b
    c = _cache.get(key)
    if c is None:
        h, s, v = colorsys.rgb_to_hsv(r / 255.0, g / 255.0, b / 255.0)
        deg = h * 360.0
        mine, star = _in(deg, HUES[lane]), _in(deg, STAR_HUE)
        smin, vmin = DISC_SV[lane]
        c = 0
        if (mine and s >= smin and v >= vmin) or (star and s >= 0.42 and v >= 0.52):
            c |= 1
        if (mine and s >= 0.27 and v >= 0.13) or (star and s >= 0.42 and v >= 0.16):
            c |= 2
        if len(_cache) > 300000:
            _cache.clear()
        _cache[key] = c
    return c


def _vivid(raw, p):
    b, g, r = raw[p], raw[p + 1], raw[p + 2]
    top = max(b, g, r)
    return top >= 125 and top - min(b, g, r) >= 0.4 * top


def _star_trail(b, g, r):
    """Is this the learned Star Power colour?"""
    h, s, v = colorsys.rgb_to_hsv(r / 255.0, g / 255.0, b / 255.0)
    turn = abs(h * 360.0 - _star["hue"])
    return v >= 0.16 and s >= 0.8 * _star["sat"] and min(turn, 360.0 - turn) <= 14.0


def _star_side(raw, p, out):
    if not _star_trail(max(0, raw[p] - (raw[out] >> 1)), max(0, raw[p + 1] - (raw[out + 1] >> 1)),
                       max(0, raw[p + 2] - (raw[out + 2] >> 1))):
        return False
    return not _star_trail(raw[out], raw[out + 1], raw[out + 2]) or _far(raw, p, out, 16)


def disc_span(raw, row, stride, px, scale):
    """First and last x of the flat disc around px in this pixel row, or None.
    Measured from the picture, so it works even when px is a few pixels off."""
    seed = row + px * 4
    most = round(22 * scale)
    ends = []
    for step in (-1, 1):
        x, edge = px, px
        while abs(x - px) < most and 0 <= x + step < stride // 4:
            x += step
            if not _far(raw, seed, row + x * 4, 20):
                edge = x
            elif abs(x - edge) >= 2:
                break
        ends.append(edge)
    return tuple(ends) if 24 * scale <= ends[1] - ends[0] + 1 <= 31 * scale else None


def _confirm_shapes(lane, col, raw, stride, px, scale):
    """Keep vivid rows only where they form a whole note disc with its dark ring."""
    n, y = len(col), 0
    while y < n:
        if col[y] != _SHAPE:
            y += 1
            continue
        first = last = y
        shaped = 0
        while y < n and (col[y] in (_SHAPE, DISC) or y - last <= 6):
            if col[y] in (_SHAPE, DISC):
                last = y
                shaped += 1
            y += 1
        size = last - first + 1
        good = False
        crowded = size > 27 * scale
        if size >= 10 * scale and shaped >= 0.5 * size and (first > 0 or crowded):
            # Discs that touch are split where the rows stop looking like a disc.
            pieces, start = [], first
            for k in range(first, last + 2):
                if k > last or col[k] not in (_SHAPE, DISC):
                    if k - start >= 10 * scale:
                        pieces.append((start, k - 1))
                    start = k + 1
            for a, b in pieces if crowded else [(first, last)]:
                row = (a + b) // 2 * stride
                m = row + px * 4
                span = disc_span(raw, row, stride, px, scale)
                if not span or b - a + 1 > 27 * scale:
                    continue
                # A disc has a dark ring right outside its edge.
                limit = 0.4 * max(raw[m], raw[m + 1], raw[m + 2])
                reach = [round(d * scale) for d in (1, 2, 3)]
                last_x = stride // 4 - 1
                sides = ([max(0, span[0] - d) for d in reach], [min(last_x, span[1] + d) for d in reach])
                if any(min(max(raw[row + x * 4:row + x * 4 + 3]) for x in side) <= limit for side in sides):
                    good = True
                    b, g, r = raw[m], raw[m + 1], raw[m + 2]
                    h, s, _ = colorsys.rgb_to_hsv(r / 255.0, g / 255.0, b / 255.0)
                    if not _in(h * 360.0, HUES[lane]):
                        _star.update(hue=h * 360.0, sat=s, left=STAR_FRAMES)
                    break
            if crowded and not good and _star["left"] > 0:
                m = (first + last) // 2 * stride + px * 4
                good = any(_star_trail(raw[p], raw[p + 1], raw[p + 2]) for p in (m, m - 5 * stride, m + 5 * stride))
        if crowded:
            for k in range(first, last + 1):
                if col[k] == _SHAPE:
                    col[k] = DISC if good else NOTHING
            continue
        for k in range(first, last + 1):
            if col[k] == _SHAPE:
                col[k] = NOTHING
        if good:
            half = round(10 * scale)
            for k in range(max(0, (first + last + 1) // 2 - half), min(n, (first + last) // 2 + half + 1)):
                col[k] = DISC


def _far(raw, p, q, least):
    return (abs(raw[p] - raw[q]) >= least or abs(raw[p + 1] - raw[q + 1]) >= least
            or abs(raw[p + 2] - raw[q + 2]) >= least)


def _trail_side(lane, raw, p, out):
    """Trails are see-through, and hits flash a tint over everything. So look at the
    colour the trail adds to what is beside it, not at its colour on screen."""
    b, g, r = raw[p], raw[p + 1], raw[p + 2]
    ob, og, orr = raw[out], raw[out + 1], raw[out + 2]
    if classify(lane, max(0, b - ob), max(0, g - og), max(0, r - orr)) & 2:
        return True
    if not classify(lane, max(0, b - (ob >> 1)), max(0, g - (og >> 1)), max(0, r - (orr >> 1))) & 2:
        return False
    # The background has the colour of the trail itself: the trail must stand out from it.
    return not classify(lane, ob, og, orr) & 2 or _far(raw, p, out, 16)


def _white(raw, p):
    return raw[p] >= 215 and raw[p + 1] >= 215 and raw[p + 2] >= 215


def _any_bar(raw, p, q, a, b):
    """A flat, fairly bright bar of any colour that ends on both sides."""
    return (max(raw[p], raw[p + 1], raw[p + 2]) >= 110 and not _far(raw, p, q, 26)
            and _far(raw, p, a, 45) and _far(raw, q, b, 45))


def _wavy_bar(raw, m, wobble, beyond):
    """Vibrato makes a held trail sway sideways and slowly fade from white to pink:
    look for a flat, bright bar of any colour anywhere near the lane."""
    for k in range(len(wobble) - 2):
        p, q, r = m + wobble[k], m + wobble[k + 1], m + wobble[k + 2]
        if max(raw[q], raw[q + 1], raw[q + 2]) >= 140 and not _far(raw, p, q, 26) and not _far(raw, q, r, 26):
            return _far(raw, q, m - beyond, 45) and _far(raw, q, m + beyond, 45)
    return False


def read_columns(raw, stride: int, height: int, pxs, scale: float = 1.0, held=None) -> list:
    """held: which keys are down. In those lanes a bar of any colour counts as the trail,
    because Star Power and flashes recolour a trail that is being played."""
    wide = max(3, round(8 * scale)) * 4
    out = max(5, round(12 * scale)) * 4
    beyond = max(8, round(19 * scale)) * 4
    wobble = [round(d * scale) * 4 for d in range(-14, 15, 2)]
    _star["left"] -= 1
    star = _star["left"] > 0
    cols = []
    for lane, px in enumerate(pxs):
        col = [0] * height
        trail = 0
        shapes = False
        for y in range(height):
            m = y * stride + px * 4
            lo, hi = m - wide, m + wide
            a = classify(lane, raw[lo], raw[lo + 1], raw[lo + 2]) & 1
            c = classify(lane, raw[hi], raw[hi + 1], raw[hi + 2]) & 1
            if a or c:
                # At least three of four spots must fit the lane's colour, look alike and
                # stand out from what is beside the disc.
                p, q = m - 16, m + 12
                hits = [k for k, ok in ((lo, a), (hi, c),
                                        (p, classify(lane, raw[p], raw[p + 1], raw[p + 2]) & 1),
                                        (q, classify(lane, raw[q], raw[q + 1], raw[q + 2]) & 1)) if ok]
                if (len(hits) >= 3 and not any(_far(raw, hits[0], k, 18) for k in hits[1:])
                        and _far(raw, hits[0], m - beyond, 20) and _far(raw, hits[0], m + beyond, 20)):
                    col[y] = DISC
                    trail = 0
                    continue
            if (_vivid(raw, lo) and _vivid(raw, hi) and not _far(raw, lo, hi, 14)
                    and not _far(raw, lo, m + 12, 14)
                    and _far(raw, lo, m - beyond, 20) and _far(raw, lo, m + beyond, 20)):
                col[y] = _SHAPE
                shapes = True
                trail = 0
                continue
            if not y & 1:  # trails are long, so every other row is enough
                p, q = m - 12, m + 8
                w1, w2 = m - 20, m + 16
                if _white(raw, w1) and _white(raw, w2) and _white(raw, p) and _white(raw, q):
                    trail = int(not _white(raw, m - out) and not _white(raw, m + out))
                elif held and held[lane] and _wavy_bar(raw, m, wobble, beyond):
                    trail = 1
                elif held and held[lane] and _any_bar(raw, w1, w2, m - out, m + out):
                    trail = 1
                elif star and _star_side(raw, p, lo) and _star_side(raw, q, hi) and not _far(raw, p, q, 40):
                    trail = 1
                else:
                    trail = int(_trail_side(lane, raw, p, lo) and _trail_side(lane, raw, q, hi)
                                and not _far(raw, p, q, 40))
            col[y] = trail
        if shapes:
            _confirm_shapes(lane, col, raw, stride, px, scale)
        cols.append(col)
    return cols


def find_discs(col, min_disc: int) -> list:
    """[(bottom, top)] of every note disc, lowest first.

    Notes close together overlap: one disc is whole and the others peek out from behind
    it as crescents, separated by the dark ring. A crescent still shows the true top
    (or bottom) of its disc, which is enough to place it exactly."""
    n = len(col)
    tall = round(min_disc * 22 / 15)
    groups = []
    y = 0
    while y < n:
        if col[y] != DISC:
            y += 1
            continue
        top = y
        while y < n and (col[y] == DISC or (y + 1 < n and col[y + 1] == DISC)):
            y += 1
        if groups and top - groups[-1][-1][1] - 1 <= 6:
            groups[-1].append((top, y - 1))
        else:
            groups.append([(top, y - 1)])

    discs = []
    for parts in groups:
        first, last = parts[0][0], parts[-1][1]
        cut_top, cut_bottom = first == 0, last == n - 1
        if last - first + 1 <= tall + 3:
            if last - first + 1 >= min_disc or ((cut_top or cut_bottom) and last - first >= 3):
                discs.append((last, first))
            continue
        if any(b - t + 1 > tall + 3 for t, b in parts):
            continue
        parts = [p for p in parts if p[1] - p[0] >= 2]
        whole = [k for k, (t, b) in enumerate(parts) if b - t + 1 >= tall - 1]
        if whole:
            if whole[-1] == len(parts) - 1 and len(parts) > 1:
                _order["lower_in_front"] = True
            elif whole[0] == 0 and len(parts) > 1:
                _order["lower_in_front"] = False
        for k, (t, b) in enumerate(parts):
            if k in whole:
                discs.append((b, t))
            elif (whole and k < whole[0]) or (not (whole and k > whole[-1]) and _order["lower_in_front"]):
                if t > 0:
                    discs.append((min(n - 1, t + tall - 1), t))
            elif b < n - 1:
                discs.append((b, max(0, b - tall + 1)))
    discs.sort(key=lambda d: -(d[0] + d[1]))
    return discs


def lane_lines(raw, stride: int, height: int, pxs, scale: float = 1.0) -> float:
    """How clearly a thin lane line is visible at every one of these positions, 0..1.
    The worst lane is left out, because an effect or a long note may cover it."""
    side = round(5 * scale) * 4
    shares = []
    for px in pxs:
        seen = rows = 0
        for y in range(2, height, 5):
            m = y * stride + px * 4
            c = raw[m] + raw[m + 1] + raw[m + 2]
            rows += 1
            seen += (c - raw[m - side] - raw[m - side + 1] - raw[m - side + 2] >= 18
                     and c - raw[m + side] - raw[m + side + 1] - raw[m + side + 2] >= 18
                     and abs(raw[m - 4] + raw[m - 3] + raw[m - 2] - c) < 60)
        shares.append(seen / rows)
    shares.sort()
    return sum(shares[1:]) / (len(shares) - 1)


# Brightness of the "vibrato" panel, 36 x 6 cells, relative to its own average.
_PANEL = (
    -7, -7, -6, -6, -6, -6, -7, -7, -6, -6, -6, -6, -6, -6, -6, -6, -6, -6, -6, -6, -6, -6, -6, -6, -5, -3, 0,
    4, 7, 10, 11, -6, -6, -7, -7, -3, -6, -6, -6, -4, 2, -5, -6, -6, -5, 1, -6, -6, -6, -6, 2, -4, -6, -6, -5,
    2, -4, -6, -6, -6, -6, -6, -6, -6, -5, -5, -6, -6, -6, -4, -7, -3, -6, -6, -4, 13, 11, 11, -5, -5, 12, 11,
    13, -5, -6, 7, 7, 10, -5, -5, 10, 11, 14, -5, -5, -5, 1, 3, 5, 3, 4, 2, 5, 3, 2, 3, -5, -3, 5, 2, 4, 16,
    -3, 12, 6, 4, 13, -5, 12, 5, 3, 14, -5, 9, 6, 6, 13, -5, 13, 6, -5, -5, 5, 7, 10, 8, 8, 4, 11, 4, 5, 1,
    -3, -3, -4, 12, 16, -2, -5, -2, 17, 18, -2, -5, -3, 17, 18, -2, -4, -3, 16, 18, -1, -5, -3, 15, 1, -5, 7,
    1, 10, 7, 4, 6, 9, 7, 4, 6, -4, -3, -6, -4, -2, -3, -3, -3, -3, -1, -1, -2, -3, -2, -2, -3, -3, -3, -2,
    -3, -3, -3, -2, -3, -3, -3, -3, -3, -3, -3, -3, -3, -3, -3, -3, -2, -5, -3,
)


def has_vibrato_panel(raw, w: int, h: int) -> bool:
    """raw: BGRA pixels of the place where the panel's heading should be."""
    cells = []
    for j in range(6):
        for i in range(36):
            total = count = 0
            for y in range(j * h // 6, (j + 1) * h // 6):
                for x in range(i * w // 36, (i + 1) * w // 36):
                    p = (y * w + x) * 4
                    total += raw[p] * 114 + raw[p + 1] * 587 + raw[p + 2] * 299
                    count += 1
            cells.append(total / max(1, count))
    mean = sum(cells) / len(cells)
    size = sum((c - mean) ** 2 for c in cells) ** 0.5 * sum(c * c for c in _PANEL) ** 0.5
    return size > 0 and sum((c - mean) * t for c, t in zip(cells, _PANEL)) / size >= 0.6
