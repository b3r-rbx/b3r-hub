"""Reads what the game says (judgements, Star Power ready) and decides what to do about it.
No Windows calls."""
import collections
import random

# Text colour (blue, green, red) and how good the hit was.
JUDGEMENTS = {
    "PERFECT": ((145, 168, 112), 3.0),
    "GREAT": ((88, 128, 152), 2.0),
    "GOOD": ((176, 152, 72), 1.0),
    "MISS": ((128, 40, 32), 0.0),
    "WRONG": ((112, 56, 112), 0.0),
}


def judge_points(center: int, lanes, scale: float = 1.0) -> list:
    """x positions across the text that no note can cover."""
    half = round(50 * scale)
    return [x for x in range(center - half, center + half, max(1, round(2 * scale)))
            if all(abs(x - lane) >= 17 * scale for lane in lanes)]


def read_judgement(raw, stride: int, rows, points):
    """The judgement shown right now, or None."""
    counts = dict.fromkeys(JUDGEMENTS, 0)
    for y in rows:
        for x in points:
            p = y * stride + x * 4
            b, g, r = raw[p], raw[p + 1], raw[p + 2]
            if r < 70 or r > 195:
                continue
            for name, ((cr, cg, cb), _) in JUDGEMENTS.items():
                if abs(r - cr) <= 12 and abs(g - cg) <= 12 and abs(b - cb) <= 12:
                    counts[name] += 1
                    break
    best = max(counts, key=counts.get)
    return best if counts[best] >= max(8, 0.1 * len(rows) * len(points)) else None


class OffsetTuner:
    """While hits are PERFECT it does nothing. When they aren't, it plays short stretches a
    little earlier and a little later and compares. It only moves when the difference is far
    beyond luck: in hard songs hits are also lost for reasons that have nothing to do with
    timing, and those must not push the offset around."""
    STEP = 0.008
    BLOCK = 1.2
    ENOUGH, MOST = 12, 60
    SURE = 3.0

    def __init__(self, offset: float, low=-0.07, high=0.05):
        self.offset, self.low, self.high = offset, low, high
        self.recent = collections.deque(maxlen=30)
        self.exploring = False
        self.rest = 0
        self._clear()

    def _clear(self):
        self.seen = {1: [], -1: []}

    def side(self, now: float) -> int:
        return 0 if not self.exploring else 1 if int(now / self.BLOCK) % 2 else -1

    def current(self, now: float) -> float:
        return self.offset + self.side(now) * self.STEP

    def feed(self, judgement: str, side: int):
        """One judged hit, and which way it was shifted. Returns a message when something changed."""
        score = JUDGEMENTS[judgement][1]
        self.recent.append(score)
        if not self.exploring:
            self.rest = max(0, self.rest - 1)
            good = sum(s >= 3.0 for s in self.recent) / len(self.recent)
            if len(self.recent) >= 15 and good < 0.8 and self.rest == 0:
                self.exploring = True
                self._clear()
            return None
        if side:
            self.seen[side].append(score)
        late, early = self.seen[1], self.seen[-1]
        n = min(len(late), len(early))
        # Looking after every single hit would find a "difference" by luck sooner or later.
        if n < self.ENOUGH or (len(late) + len(early)) % 4:
            return None
        a, b = sum(late) / len(late), sum(early) / len(early)
        spread = (sum((s - a) ** 2 for s in late) + sum((s - b) ** 2 for s in early)) / (len(late) + len(early) - 2)
        error = (max(spread, 0.15) * (1 / len(late) + 1 / len(early))) ** 0.5
        if abs(a - b) >= max(0.25, self.SURE * error):
            way = 1 if a > b else -1
            better = late if way > 0 else early
            settled = sum(s >= 3.0 for s in better) / len(better) >= 0.8
            # Settled: that side was already good, so go a bit past it and stop looking.
            self.offset = min(self.high, max(self.low, self.offset + way * self.STEP * (1.6 if settled else 1.25)))
            self._clear()
            self.recent.clear()
            self.exploring = not settled
            return f"hits were better {'later' if way > 0 else 'earlier'}: offset now {self.offset * 1000:+.0f}ms"
        if n >= self.MOST or (n >= 16 and min(a, b) >= 2.75):
            self.exploring = False
            self.rest = 120
            self.recent.clear()
            self._clear()
        return None


def star_ready(raw) -> bool:
    """raw: BGRA pixels from the middle of the "PRESS SPACE / H // READY" strip."""
    cream = total = 0
    for p in range(0, len(raw) - 3, 12):
        b, g, r = raw[p], raw[p + 1], raw[p + 2]
        total += 1
        cream += r > 170 and g > 155 and b > 110 and r >= g >= b and 25 < r - b < 100
    return total > 0 and cream >= 0.4 * total


class StarPower:
    """Chooses when to use Star Power: while the multiplier is high and notes are flowing,
    in a short gap so the lightning hides as little as possible."""
    GOOD_STREAK = 30
    BUSY = 10
    PATIENCE = 10.0

    def __init__(self):
        self.times = collections.deque(maxlen=200)
        self.streak = 0
        self.reset()

    def reset(self):
        self.ready_since = None
        self.fired_at = -99.0
        self.tries = 0

    def pressed(self, now):
        self.times.append(now)
        self.streak += 1

    def judged(self, verdict):
        if verdict in ("MISS", "WRONG"):
            self.streak = 0

    def see(self, now, ready: bool):
        if not ready:
            self.ready_since, self.tries = None, 0
        elif self.ready_since is None:
            self.ready_since = now

    def should_fire(self, now, next_note) -> bool:
        """next_note: when the next known note will be pressed, or None."""
        if self.ready_since is None or now - self.ready_since < 0.4:
            return False
        if now - self.fired_at < (2.0 if self.tries < 3 else 30.0):
            return False
        busy = sum(now - t < 4.0 for t in self.times)
        waited = now - self.ready_since
        if busy < (self.BUSY if waited < self.PATIENCE else 3):
            return False
        if self.streak < self.GOOD_STREAK and waited < self.PATIENCE:
            return False
        if next_note is None:
            return False
        gap = next_note - now
        wanted = 0.35 if waited < 6.0 else 0.14 if waited < self.PATIENCE else 0.03
        if gap < wanted:
            return False
        self.fired_at = now
        self.tries += 1
        return True


class Sloppy:
    """Plays less than perfectly on purpose: some notes far enough off for a GREAT, some for a
    GOOD, some not pressed at all. Learns both distances from the judgements.

    Measured in the game: PERFECT reaches about 50ms either way, and a GREAT counts for about
    70% in the accuracy. What a GOOD counts for is a guess; the game's number corrects it."""
    GREAT_RANGE = (0.045, 0.085)
    GOOD_RANGE = (0.075, 0.135)
    COST = {"great": 0.3, "good": 0.6}

    def __init__(self, great: float, good: float, miss: float = 0.0):
        self.great, self.good = 0.064, 0.1
        self.target = 0.0
        self.total = self.lost = 0
        self.set_percent(great, good, miss)

    def set_percent(self, great: float, good: float, miss: float = 0.0):
        left = 1.0
        shares = []
        for percent in (great, good, miss):
            share = min(left, max(0.0, percent / 100.0))
            shares.append(share)
            left -= share
        self.great_share, self.good_share, self.miss_share = shares

    def hold(self, percent: float):
        self.target = max(0.0, min(100.0, percent)) / 100.0

    def accuracy(self) -> float:
        return 1.0 if not self.total else 1.0 - self.lost / self.total

    def cost(self, nudge: float) -> float:
        """Accuracy a note shifted this far is expected to lose."""
        if abs(nudge) < 0.001:
            return 0.0
        return self.COST["good" if abs(nudge) > (self.great + self.good) / 2 else "great"]

    def shares(self, steady: bool = False) -> tuple:
        """Shares of GREAT, GOOD and left out notes to aim for right now. Holding an accuracy
        comes first: the wished GREAT and GOOD shares shrink when they would cost too much,
        and notes are only left out when they cost too little."""
        if not self.target:
            return self.great_share, self.good_share, self.miss_share
        rate = 1.0 - self.target
        if not steady:
            rate = min(0.6, max(0.0, rate + (rate * self.total - self.lost) / 20.0))
        wish = self.great_share * self.COST["great"] + self.good_share * self.COST["good"]
        part = min(1.0, rate / wish) if wish else 0.0
        return self.great_share * part, self.good_share * part, min(0.35, max(0.0, rate - wish * part))

    def pick(self):
        """Seconds to shift the next note by, or None to leave it out."""
        great, good, miss = self.shares()
        roll = random.random()
        if roll < miss:
            return None
        if roll < miss + good:
            size = self.good
        elif roll < miss + good + great:
            size = self.great
        else:
            return 0.0
        return random.choice((-1, 1)) * (size + random.uniform(-0.002, 0.002))

    def feed(self, judgement: str, nudge: float):
        """What the game said about a note that was shifted by nudge seconds."""
        if abs(nudge) > (self.great + self.good) / 2:
            if judgement in ("PERFECT", "GREAT"):
                self.good = min(self.GOOD_RANGE[1], self.good + 0.005)
            elif judgement != "GOOD":
                self.good = max(self.GOOD_RANGE[0], self.great + 0.01, self.good - 0.01)
        elif judgement == "PERFECT":
            self.great = min(self.GREAT_RANGE[1], self.good - 0.01, self.great + 0.003)
        elif judgement != "GREAT":
            self.great = max(self.GREAT_RANGE[0], self.great - 0.006)


class AccuracyKeeper:
    """Knows the accuracy right now: the macro's own count is instant but misses things, the
    number the game shows is right but late and rounded. Together they are both."""

    def __init__(self):
        self.reset()

    def reset(self):
        self.base_total = self.base_lost = 0.0
        self.fix = 0.0
        self.past = collections.deque(maxlen=400)
        self.now = (0, 0)
        self.strange = 0
        self.game = None

    def count(self, t, total, lost):
        self.now = (total, lost)
        if not self.past or t - self.past[-1][0] >= 0.05:
            self.past.append((t, total, lost))

    def read(self, t, percent):
        """The game showed this accuracy. It reacts to a missed note a moment late."""
        self.game = (percent, t)
        then = next(((a, b) for at, a, b in reversed(self.past) if at <= t - 0.6), None)
        if then is None:
            return
        total, lost = then[0] - self.base_total, then[1] - self.base_lost
        if total < 8:
            return
        real = (1.0 - percent / 100.0) * total
        error = real - lost - self.fix
        if abs(error) > 0.15 * total:
            # Far off a few times in a row: the count started somewhere else than the game's.
            self.strange += 1
            if self.strange >= 4:
                self.base_total = then[0] - 20.0
                self.base_lost = then[1] - (1.0 - percent / 100.0) * 20.0
                self.fix, self.strange = 0.0, 0
            return
        self.strange = 0
        if abs(error) > 0.005 * total:
            self.fix += 0.5 * error

    def totals(self):
        total = max(0.0, self.now[0] - self.base_total)
        return total, min(total, max(0.0, self.now[1] - self.base_lost + self.fix))
