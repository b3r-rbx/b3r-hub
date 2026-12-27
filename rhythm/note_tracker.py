"""Pure timing logic for rhythm_macro_v2 (no Windows calls, so it can be tested anywhere).

Every captured frame gives a column of matched / unmatched pixels per lane.
The tracker follows each note edge down that column, fits one scroll speed
through all recent edges, and keeps refining each hit time until it fires.
"""
import collections
import itertools
import statistics

from note_vision import TRAIL, find_discs

HISTORY = 24  # finished notes the scroll speed is fitted through
MIN_SPAN_PX = 12  # a note must have moved this far before it says anything about speed
LOST_SEC = 0.06  # a note may be out of sight this long
STILL_SEC = 0.1  # something that doesn't move for this long is not a note
SNAP_MAX = 0.012  # most a hit time is moved towards the beat
SLOT = 0.01  # length of one slot in the record of hold trails
SAME_NOTE = 0.022  # closer together in one lane than this is the same note
NUDGE_ROOM = 0.14  # notes closer than this aren't shifted on purpose
LONG_NOTE = 0.3  # a hold of at least this length counts as long
CHAOS_SEC = 0.3  # how long to be careful after the picture went wild
DRIFT_STEP = 0.03  # most the scroll may slip within a quarter of a second
DRIFT_SMOOTH = 0.05
RECENT = 10  # sightings a hit time is worked out from


class Event:
    """A planned key action. fire_at keeps being refined until it fires."""
    __slots__ = ("lane", "down", "fire_at", "ready", "cancelled", "nudge", "skip")

    def __init__(self, lane, down):
        self.lane, self.down = lane, down
        self.fire_at = 0.0
        self.ready = False
        self.cancelled = False
        self.nudge = 0.0
        self.skip = False


class Edge:
    __slots__ = ("id", "head", "obs", "event", "last_seen", "still", "drift", "midway")

    def __init__(self, eid, head, t, y, event):
        self.id, self.head, self.event = eid, head, event
        self.obs = [(t, y)]
        self.last_seen = t
        self.still = False
        self.midway = False  # first seen in the middle of the board
        self.drift = [None]

    def fit_terms(self):
        n = len(self.obs)
        if n < 2 or self.obs[-1][1] - self.obs[0][1] < MIN_SPAN_PX:
            return None
        mt = sum(o[0] for o in self.obs) / n
        my = sum(o[1] for o in self.obs) / n
        # Fitted as time over distance: positions are exact, capture times are not.
        syy = sum((o[1] - my) ** 2 for o in self.obs)
        sty = sum((o[0] - mt) * (o[1] - my) for o in self.obs)
        return (syy, sty) if sty > 0 else None


class Tracker:
    def __init__(self, zone_top, zone_bottom, y_rec, radius, speed=680.0, lanes=5):
        self.lanes = lanes
        self.speed = speed
        self.offset = 0.0
        self.release_extra = 0.0
        self.ids = itertools.count(1)
        self.log = None
        self.set_geometry(zone_top, zone_bottom, y_rec, radius)
        self.reset()

    def set_geometry(self, zone_top, zone_bottom, y_rec, radius):
        self.top, self.bottom = zone_top, zone_bottom
        self.y_rec, self.radius = y_rec, radius
        self.min_disc = max(6, int(radius * 1.45))

    def reset(self):
        self.edges = [[] for _ in range(self.lanes)]
        self.votes = [{} for _ in range(self.lanes)]
        self.last_frame = -9.0
        # Drift: how far the notes run behind (or ahead of) a steady scroll. The game
        # stutters, and then every note on the board slips by the same amount.
        self.drift_raw = 0.0
        self.drift = 0.0
        self.drift_log = collections.deque()
        self.drift_past = collections.deque()
        self.moves = []
        self.waiting = []
        self.beat = {}
        self.odd = 0
        self.chaos_until = -9.0
        self.remembered = -9.0
        self.history = collections.deque(maxlen=HISTORY)

    @staticmethod
    def _pool(terms):
        sty = sum(b for _, b in terms)
        return sum(a for a, _ in terms) / sty if sty > 0 else 0.0

    def _remember(self, edge):
        """Keeps the speed of a note that made it through the zone."""
        if edge.midway or not edge.event.ready or edge.obs[-1][1] - edge.obs[0][1] < 0.35 * (self.bottom - self.top):
            return
        terms = edge.fit_terms()
        if not terms:
            return
        self.history.append(terms)
        self.remembered = edge.obs[-1][0]
        if len(self.history) >= 8:
            recent = list(self.history)[-4:]
            new, old = self._pool(recent), self._pool(list(self.history)[:-4])
            if old > 0 and abs(new - old) / old > 0.12:
                self.history = collections.deque(recent, maxlen=HISTORY)

    def _update_speed(self, t):
        if self.history and t - self.remembered > 5.0:
            self.history.clear()
        terms = list(self.history)
        if len(terms) < 8:
            for lane in self.edges:
                terms += [f for f in (e.fit_terms() for e in lane if not e.midway) if f]
        if terms:
            v = self._pool(terms)
            if 150.0 <= v <= 4000.0:
                self.speed = v

    def update(self, t, columns):
        """Feed one frame. Returns newly created events (refined later in place)."""
        created = []
        self.moves = []
        self.odd = 0
        self.chaos = t < self.chaos_until
        for lane, column in enumerate(columns):
            seen = []
            for bottom, _ in find_discs(column, self.min_disc):
                if bottom < len(column) - 1:
                    seen.append((self.top + bottom + 1.0, True))
            seen.sort(key=lambda s: (-s[0], not s[1]))
            self._match(lane, t, seen, created)
        if self.odd >= 2:
            self.chaos = True
            self.chaos_until = t + CHAOS_SEC
        if not self.chaos:
            self._update_speed(t)
        self._update_drift(t)
        self._replan(t)
        self._vote(t, columns)
        self.last_frame = t
        return created

    def _match(self, lane, t, seen, created):
        live = []
        for e in self.edges[lane]:
            lt, ly = e.obs[-1]
            if (t - lt > STILL_SEC and len(e.obs) == 1) or e.still:
                e.still, step, limit = True, 0.0, 2.5
            else:
                step = self.speed * (t - lt)
                limit = step * 1.5 + 6.0
            best, best_err = None, limit
            for i, (y, head) in enumerate(seen):
                if head == e.head and y >= ly - 2:
                    err = abs(y - (ly + step))
                    if err < best_err:
                        best, best_err = i, err
            if best is not None:
                y = seen.pop(best)[0]
                e.last_seen = t
                trusted = not self.chaos or abs(y - (ly + step)) <= 4.0
                if not trusted:
                    pass  # seen, but its place says nothing while the picture is wild
                elif y > ly and not e.still:
                    e.obs.append((t, y))
                    e.drift.append(None)
                    if len(e.obs) > 4 and t - lt < 0.07:
                        self.moves.append(t - lt - (y - ly) / self.speed)
                    if self.log is not None:
                        self.log.append((t, "obs", lane, e.id, int(e.head), y))
                live.append(e)
                continue
            if e.still or (len(e.obs) == 1 and ly + step * 2.5 + 4 < self.bottom):
                e.event.cancelled = True
                continue
            if ly + step < self.bottom and (t - e.last_seen < LOST_SEC or (self.chaos and e.event.ready)):
                live.append(e)
                continue
            # It left the zone.
            if len(e.obs) == 1:
                if (self.bottom - self.top) / self.speed < 0.042:
                    e.event.ready = True
                    self._plan(e)
                else:
                    e.event.cancelled = True
            self._remember(e)
            self.waiting.append(e)
        for y, head in seen:
            midway = y > self.top + max(30.0, self.speed * 0.06)
            if midway:
                self.odd += 1
                # Notes don't appear in the middle of the board: this is most likely one
                # that was lost for a moment.
                old = self._known_note(lane, t, y, live)
                if old is not None:
                    if old not in live:
                        self.waiting.remove(old)
                        live.append(old)
                    if y > old.obs[-1][1] and not self.chaos:
                        old.obs.append((t, y))
                        old.drift.append(None)
                    old.last_seen = t
                    continue
            ev = Event(lane, head)
            e = Edge(next(self.ids), head, t, y, ev)
            e.midway = midway
            live.append(e)
            created.append(ev)
            if self.log is not None:
                self.log.append((t, "obs", lane, e.id, int(head), y))
        self.edges[lane] = live

    def _vote(self, t, columns):
        """Every row of every frame votes on whether a trail is there at the moment that
        row reaches the receptor. One bad frame, flash or obstruction can't end a hold."""
        n = len(columns[0])
        slots = [int((t - self.drift + (self.y_rec - self.top - y) / self.speed) / SLOT) for y in range(0, n, 2)]
        for lane, column in enumerate(columns):
            votes = self.votes[lane]
            for k, slot in enumerate(slots):
                v = votes.get(slot)
                if v is None:
                    v = votes[slot] = [0, 0]
                v[column[2 * k] == TRAIL] += 1
            if len(votes) > 600:
                old = int((t - self.drift - 1.0) / SLOT)
                self.votes[lane] = {k: v for k, v in votes.items() if k >= old}

    def trail_between(self, lane, a, b, now, assume=False):
        """Is there a trail in this lane passing the receptor between times a and b?"""
        shift = self.offset + self.release_extra + self.drift
        votes, yes = self.votes[lane], 0
        for slot in range(int((a - shift) / SLOT), int((b - shift) / SLOT) + 1):
            v = votes.get(slot)
            if v is None or v[0] + v[1] < 2:
                # Nothing known, for example while the capture was stuck.
                yes += assume and now - self.last_frame < 0.8
            elif v[1] >= 2 and v[1] >= 0.3 * (v[0] + v[1]):
                yes += 1
        return yes >= 2

    def _known_note(self, lane, t, y, live):
        """The planned, currently unseen note that a note at y would arrive together with."""
        arrives = t + (self.y_rec + self.radius - y) / self.speed + self.offset
        best, best_gap = None, 0.045
        for e in live + [w for w in self.waiting if w.event.lane == lane]:
            if e.last_seen < t and e.event.ready and not e.event.cancelled and not e.still:
                gap = abs(e.event.fire_at - arrives)
                if gap < best_gap:
                    best, best_gap = e, gap
        return best

    def _update_drift(self, t):
        if self.moves and not self.chaos and self.odd == 0:
            self.drift_raw += statistics.median(self.moves)
            while self.drift_past and self.drift_past[0][0] < t - 0.25:
                self.drift_past.popleft()
            if self.drift_past:
                low = max(d for _, d in self.drift_past) - DRIFT_STEP
                high = min(d for _, d in self.drift_past) + DRIFT_STEP
                self.drift_raw = min(max(self.drift_raw, low), high)
            self.drift_past.append((t, self.drift_raw))
            self.drift_log.append((t, self.drift_raw))
            while self.drift_log[0][0] < t - DRIFT_SMOOTH:
                self.drift_log.popleft()
            self.drift = sum(d for _, d in self.drift_log) / len(self.drift_log)

    def _plan(self, e):
        target = self.y_rec + self.radius
        v, n = self.speed, len(e.obs)
        first = max(0, n - RECENT)
        for k in range(first, n):
            if e.drift[k] is None:
                e.drift[k] = self.drift
        at = statistics.median(e.obs[k][0] + (target - e.obs[k][1]) / v - e.drift[k]
                               for k in range(first, n))
        e.event.fire_at = at + self.drift + self.offset

    def _replan(self, t):
        for lane in self.edges:
            for e in lane:
                self._plan(e)
                terms = e.fit_terms()
                if terms and len(e.obs) >= (5 if e.midway else 3) and (
                        0.85 < terms[0] / terms[1] / self.speed < 1.18 if e.midway
                        else 0.6 < terms[0] / terms[1] / self.speed < 1.6):
                    e.event.ready = True
        self.waiting = [e for e in self.waiting if not e.event.cancelled and e.event.fire_at > t - 0.1]
        for e in self.waiting:
            self._plan(e)
        self._snap_to_beat(t)

    def _snap_to_beat(self, t):
        """Fast streams are evenly spaced. Each note is measured with a few ms of error, so
        fit a local beat through its neighbours and press on that instead."""
        events = [e.event for lane in self.edges for e in lane
                  if e.event.ready and not e.event.cancelled and not e.midway]
        events += [e.event for e in self.waiting if e.event.ready]
        now = t + self.offset
        live = {}
        for e in events:
            live[id(e)] = (e.fire_at - self.drift - self.offset, e)
        for key, (at, e) in live.items():
            self.beat[key] = (at, e)
        self.beat = {k: v for k, v in self.beat.items() if v[0] + self.drift + self.offset > now - 0.45}
        times = []
        for at in sorted(a for a, _ in self.beat.values()):
            if times and at - times[-1][-1] < 0.02:
                times[-1].append(at)
            else:
                times.append([at])
        times = [sum(c) / len(c) for c in times]
        if len(times) < 5:
            return
        steps = sorted(b - a for a, b in zip(times, times[1:]))
        small = [x for x in steps if x < steps[0] * 1.35]
        if not 0.045 <= steps[0] <= 0.135:
            return
        step = statistics.median(small)
        for at, e in live.values():
            near = [x for x in times if abs(x - at) < 0.4]
            fit = self._fit_beat(near, at, step)
            if fit is not None:
                e.fire_at += max(-SNAP_MAX, min(SNAP_MAX, fit - at))

    @staticmethod
    def _fit_beat(near, at, step):
        """Time of the beat nearest to `at`, from a line through the neighbours, or None."""
        if len(near) < 5:
            return None
        slots = [round((x - at) / step) for x in near]
        n = len(near)
        mk, mx = sum(slots) / n, sum(near) / n
        skk = sum((k - mk) ** 2 for k in slots)
        if len(set(slots)) < n or skk == 0:
            return None
        slope = sum((k - mk) * (x - mx) for k, x in zip(slots, near)) / skk
        start = mx - slope * mk
        # Off the grid: triplets, a tempo change, or simply no steady run.
        if abs(slope / step - 1) > 0.12 or any(abs(x - start - slope * k) > 0.12 * step for k, x in zip(slots, near)):
            return None
        return start


class KeyPlanner:
    """Turns planned presses and note ends into key actions."""

    def __init__(self, min_hold, lanes=5):
        self.min_hold, self.lanes = min_hold, lanes
        self.skipped = 0
        self.clear()

    def clear(self):
        self.heads = [[] for _ in range(self.lanes)]
        self.held = [False] * self.lanes
        self.long = [False] * self.lanes
        self.planned = [-9.0] * self.lanes
        self.pressed_at = [-9.0] * self.lanes
        self.left_out = [-9.0] * self.lanes
        self.last_skip = -9.0
        self.nudged = [0.0] * self.lanes

    def add(self, events, sloppy=None):
        for e in events:
            if sloppy is not None:
                nudge = sloppy.pick()
                e.skip = nudge is None
                e.nudge = nudge or 0.0
            self.heads[e.lane].append(e)

    def _when(self, i, e):
        """When to press e. A deliberate shift is dropped if another note is close by."""
        if not e.nudge:
            return e.fire_at
        # A shifted press must not land closer to a neighbour than to its own note.
        room = max(NUDGE_ROOM, 2.0 * abs(e.nudge) + 0.03)
        if e.fire_at - self.planned[i] < room or any(
                o is not e and not o.cancelled and abs(o.fire_at - e.fire_at) < room for o in self.heads[i]):
            return e.fire_at
        return e.fire_at + e.nudge

    def step(self, now, tracker):
        """Returns [(lane, down, late_seconds)] to send right now."""
        out = []
        for i in range(self.lanes):
            if self.heads[i]:
                keep = []
                for e in sorted(self.heads[i], key=lambda e: e.fire_at):
                    if e.cancelled or (not e.ready and now - e.fire_at > 1.0):
                        continue
                    when = self._when(i, e)
                    if not e.ready or when > now:
                        keep.append(e)
                        continue
                    if abs(e.fire_at - self.left_out[i]) < SAME_NOTE:
                        continue
                    if e.skip:
                        self.left_out[i] = e.fire_at
                        self.last_skip = now
                        self.skipped += 1
                        continue
                    # Too late to count, or the note that was just pressed.
                    if now - when > 0.08 or e.fire_at - self.planned[i] < SAME_NOTE:
                        continue
                    if self.held[i]:
                        out.append((i, False, 0.0))
                    out.append((i, True, now - when))
                    self.nudged[i] = when - e.fire_at
                    self.held[i], self.planned[i], self.pressed_at[i] = True, e.fire_at, now
                    self.long[i] = False
                self.heads[i] = keep
            if not self.held[i]:
                continue
            # Let go in time for the next note in this lane, so the game sees two presses.
            gap = min((e.fire_at for e in self.heads[i] if e.ready), default=now + 9.0) - self.pressed_at[i]
            up_time = min(0.04 if gap < 0.16 else 0.025, gap * 0.45)
            if now - self.pressed_at[i] >= max(0.012, gap - up_time):
                self.held[i] = self.long[i] = False
                out.append((i, False, 0.0))
            elif now - self.pressed_at[i] >= self.min_hold:
                # The trail starts behind the disc, so look from there on.
                start = self.planned[i] + 2.0 * tracker.radius / tracker.speed
                if not self.long[i]:
                    # Long only when the trail is there the whole way.
                    first, last = start + 0.01, max(self.planned[i] + LONG_NOTE, start + 0.1)
                    steps = max(2, int((last - first) / 0.03))
                    self.long[i] = all(tracker.trail_between(
                        i, first + k * (last - first) / steps, first + k * (last - first) / steps + 0.03, now)
                        for k in range(steps))
                going = now - self.pressed_at[i] > 0.15
                if not tracker.trail_between(i, now - 0.015, max(now, start) + 0.05, now, going):
                    self.held[i] = self.long[i] = False
                    out.append((i, False, 0.0))
        return out


class Vibrato:
    """Vibrato in bursts: held too long, the game fades it out (the trail turns pink)."""

    def __init__(self, on=1.4, rest=0.5):
        self.on, self.rest = on, rest
        self.since = None

    def wanted(self, now, long_note):
        if not long_note:
            self.since = None
            return False
        if self.since is None or now - self.since >= self.on + self.rest:
            self.since = now
        return now - self.since < self.on
