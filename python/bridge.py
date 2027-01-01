# Runs inside the bundled interpreter. Talks to Workbench with one JSON object per line.
import _thread, ast, json, math, os, queue, sys, threading, time, traceback, types

_wire = os.fdopen(os.dup(1), "w", encoding="ascii", newline="\n")
os.dup2(os.open(os.devnull, os.O_WRONLY), 1)   # native prints must not corrupt the protocol
_lock = threading.Lock()

def _send(kind, **data):
    data["t"] = kind
    with _lock:
        _wire.write(json.dumps(data) + "\n")
        _wire.flush()

class _Stream:
    """Batches text so tight print loops stay responsive, and bounds output per command."""
    encoding, errors, LIMIT = "utf-8", "replace", 400000
    def __init__(self, kind): self.kind, self.parts, self.size, self.used, self.last = kind, [], 0, 0, 0
    def write(self, s):
        s = str(s)
        self.used += len(s)
        if self.used - len(s) < self.LIMIT:
            self.parts.append(s); self.size += len(s)
            if self.used >= self.LIMIT: self.parts.append("\n[output truncated]\n")
        if self.size > 8192 or time.monotonic() - self.last > .05: self.flush()
        return len(s)
    def flush(self):
        text, self.parts, self.size, self.last = "".join(self.parts), [], 0, time.monotonic()
        if text: _send(self.kind, s=text)
    def isatty(self): return False
    def writable(self): return True

class _NoInput:
    def readline(self, *a): raise EOFError("input() is not available. Assign the value to a variable instead.")
    read = readline
    def isatty(self): return False

_commands = queue.Queue()
_source = sys.stdin
_busy = False

def _reader():
    for line in _source:
        m = json.loads(line)
        if m["op"] == "stop":
            if _busy: _thread.interrupt_main()
        else: _commands.put(m)
    os._exit(0)                                # Workbench closed or crashed

sys.stdout, sys.stderr, sys.stdin = _Stream("out"), _Stream("err"), _NoInput()
try:
    import numpy as np
except ImportError:
    np = None
if np is not None: np.set_printoptions(linewidth=100, threshold=200, precision=5, suppress=True)

# Plotting. Each plot() replaces the figure unless hold(True) is set.
class _Figure:
    def __init__(self): self.series, self.title, self.x, self.y, self.hold = [], "", "", "", False
_fig = _Figure()

def _numbers(v):
    v = v.tolist() if hasattr(v, "tolist") else list(v)
    return [float(i) if math.isfinite(float(i)) else None for i in v]

def _thin(x, y, limit=6000):
    if len(x) <= limit: return x, y
    keep, step = [], max(2, 2 * len(x) // limit)
    for i in range(0, len(x), step):           # keep both extremes of every bucket
        block = [k for k in range(i, min(i + step, len(x))) if y[k] is not None]
        if block: keep += sorted({min(block, key=y.__getitem__), max(block, key=y.__getitem__)})
    return [x[k] for k in keep], [y[k] for k in keep]

def _draw():
    _send("plot", title=_fig.title, x=_fig.x, y=_fig.y, series=_fig.series)

def plot(*data, label=None):
    """plot(y), plot(x, y) or plot(x1, y1, x2, y2, ...)"""
    if not data: raise TypeError("plot() needs data")
    pairs = [(range(len(data[0])), data[0])] if len(data) == 1 else list(zip(data[::2], data[1::2]))
    if len(data) > 1 and len(data) % 2: raise TypeError("plot() needs x and y for every line")
    new = []
    for x, y in pairs:
        x, y = _numbers(x), _numbers(y)
        if len(x) != len(y): raise ValueError("x has %d values but y has %d" % (len(x), len(y)))
        if None in x: raise ValueError("x values must be finite")
        if not x: raise ValueError("nothing to plot")
        x, y = _thin(x, y)
        new.append({"label": label or "", "x": x, "y": y})
    if not _fig.hold: _fig.series, _fig.title, _fig.x, _fig.y = [], "", "", ""
    if len(_fig.series) + len(new) > 12: raise ValueError("A figure holds up to 12 lines")
    _fig.series += new
    _draw()

def title(text): _fig.title = str(text); _draw()
def xlabel(text): _fig.x = str(text); _draw()
def ylabel(text): _fig.y = str(text); _draw()
def hold(on=True): _fig.hold = bool(on)
def legend(*names):
    for s, n in zip(_fig.series, names): s["label"] = str(n)
    _draw()
def figure():
    _fig.__init__(); _draw()

class Recording:
    """One project recording: time (ms), target, measured (rpm), duty (%), ready, start."""
    def __init__(self, d):
        self.name, self.start_check, self.speed_check = d["name"], d["start_check"], d["speed_check"]
        for k in ("time", "target", "measured", "duty", "ready", "start"):
            setattr(self, k, np.array(d[k], float) if np is not None else d[k])
    def __len__(self): return len(self.time)
    def __repr__(self): return "<Recording %s, %d samples>" % (self.name, len(self))

_base = dict(__name__="__main__", __builtins__=__builtins__, np=np, math=math, plot=plot, title=title,
             xlabel=xlabel, ylabel=ylabel, legend=legend, hold=hold, figure=figure)
_space = dict(_base)

def _span(v):
    if v.dtype.kind not in "iuf": return ""
    good = v[np.isfinite(v)]
    return "min %.6g, max %.6g" % (good.min(), good.max()) if good.size else "no finite values"

def _preview(v):
    try:
        if np is not None and isinstance(v, np.ndarray):
            return "x".join(map(str, v.shape)) or "scalar", _span(v) if v.size > 6 else np.array2string(v, separator=", ").replace("\n", " ")
        size = str(len(v)) if hasattr(v, "__len__") and not isinstance(v, str) else "1"
        if isinstance(v, (list, tuple, dict, set)) and len(v) > 20: return size, ""
        return size, repr(v)[:160].replace("\n", " ")
    except Exception: return "?", ""

def _variables():
    rows = []
    for k, v in list(_space.items()):
        if k.startswith("_") or _base.get(k, _base) is v or isinstance(v, (types.ModuleType, types.FunctionType, types.BuiltinFunctionType, type)): continue
        size, text = _preview(v)
        rows.append([k, type(v).__name__, size, text])
    _send("vars", rows=sorted(rows, key=lambda r: r[0].lower())[:400])

def _execute(code, name, show):
    tree = ast.parse(code, name)
    last = tree.body.pop() if show and tree.body and isinstance(tree.body[-1], ast.Expr) else None
    exec(compile(tree, name, "exec"), _space)
    if last is None: return
    value = eval(compile(ast.Expression(last.value), name, "eval"), _space)
    if value is None: return
    _space["ans"] = value
    if not code.rstrip().endswith(";"): print(repr(value))

def _main():
    global _busy
    _send("ready", python=sys.version.split()[0], numpy=np.__version__ if np is not None else "")
    while True:
        try: m = _commands.get(timeout=.5)
        except queue.Empty: continue
        except KeyboardInterrupt: continue      # late stop request
        ok = True
        if m["op"] == "data":
            _space["runs"] = [Recording(d) for d in m["runs"]]
            _space["run"] = _space["runs"][m["active"]] if _space["runs"] else None
            _variables(); continue
        if m["op"] == "active":
            _space["run"] = _space["runs"][m["active"]]; _variables(); continue
        sys.stdout.used = sys.stderr.used = 0
        try:
            try:
                _busy = True
                if m.get("folder"): os.chdir(m["folder"])
                _execute(m["code"], m["name"], m["show"])
            finally: _busy = False
        except SystemExit: pass
        except KeyboardInterrupt: ok = False; sys.stderr.write("Stopped.\n")
        except BaseException as e:
            ok = False
            tb = e.__traceback__
            while tb and tb.tb_frame.f_code.co_filename != m["name"]: tb = tb.tb_next
            sys.stderr.write("".join(traceback.format_exception(type(e), e, tb)))
        sys.stdout.flush(); sys.stderr.flush()
        _variables(); _send("done", ok=ok)

threading.Thread(target=_reader, daemon=True).start()
_main()
