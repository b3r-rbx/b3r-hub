"""4 / 5-key rhythm engine of b3r Hub. It has no window and no hotkeys: b3r Hub starts it hidden,
sends commands as lines of JSON to its input, and shows what it reports on its output.

Commands:  {"cmd": "start" | "stop" | "record" | "quit"}   {"cmd": "set", "changes": {...}}
Reports:   {"type": "status" | "held" | "log" | "error", ...}
When b3r Hub closes or crashes, the input ends and the engine lets go of every key and quits."""
import collections
import csv
import ctypes
import json
import os
import queue
import statistics
import sys
import threading
import time
import traceback
import mss
import mss.tools

from accuracy_reader import AREA, AccuracyReader
from note_judge import (JUDGEMENTS, AccuracyKeeper, OffsetTuner, Sloppy, StarPower, judge_points,
                        read_judgement, star_ready)
from note_tracker import KeyPlanner, Tracker, Vibrato
from note_vision import disc_span, find_discs, has_vibrato_panel, lane_lines, read_columns

# Real pixels, also when Windows scales the screen.
try:
    ctypes.windll.shcore.SetProcessDpiAwareness(2)
except Exception:
    try:
        ctypes.windll.user32.SetProcessDPIAware()
    except Exception:
        pass

# name, letter, virtual key, scan code, colour
LANES = [
    ("Green (X)", "X", 0x58, 0x2D, "#44ee55"),
    ("Red (C)", "C", 0x43, 0x2E, "#ff4444"),
    ("Yellow (V)", "V", 0x56, 0x2F, "#ffdd33"),
    ("Blue (B)", "B", 0x42, 0x30, "#33bbff"),
    ("Orange (N)", "N", 0x4E, 0x31, "#ff9933"),
]

# Parts of the screen height.
RECEPTOR_Y_RATIO = 0.77778
NOTE_RADIUS_RATIO = 0.00972
SCAN_Y1_RATIO = 0.5
SCAN_Y2_RATIO = 0.7

DEFAULT_SPEED_PX_S = 680.0
MIN_HOLD_SEC = 0.03

# Keyboard input for SendInput.
PUL = ctypes.POINTER(ctypes.c_ulong)
KEYEVENTF_KEYUP = 0x0002


class KeyBdInput(ctypes.Structure):
    _fields_ = [
        ("wVk", ctypes.c_ushort),
        ("wScan", ctypes.c_ushort),
        ("dwFlags", ctypes.c_ulong),
        ("time", ctypes.c_ulong),
        ("dwExtraInfo", PUL),
    ]


class HardwareInput(ctypes.Structure):
    _fields_ = [
        ("uMsg", ctypes.c_ulong),
        ("wParamL", ctypes.c_short),
        ("wParamH", ctypes.c_ushort),
    ]


class MouseInput(ctypes.Structure):
    _fields_ = [
        ("dx", ctypes.c_long),
        ("dy", ctypes.c_long),
        ("mouseData", ctypes.c_ulong),
        ("dwFlags", ctypes.c_ulong),
        ("time", ctypes.c_ulong),
        ("dwExtraInfo", PUL),
    ]


class InputI(ctypes.Union):
    _fields_ = [("ki", KeyBdInput), ("mi", MouseInput), ("hi", HardwareInput)]


class Input(ctypes.Structure):
    _fields_ = [("type", ctypes.c_ulong), ("ii", InputI)]


user32 = ctypes.windll.user32
# Without these, window handles are cut to 32 bits.
user32.FindWindowW.restype = user32.GetForegroundWindow.restype = ctypes.c_void_p
for _name, _args in (("GetWindowTextW", (ctypes.c_void_p, ctypes.c_wchar_p, ctypes.c_int)),
                     ("FindWindowW", (ctypes.c_wchar_p, ctypes.c_wchar_p))):
    getattr(user32, _name).argtypes = _args
winmm = ctypes.windll.winmm


def send_key(vk: int, scancode: int, down: bool) -> None:
    flags = 0 if down else KEYEVENTF_KEYUP
    extra = ctypes.c_ulong(0)
    ii = InputI(ki=KeyBdInput(vk, scancode, flags, 0, ctypes.pointer(extra)))
    inp = Input(ctypes.c_ulong(1), ii)
    user32.SendInput(1, ctypes.pointer(inp), ctypes.sizeof(inp))


# Reports wait here, so a slow reader never holds up the keys.
_outbox: queue.SimpleQueue = queue.SimpleQueue()


def send(kind: str, **content) -> None:
    _outbox.put({"type": kind, **content})


def log(text: str) -> None:
    send("log", text=text)


def writer_loop() -> None:
    while (message := _outbox.get()) is not None:
        try:
            data = (json.dumps(message) + "\n").encode("ascii")
            while data:
                data = data[os.write(1, data):]
        except OSError:
            return


def build_layout(mon: dict, x_offset: int, spacing_delta: int, keys: int = 5):
    w, h = mon["width"], mon["height"]
    base_left, base_top = mon["left"], mon["top"]

    # The board is centred, and its lanes are 66px apart at 1920 wide.
    center_x = base_left + w // 2 + x_offset
    base_spacing = round(w * 66 / 1920) + spacing_delta

    y1 = base_top + int(h * SCAN_Y1_RATIO)
    y2 = base_top + int(h * SCAN_Y2_RATIO)
    y_rec = base_top + int(h * RECEPTOR_Y_RATIO)
    note_radius = h * NOTE_RADIUS_RATIO

    xs = [center_x + round((i - (keys - 1) / 2) * base_spacing) for i in range(keys)]
    pad = 4
    left = max(base_left, min(xs) - pad)
    right = min(base_left + w, max(xs) + pad + 1)
    top = max(base_top, y1 - 2)
    bottom = min(base_top + h, y2 + 3)
    region = {"left": left, "top": top, "width": right - left, "height": bottom - top}

    # From where a note leaves the scanned zone to where it must be hit.
    travel_px = y_rec - y2 + note_radius
    sensor_gap_px = float(y2 - y1)
    return xs, y1, y2, y_rec, travel_px, sensor_gap_px, region


CODE = getattr(sys, "_MEIPASS", os.path.dirname(os.path.abspath(__file__)))
HERE = sys.argv[sys.argv.index("--data") + 1] if "--data" in sys.argv[:-1] else CODE
SETTINGS_V2 = os.path.join(HERE, "settings_v2.json")
FIRST_SETTINGS = os.path.join(CODE, "settings_v2.json")
STAR_KEY = (0x20, 0x39)  # Space
VIBRATO_KEY = (0xA2, 0x1D)  # left Ctrl
ALIGN_REACH = 22  # extra pixels captured beside the outer lanes
MAX_AUTO_SHIFT = 10  # most the lanes may line themselves up by
DEFAULTS = {
    "layout": 2,
    "keys": 5,
    "x_offset": 0,
    "spacing_delta": 0,
    "tuner": 2,
    "timing_offset_ms": -21,
    "auto_timing": True,
    "hold_release_ms": 0,
    "vibrato": True,
    "great_percent": 40,
    "good_percent": 20,
    "target_accuracy": 90,
    "miss_percent": 20,
    "star_power": True,
    "auto_align": True,
    "show_overlay": True,
    "speed_px_s": DEFAULT_SPEED_PX_S,
    "require_roblox_focus": True,
    "edits": 1,
}
# The settings that are the player's own. The others are learned or found while playing.
YOURS = ("great_percent", "good_percent", "target_accuracy", "miss_percent", "vibrato", "star_power",
         "auto_timing", "auto_align", "hold_release_ms", "show_overlay", "require_roblox_focus")


def read_yours(cfg: dict) -> None:
    """Take over anything the user changed in the file."""
    try:
        with open(SETTINGS_V2, "r", encoding="utf-8") as f:
            saved = json.load(f)
    except (OSError, ValueError):
        return
    if not isinstance(saved, dict) or "edits" not in saved:
        return
    for key in YOURS:
        value = saved.get(key)
        if isinstance(DEFAULTS[key], bool):
            if isinstance(value, bool):
                cfg[key] = value
        elif isinstance(value, (int, float)) and not isinstance(value, bool):
            cfg[key] = value


def load_settings() -> dict:
    s = dict(DEFAULTS)
    try:
        with open(SETTINGS_V2 if os.path.exists(SETTINGS_V2) else FIRST_SETTINGS, "r", encoding="utf-8") as f:
            saved = json.load(f)
    except (OSError, ValueError):
        return s
    s.update({k: v for k, v in saved.items() if k in DEFAULTS})
    if saved.get("layout") != DEFAULTS["layout"]:
        s.update(x_offset=0, spacing_delta=0, layout=DEFAULTS["layout"])
    if saved.get("tuner") != DEFAULTS["tuner"]:
        s.update(timing_offset_ms=DEFAULTS["timing_offset_ms"], tuner=DEFAULTS["tuner"])
    return s


_focus = [0.0, False]  # when it was checked, and the answer


def roblox_focused(state) -> bool:
    if not state.cfg["require_roblox_focus"]:
        return True
    now = time.perf_counter()
    if now - _focus[0] > 0.1:
        buf = ctypes.create_unicode_buffer(64)
        user32.GetWindowTextW(user32.GetForegroundWindow(), buf, 64)
        _focus[0], _focus[1] = now, buf.value.strip().lower() == "roblox"
    return _focus[1]


class SharedState:
    def __init__(self, mon: dict) -> None:
        self.mon = mon
        self.cfg = load_settings()
        self.running = False
        self.start_by = 0.0  # start as soon as Roblox is in front, until this time
        self.stop_now = False
        self.record_now = False
        self.message = (0.0, "")
        self.last = (collections.Counter(), None, 0)  # hits, accuracy and notes of the last song
        self.held = [False] * 5
        self.vibrato = False
        self.can_vibrato = False
        self.planner = KeyPlanner(MIN_HOLD_SEC)
        self.tuner = OffsetTuner(self.cfg["timing_offset_ms"] / 1000.0)
        self.star = StarPower()
        self.sloppy = Sloppy(float(self.cfg["great_percent"]), float(self.cfg["good_percent"]),
                             float(self.cfg["miss_percent"]))
        self.sloppy.hold(float(self.cfg["target_accuracy"]))
        self.keeper = AccuracyKeeper()
        self.on_purpose = 0
        self.real_lost = 0
        self.verdicts = collections.Counter()
        self.pressed_total = 0
        self.presses = collections.deque(maxlen=64)
        self.tracker = None
        self.speed_px_s = float(self.cfg["speed_px_s"])
        self.fps = 0
        self.quit = False
        self.lock = threading.Lock()
        self.file_lock = threading.Lock()
        self.unsaved = 0.0
        self.send_lock = threading.Lock()
        self.rec = None
        self.diary = None
        self.strips = collections.deque(maxlen=8)
        self.hold_ends = []
        self.relayout()

    @property
    def timing_offset_ms(self) -> int:
        return self.cfg["timing_offset_ms"]

    @property
    def delay_ms(self) -> int:
        return int(self.travel_px / self.speed_px_s * 1000.0 + self.timing_offset_ms)

    def relayout(self) -> None:
        layout = build_layout(self.mon, self.cfg["x_offset"], self.cfg["spacing_delta"], self.cfg["keys"])
        widest = build_layout(self.mon, self.cfg["x_offset"], self.cfg["spacing_delta"], 5)[0]
        judge_bottom = self.mon["top"] + int(self.mon["height"] * 787 / 1080)
        with self.lock:
            self.xs, self.y1, self.y2, self.y_rec, self.travel_px, _, _ = layout
            left = max(self.mon["left"], min(widest) - ALIGN_REACH - 3)
            right = min(self.mon["left"] + self.mon["width"], max(widest) + ALIGN_REACH + 4)
            self.region = {"left": left, "top": self.y1,
                           "width": right - left, "height": judge_bottom - self.y1}
            self.sensor_h = self.y2 + 1 - self.y1
            # Rows of the picture that the judgement text runs through.
            self.judge_rows = [self.mon["top"] + int(self.mon["height"] * y / 1080) - self.y1
                               for y in range(767, 785, 3)]

    def save(self, take_edits: bool = True) -> None:
        with self.file_lock:
            if take_edits and not self.unsaved:
                read_yours(self.cfg)
            self.cfg["speed_px_s"] = round(self.speed_px_s, 1)
            try:
                with open(SETTINGS_V2, "w", encoding="utf-8") as f:
                    json.dump(self.cfg, f, indent=2)
            except OSError as e:
                self.note("Settings could not be saved.", f"Could not save settings: {e}")

    def use_settings(self) -> None:
        """Pass the hit quality settings on to the part that uses them."""
        self.sloppy.set_percent(float(self.cfg["great_percent"]), float(self.cfg["good_percent"]),
                                float(self.cfg["miss_percent"]))
        self.sloppy.hold(float(self.cfg["target_accuracy"]))

    def change(self, changes: dict) -> None:
        """A change made in the overlay: use it now and save it a moment later."""
        with self.file_lock:
            self.cfg.update(changes)
        if "timing_offset_ms" in changes or changes.get("auto_timing"):
            self.tuner = OffsetTuner(self.cfg["timing_offset_ms"] / 1000.0)
        self.use_settings()
        self.unsaved = time.perf_counter()

    @staticmethod
    def plan(great, good, miss, target) -> tuple:
        """Percentages of GREAT, GOOD, MISS and the accuracy these settings lead to."""
        trial = Sloppy(great, good, miss)
        trial.hold(target)
        a, b, c = trial.shares(steady=True)
        return 100 * a, 100 * b, 100 * c, 100 * (1 - a * Sloppy.COST["great"] - b * Sloppy.COST["good"] - c)

    def accuracy(self) -> tuple:
        """The accuracy, and whether it is the game's own number."""
        game = self.keeper.game
        if game and time.perf_counter() - game[1] < 6.0:
            return game[0], True
        return 100.0 * self.sloppy.accuracy(), False

    def accuracy_now(self) -> str:
        value, real = self.accuracy()
        return f"accuracy {value}%" if real else f"accuracy about {value:.0f}%"

    def note(self, text: str, detail: str = "") -> None:
        """Tell the user something: at the bottom of the overlay, and in the log."""
        self.message = (time.perf_counter(), text)
        log(detail or text)

    def live(self) -> dict:
        """What the overlay shows."""
        now = time.perf_counter()
        hits, accuracy, notes = self.last
        name = "last song"
        focused = roblox_focused(self)
        if self.running:
            hits, notes = self.verdicts, self.pressed_total
            accuracy, real = self.accuracy()
            accuracy, name = (accuracy, "in the game" if real else "estimate") if notes else (None, "")
            if focused:
                title, mood = "Playing", "good"
                hint = f"{notes} notes hit" if notes else "Waiting for the first note"
            else:
                title, mood, hint = "Waiting", "wait", "Click Roblox to carry on"
        elif self.cfg["require_roblox_focus"] and not user32.FindWindowW(None, "Roblox"):
            title, mood, hint = "Roblox isn't open", "", "Open it and choose a song"
        else:
            title, mood, hint = "Ready", "", "Choose a song, then press F1"
        if self.rec is not None:
            hint = "Recording. Press F7 after the song"
        with self.lock:
            r, m = dict(self.region), self.mon
            marks = {"left": r["left"], "right": r["left"] + r["width"], "lanes": list(self.xs),
                     "y1": self.y1, "y2": self.y2, "y_rec": self.y_rec}
        cfg = dict(self.cfg)
        great, good, miss, about = self.plan(cfg["great_percent"], cfg["good_percent"], cfg["miss_percent"],
                                             cfg["target_accuracy"])
        return {"title": title, "mood": mood, "hint": hint, "accuracy": accuracy, "accuracy_name": name,
                "running": self.running, "recording": self.rec is not None, "focused": focused, "notes": notes,
                "hits": {"perfect": hits["PERFECT"], "great": hits["GREAT"], "good": hits["GOOD"],
                         "miss": hits["MISS"] + hits["WRONG"]},
                "board": "4 keys, bass" if cfg["keys"] == 4 else "5 keys",
                "message": self.message[1] if now - self.message[0] < 7.0 else "",
                "plan": {"great": great, "good": good, "miss": miss, "accuracy": about},
                # Places a window must not cover: the notes, and the game's accuracy.
                "keep_clear": [[r["left"], r["top"], r["left"] + r["width"], r["top"] + r["height"]],
                               [m["left"] + m["width"] - 72, m["top"] + m["height"] - 52,
                                m["left"] + m["width"], m["top"] + m["height"]]],
                "marks": marks, "settings": cfg}


# Call the next three only while holding send_lock.
def _set_key(state, lane: int, down: bool) -> None:
    _, _, vk, sc, _ = LANES[lane]
    send_key(vk, sc, down)
    state.held[lane] = down


def _set_vibrato(state, down: bool) -> None:
    if down != state.vibrato:
        send_key(*VIBRATO_KEY, down)
        state.vibrato = down
        _log(state, time.perf_counter(), "vibrato", -1, 0, int(down), 0)


def release_all(state) -> None:
    with state.send_lock:
        state.planner.clear()
        _set_vibrato(state, False)
        for i in range(5):
            if state.held[i]:
                _set_key(state, i, False)


def _log(state, *row) -> None:
    rec = state.rec if state.rec is not None else state.diary
    if rec is not None and len(rec) < 400000:
        rec.append(row)


def sender_loop(state) -> None:
    bursts = Vibrato()
    star_up = 0.0
    try:
        while not state.quit:
            if state.running and state.tracker is not None:
                now = time.perf_counter()
                with state.send_lock:
                    for lane, down, late in state.planner.step(now, state.tracker):
                        if down and not roblox_focused(state):
                            continue
                        if not down and not state.held[lane]:
                            continue
                        _set_key(state, lane, down)
                        if down:
                            state.star.pressed(now)
                            state.pressed_total += 1
                            nudge = state.planner.nudged[lane]
                            shifted = abs(nudge) > 0.001
                            state.on_purpose += shifted
                            state.real_lost += state.sloppy.cost(nudge)
                            if state.presses and now - state.presses[-1][0] < 0.02:
                                if shifted or state.presses[-1][2]:
                                    state.presses[-1] = (now, 0, "mixed")
                            else:
                                state.presses.append((now, state.tuner.side(now), nudge if shifted else ""))
                        if (not down and state.rec is not None and len(state.hold_ends) < 150
                                and now - state.planner.pressed_at[lane] > 0.25):
                            state.hold_ends.append((now, lane, list(state.strips)[-6::2]))
                        _log(state, now, "press" if down else "release", lane, 0, int(down),
                             round(late * 1000, 2))
                    _set_vibrato(state, bool(state.cfg["vibrato"]) and state.can_vibrato
                                 and roblox_focused(state) and bursts.wanted(
                                     now, any(h and n for h, n in zip(state.held, state.planner.long))))
                    nexts = [e.fire_at for lane in state.planner.heads for e in lane if e.ready and not e.cancelled]
                    use_star = (state.cfg["star_power"] and roblox_focused(state)
                                and state.star.should_fire(now, min(nexts, default=None)))
                if use_star:
                    send_key(*STAR_KEY, True)
                    star_up = now + 0.04
                    _log(state, now, "star", -1, 0, 1, 0)
                    state.note("Star Power used", f"[STAR POWER] used at a streak of about {state.star.streak}")
            if star_up and time.perf_counter() >= star_up:
                send_key(*STAR_KEY, False)
                star_up = 0.0
            time.sleep(0.0005 if state.running or star_up else 0.01)
    finally:
        if star_up:
            send_key(*STAR_KEY, False)
        release_all(state)


class AutoAlign:
    """Measures the real centre of note discs, whatever their colour, and corrects the
    lanes only when all the lanes agree."""

    def __init__(self) -> None:
        self.reset(5)

    def reset(self, keys: int) -> None:
        self.keys = keys
        self.off = [collections.deque(maxlen=15) for _ in range(keys)]
        self.next_at = [0.0] * keys

    def feed(self, now, raw, stride, columns, pxs, scale) -> None:
        for lane, px in enumerate(pxs):
            if now < self.next_at[lane]:
                continue
            for bottom, top in find_discs(columns[lane], int(15 * scale)):
                if top > 1 and bottom < len(columns[lane]) - 2 and bottom - top >= 18 * scale:
                    span = disc_span(raw, (bottom + top) // 2 * stride, stride, px, scale)
                    if span:
                        self.off[lane].append((span[0] + span[1]) / 2 - px)
                        self.next_at[lane] = now + 0.15
                    break

    def result(self):
        """(shift, spacing) in px, or None until there is enough evidence."""
        if any(len(o) < 5 for o in self.off):
            return None
        mid = [statistics.median(o) for o in self.off]
        place = [i - (self.keys - 1) / 2 for i in range(self.keys)]
        shift = sum(mid) / self.keys
        spacing = sum(p * d for p, d in zip(place, mid)) / sum(p * p for p in place)
        if any(abs(d - shift - p * spacing) > 1.0 for p, d in zip(place, mid)):
            return 0, 0
        return round(shift), round(spacing)


def snapshot_loop(state, folder: str, rec: list) -> None:
    m = state.mon
    reg = {"left": m["left"] + int(m["width"] * 0.3), "top": m["top"] + int(m["height"] * 0.2),
           "width": int(m["width"] * 0.4), "height": int(m["height"] * 0.75)}
    mss_cls = getattr(mss, "MSS", mss.mss)
    with mss_cls() as sct:
        # Around the judgement text and the board above it.
        words = {"left": m["left"] + int(m["width"] * 0.41), "top": m["top"] + int(m["height"] * 0.31),
                 "width": int(m["width"] * 0.28), "height": int(m["height"] * 0.17)}
        for n in range(130):
            if state.rec is not rec or state.quit:
                return
            if roblox_focused(state):
                img = sct.grab(reg)
                _log(state, time.perf_counter(), "shot", n, 0, 0, 0)
                mss.tools.to_png(img.rgb, img.size, level=1, output=os.path.join(folder, f"shot_{n:03d}.png"))
            for k in range(5):
                time.sleep(1.0)
                if state.rec is not rec or state.quit:
                    return
                if state.running and roblox_focused(state):
                    img = sct.grab(words)
                    _log(state, time.perf_counter(), "judge", n * 5 + k, 0, 0, 0)
                    mss.tools.to_png(img.rgb, img.size, level=1,
                                     output=os.path.join(folder, f"judge_{n * 5 + k:03d}.png"))


def toggle_recording(state, tracker) -> None:
    if state.rec is None:
        state.rec_folder = os.path.join(HERE, "recordings", time.strftime("%Y%m%d_%H%M%S"))
        os.makedirs(state.rec_folder, exist_ok=True)
        rec = []
        state.rec = tracker.log = rec
        threading.Thread(target=snapshot_loop, args=(state, state.rec_folder, rec), daemon=True).start()
        state.note("Recording started")
        return
    rec, state.rec, tracker.log = state.rec, None, state.diary
    with open(os.path.join(state.rec_folder, "events.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["time", "type", "lane", "id", "down_or_head", "y_or_late_ms"])
        w.writerows(list(rec))
    # The last moments of holds, to see why a key was let go.
    ends, state.hold_ends = state.hold_ends, []
    for n, (when, lane, strips) in enumerate(ends):
        for t, raw, w, h in strips:
            rgb = bytearray(w * h * 3)
            rgb[0::3], rgb[1::3], rgb[2::3] = raw[2::4], raw[1::4], raw[0::4]
            name = f"hold_{n:03d}_lane{lane}_{when - t:.2f}s_before.png"
            mss.tools.to_png(bytes(rgb), (w, h), level=1, output=os.path.join(state.rec_folder, name))
    info = {"settings": state.cfg, "monitor": state.mon, "xs": state.xs, "y1": state.y1, "y2": state.y2,
            "y_rec": state.y_rec, "speed": state.speed_px_s, "capture_hz": state.fps}
    with open(os.path.join(state.rec_folder, "info.json"), "w", encoding="utf-8") as f:
        json.dump(info, f, indent=2)
    state.note("Recording saved", f"[RECORDING SAVED] {state.rec_folder}")


def save_diary(state) -> None:
    """Writes last_song.csv, so a miss can be looked into without having recorded."""
    rows, state.diary = state.diary, None
    if not rows or state.pressed_total < 30:
        return
    try:
        with open(os.path.join(HERE, "last_song.csv"), "w", newline="", encoding="utf-8") as f:
            w = csv.writer(f)
            w.writerow(["time", "type", "lane", "id", "down_or_head", "y_or_late_ms"])
            w.writerows(list(rows))
    except OSError as e:
        log(f"Could not save last_song.csv: {e}")


def accuracy_loop(state) -> None:
    """Reads the game's own accuracy about once a second, apart from everything time critical."""
    if (state.mon["width"], state.mon["height"]) != (1920, 1080):
        state.note("Accuracy is an estimate: the game's number needs a 1920x1080 screen.")
        return
    reader, last, told = AccuracyReader(), None, False
    area = dict(AREA, left=AREA["left"] + state.mon["left"], top=AREA["top"] + state.mon["top"])
    folder, kept = os.path.join(HERE, "recordings", "_accuracy"), set()
    mss_cls = getattr(mss, "MSS", mss.mss)
    with mss_cls() as sct:
        while not state.quit:
            time.sleep(0.8)
            if not state.running or not roblox_focused(state):
                last = None
                continue
            img = sct.grab(area)
            t = time.perf_counter()
            value, score = reader.read(img.raw)
            _log(state, t, "accuracy", -1, 0, -1 if value is None else value, round(score, 3))
            # Keeps one small picture of each number, to check the reading with.
            name = f"{'unsure' if value is None else value}_{int(score * 20) * 5 if value is None else ''}"
            if score > 0.4 and name not in kept and len(kept) < 120:
                kept.add(name)
                try:
                    os.makedirs(folder, exist_ok=True)
                    mss.tools.to_png(img.rgb, img.size, output=os.path.join(folder, name + ".png"))
                except OSError:
                    pass
            # Two readings in a row must agree.
            if value is not None and last is not None and abs(value - last) <= 1:
                with state.send_lock:
                    state.keeper.read(t, value)
                if not told:
                    told = True
                    log(f"[ACCURACY] reading the game's own number: {value}%")
            last = value


def print_result(state) -> None:
    total = sum(state.verdicts.values())
    if state.pressed_total:
        state.last = (collections.Counter(state.verdicts), state.accuracy()[0], state.pressed_total)
    if total >= 10:
        shares = ", ".join(f"{name} {100 * state.verdicts[name] / total:.0f}%" for name in JUDGEMENTS
                           if state.verdicts[name])
        log(f"[RESULT] {state.pressed_total} notes pressed, {state.on_purpose} shifted and {state.planner.skipped} left out on purpose | {state.accuracy_now()} | {shares} | offset {state.cfg['timing_offset_ms']:+d}ms")
    state.verdicts.clear()


def worker_loop(state) -> None:
    tracker = Tracker(state.y1, state.y2 + 1, state.y_rec, state.mon["height"] * NOTE_RADIUS_RATIO,
                      state.speed_px_s)
    state.tracker = tracker
    scale = state.mon["height"] / 1080.0
    align = AutoAlign()
    last_strip = last_panel = last_board = last_star = last_judged = 0.0
    other_board = 0
    mon = state.mon
    panel = {"left": mon["left"] + int(mon["width"] * 1184 / 1920), "top": mon["top"] + int(mon["height"] * 530 / 1080),
             "width": int(mon["width"] * 144 / 1920), "height": int(mon["height"] * 24 / 1080)}
    frames, fps_timer = 0, time.perf_counter()

    def apply_layout():
        state.relayout()
        tracker.set_geometry(state.y1, state.y2 + 1, state.y_rec, state.mon["height"] * NOTE_RADIUS_RATIO)

    def stop():
        state.running = False
        release_all(state)
        state.fps = 0
        state.save()
        print_result(state)
        tracker.log = state.rec
        save_diary(state)
        log("Rhythm stopped")

    mss_cls = getattr(mss, "MSS", mss.mss)
    with mss_cls() as sct:
        try:
            while not state.quit:
                now = time.perf_counter()
                if state.stop_now:
                    state.stop_now = False
                    if state.running:
                        stop()
                if state.start_by and (state.running or now > state.start_by):
                    if not state.running:
                        state.note("Could not switch to Roblox. Click it and press F1.")
                    state.start_by = 0.0
                if state.record_now:
                    state.record_now = False
                    toggle_recording(state, tracker)

                focused = roblox_focused(state)
                if not focused:
                    if any(state.held) or state.vibrato:
                        release_all(state)
                    time.sleep(0.015)
                    continue

                if state.start_by:
                    state.start_by = 0.0
                    tracker.reset()
                    align.reset(state.cfg["keys"])
                    with state.send_lock:
                        state.planner.clear()
                    frames, fps_timer = 0, now
                    if not state.unsaved:
                        read_yours(state.cfg)
                    state.use_settings()
                    state.planner.skipped = state.real_lost = 0
                    state.keeper.reset()
                    state.star.reset()
                    state.verdicts.clear()
                    state.pressed_total = state.on_purpose = 0
                    state.diary = []
                    if state.rec is None:
                        tracker.log = state.diary
                    state.running = True
                    log(f"[RUNNING] on purpose: GREAT {state.cfg['great_percent']:g}%, GOOD {state.cfg['good_percent']:g}%, "
                        + (f"holding {state.cfg['target_accuracy']:g}% accuracy" if state.cfg["target_accuracy"]
                           else f"MISS {state.cfg['miss_percent']:g}%"))

                if not state.running:
                    time.sleep(0.015)
                    continue

                reg = state.region
                img = sct.grab(reg)
                t = time.perf_counter()
                raw, stride, height = img.raw, img.width * 4, state.sensor_h

                # Bass has 4 lanes, the others 5: see which lane lines are on the screen.
                if t - last_board > 0.2:
                    last_board = t
                    clear = {}
                    for keys in (4, 5):
                        spots = build_layout(mon, state.cfg["x_offset"], state.cfg["spacing_delta"], keys)[0]
                        clear[keys] = lane_lines(raw, stride, height, [x - reg["left"] for x in spots], scale)
                    now_keys = state.cfg["keys"]
                    other = 9 - now_keys
                    other_board = other_board + 1 if clear[other] > 0.4 and clear[other] > 3 * clear[now_keys] else 0
                    if other_board >= 2:
                        other_board = 0
                        release_all(state)
                        state.cfg["keys"] = other
                        apply_layout()
                        with state.send_lock:
                            tracker.reset()
                        align.reset(other)
                        last_panel = 0.0
                        state.save()
                        state.note("Bass board found: 4 keys" if other == 4 else "5 key board found", f"[{other}-KEY BOARD] lanes X={state.xs}")
                pxs = [x - reg["left"] for x in state.xs]

                auto = state.cfg["auto_timing"]
                tracker.offset = state.tuner.current(t) if auto else state.cfg["timing_offset_ms"] / 1000.0
                tracker.release_extra = state.cfg["hold_release_ms"] / 1000.0
                columns = read_columns(raw, stride, height, pxs, scale, state.held)
                if state.rec is not None and t - last_strip > 0.12:
                    last_strip = t
                    state.strips.append((t, bytes(raw), img.width, img.height))
                with state.send_lock:
                    new = tracker.update(t, columns)
                    state.keeper.count(t, state.pressed_total + state.planner.skipped,
                                       state.planner.skipped + state.real_lost)
                    state.sloppy.total, state.sloppy.lost = state.keeper.totals()
                    state.planner.add(new, state.sloppy)
                if len(tracker.history) >= 4:
                    state.speed_px_s = tracker.speed

                # The judgement of a press shows up about 65ms later.
                while state.presses and t - state.presses[0][0] >= 0.065:
                    pressed, side, shifted = state.presses.popleft()
                    # Only a press with nothing close to it can be blamed for the judgement.
                    alone = pressed - last_judged > 0.11 and not (
                        state.presses and state.presses[0][0] - pressed < 0.11)
                    last_judged = pressed
                    if t - pressed > 0.11 or (state.presses and state.presses[0][0] - pressed < 0.055):
                        continue
                    spots = judge_points(mon["left"] + mon["width"] // 2 - reg["left"], pxs, scale)
                    verdict = read_judgement(raw, stride, state.judge_rows, spots)
                    # A MISS right after a note that was left out belongs to that note.
                    if verdict is None or (verdict == "MISS" and -0.1 < pressed - state.planner.last_skip < 0.45):
                        continue
                    state.verdicts[verdict] += 1
                    if verdict in ("MISS", "WRONG"):
                        state.real_lost += 1
                    elif not shifted and verdict != "PERFECT":
                        state.real_lost += Sloppy.COST[verdict.lower()]
                    state.star.judged(verdict)
                    _log(state, t, "judged", list(JUDGEMENTS).index(verdict), 0, 2 if shifted else side,
                         round(tracker.offset * 1000, 1))
                    if shifted:
                        if shifted != "mixed" and alone:
                            state.sloppy.feed(verdict, shifted)
                    elif auto and alone:
                        news = state.tuner.feed(verdict, side)
                        if news:
                            state.cfg["timing_offset_ms"] = round(state.tuner.offset * 1000)
                            state.save()
                            state.note(f"Timing adjusted to {state.cfg['timing_offset_ms']:+d} ms", f"[TIMING] {news}")

                if state.cfg["auto_align"]:
                    align.feed(t, raw, stride, columns, pxs, scale)
                    found = align.result()
                    if found:
                        align.reset(state.cfg["keys"])
                        dx, dw = found
                        if (dx or dw) and (abs(state.cfg["x_offset"] + dx)
                                           + 2 * abs(state.cfg["spacing_delta"] + dw)) <= MAX_AUTO_SHIFT:
                            state.cfg["x_offset"] += dx
                            state.cfg["spacing_delta"] += dw
                            apply_layout()
                            state.save()
                            log(f"[AUTO-ALIGN] lanes moved {dx:+d}px, spacing {dw:+d}px")

                # Taking a second picture takes time, so never while a key is down.
                if t - last_panel > (4.0 if state.can_vibrato else 1.5) and not any(state.held):
                    last_panel = t
                    # The panel sits further left on the narrower bass board.
                    spot = dict(panel)
                    if state.cfg["keys"] == 4:
                        spot["left"] -= round(mon["width"] * 33 / 1920)
                    pic = sct.grab(spot)
                    found = has_vibrato_panel(pic.raw, pic.width, pic.height)
                    if found != state.can_vibrato:
                        state.can_vibrato = found
                        log(f"[VIBRATO {'ON' if found else 'OFF'}] for this instrument")

                # Is Star Power ready?
                if state.cfg["star_power"] and t - last_star > 0.5:
                    last_star = t
                    half = 33 if state.cfg["keys"] == 4 else 0
                    strip = sct.grab({"left": mon["left"] + int(mon["width"] * (1160 - half) / 1920),
                                      "top": mon["top"] + int(mon["height"] * 301 / 1080),
                                      "width": int(mon["width"] * 140 / 1920),
                                      "height": max(4, int(mon["height"] * 10 / 1080))})
                    state.star.see(t, star_ready(strip.raw))

                frames += 1
                if t - fps_timer >= 0.5:
                    state.fps = int(frames / (t - fps_timer))
                    frames, fps_timer = 0, t
        finally:
            state.quit = True
            print_result(state)
            save_diary(state)
            if state.rec is not None:
                toggle_recording(state, tracker)
            release_all(state)
            state.save()


def listen_loop(state) -> None:
    """Commands from b3r Hub. Reads the input directly: a thread that waits inside sys.stdin
    would get in the way when Python closes."""
    # os.read, because a buffered reader blocks Python from closing.
    waiting = b""
    while not state.quit:
        try:
            data = os.read(0, 65536)
        except OSError:
            data = b""
        if not data:
            break
        *lines, waiting = (waiting + data).split(b"\n")
        for line in lines:
            try:
                message = json.loads(line)
                command = message["cmd"]
            except (ValueError, KeyError, TypeError):
                continue
            if command == "start":
                state.start_by = time.perf_counter() + 3.0
            elif command == "stop":
                state.start_by, state.stop_now = 0.0, True
            elif command == "record":
                state.record_now = True
            elif command == "set":
                state.change({k: v for k, v in message.get("changes", {}).items()
                              if k in YOURS or k == "timing_offset_ms"})
            elif command == "quit":
                state.quit = True
    state.quit = True


def report_loop(state) -> None:
    """Tells b3r Hub what is going on, and saves changed settings a moment later."""
    held, turn = None, 0
    while not state.quit:
        if state.held != held:
            held = list(state.held)
            send("held", held=held)
        if turn % 6 == 0:
            send("status", **state.live())
        turn += 1
        if state.unsaved and time.perf_counter() - state.unsaved > 0.5:
            state.unsaved = 0.0
            state.save(take_edits=False)
        time.sleep(0.033)
    if state.unsaved:
        state.unsaved = 0.0
        state.save(take_edits=False)


def already_running() -> bool:
    """Two macros at once would press every key twice."""
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.CreateMutexW.restype = ctypes.c_void_p
    kernel.CreateMutexW.argtypes = (ctypes.c_void_p, ctypes.c_int, ctypes.c_wchar_p)
    already_running.handle = kernel.CreateMutexW(None, 0, "RhythmMacro_one_at_a_time")
    return ctypes.get_last_error() == 183


def report(kind, error, trace) -> None:
    """Keep the details of an error in a file, and tell b3r Hub."""
    text = "".join(traceback.format_exception(kind, error, trace))
    try:
        with open(os.path.join(HERE, "error.log"), "a", encoding="utf-8") as f:
            f.write(time.strftime("%Y-%m-%d %H:%M:%S\n") + text + "\n")
    except OSError:
        pass
    send("error", text=f"Something went wrong: {error}. The details are in error.log (Open files).")


def run() -> None:
    if already_running():
        send("error", text="The old Rhythm Macro is still open. Close it with F8, then press Start.")
        return
    sys.setswitchinterval(0.0005)
    winmm.timeBeginPeriod(1)
    mss_cls = getattr(mss, "MSS", mss.mss)
    with mss_cls() as sct:
        mon = dict(sct.monitors[1])
    state = SharedState(mon)

    def failed(e) -> None:
        report(e.exc_type, e.exc_value, e.exc_traceback)
        state.quit = True
    threading.excepthook = failed

    threading.Thread(target=listen_loop, args=(state,), daemon=True).start()
    threads = [threading.Thread(target=f, args=(state,), daemon=True)
               for f in (worker_loop, sender_loop, accuracy_loop, report_loop)]
    for t in threads:
        t.start()
    while not state.quit:
        time.sleep(0.05)
    for t in threads:
        t.join(timeout=1.5)
    winmm.timeEndPeriod(1)


def main() -> None:
    os.makedirs(HERE, exist_ok=True)
    writer = threading.Thread(target=writer_loop, daemon=True)
    writer.start()
    try:
        run()
    except Exception:
        report(*sys.exc_info())
    _outbox.put(None)
    writer.join(timeout=1.0)


if __name__ == "__main__":
    main()
