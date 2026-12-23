#!/usr/bin/env python3
"""Exercise data/scripts/hdr_auto.lua against the real libmpv, headlessly.

Why this exists
---------------
The HDR rule is "never stack RTX HDR on an HDR source, and never guess when the
source metadata is not ready". That is a decision about `video-params`, not a
string in C#, so a test that fakes the properties would be testing the fake.
This harness creates the real libmpv client, loads the real script, loads real
SDR/HDR10/Dolby Vision fixtures and reads the script's own diagnostic log.

It never creates a window: `vo=null`, `ao=null`, `idle=yes`, no input bindings.
The filter itself cannot initialise under `vo=null`, so the assertions are about
the script's decision log (`src=... want=...`) and the commands it issues
(`appended @hdr` / `removed @hdr`), which are the parts the rule lives in.

Usage
-----
    python tools/test-hdr-auto.py
    python tools/test-hdr-auto.py --libmpv C:\\Apps\\mpvw\\mpv-2.dll
    python tools/test-hdr-auto.py --sdr <file> --hdr <file> --dv <file>

The default fixtures are the ones this workspace already measured. A clean
checkout without them can pass `--allow-missing` to skip only those cases; every
case that can run still runs and still exits non-zero on failure.
"""

import argparse
import ctypes
import os
import pathlib
import shutil
import sys
import tempfile
import time


REPO = pathlib.Path(__file__).resolve().parents[1]
DEFAULT_SCRIPT = REPO / "data" / "scripts" / "hdr_auto.lua"
DEFAULT_LIBMPV = pathlib.Path(r"C:\Apps\mpvw\mpv-2.dll")
EVIDENCE = REPO.parent / "evidence"
DEFAULT_SDR = EVIDENCE / "2026-12-07-stage4c-dolby-vision" / "media" / "sdr-1080p24.mp4"
DEFAULT_HDR = EVIDENCE / "2026-12-07-stage4c-dolby-vision" / "media" / "hdr10-1080p24.mkv"
DEFAULT_DV = EVIDENCE / "2026-12-07-stage4c-dolby-vision" / "media" / "dovi-p5.mp4"


class Mpv:
    def __init__(self, libmpv: pathlib.Path, config_dir: pathlib.Path, script: pathlib.Path,
                 display_kind: str = "HDR"):
        self.lib = ctypes.CDLL(str(libmpv))
        self.lib.mpv_create.restype = ctypes.c_void_p
        self.lib.mpv_set_option_string.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_char_p]
        self.lib.mpv_set_option_string.restype = ctypes.c_int
        self.lib.mpv_initialize.argtypes = [ctypes.c_void_p]
        self.lib.mpv_initialize.restype = ctypes.c_int
        self.lib.mpv_command.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.c_char_p)]
        self.lib.mpv_command.restype = ctypes.c_int
        self.lib.mpv_get_property_string.argtypes = [ctypes.c_void_p, ctypes.c_char_p]
        self.lib.mpv_get_property_string.restype = ctypes.c_void_p
        self.lib.mpv_free.argtypes = [ctypes.c_void_p]
        self.lib.mpv_set_property_string.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_char_p]
        self.lib.mpv_set_property_string.restype = ctypes.c_int
        self.lib.mpv_destroy.argtypes = [ctypes.c_void_p]

        config_dir.mkdir(parents=True, exist_ok=True)
        (config_dir / "script-opts").mkdir(exist_ok=True)
        self.config_dir = config_dir
        self.log = config_dir / "hdr_auto.log"
        self.handle = self.lib.mpv_create()
        if not self.handle:
            raise RuntimeError("mpv_create failed")
        options = {
            "config": "yes",
            "config-dir": str(config_dir),
            "vo": "null",
            "ao": "null",
            "idle": "yes",
            "terminal": "no",
            "msg-level": "all=error",
            "pause": "yes",
            "hwdec": "no",
            "input-default-bindings": "no",
            "input-vo-keyboard": "no",
        }
        for key, value in options.items():
            rc = self.lib.mpv_set_option_string(self.handle, key.encode(), str(value).encode())
            if rc != 0:
                raise RuntimeError(f"mpv option {key}={value} failed: {rc}")
        rc = self.lib.mpv_initialize(self.handle)
        if rc != 0:
            raise RuntimeError(f"mpv_initialize failed: {rc}")
        self.set("user-data/mpvw/color-kind", display_kind)
        self.command("load-script", str(script))
        # The script registers its message handlers as it loads; a message sent
        # before that is silently dropped.
        time.sleep(0.25)

    @property
    def rc(self):
        return self.lib

    def command(self, *args):
        arr = (ctypes.c_char_p * (len(args) + 1))()
        for index, arg in enumerate(args):
            arr[index] = str(arg).encode("utf-8")
        arr[len(args)] = None
        return self.lib.mpv_command(self.handle, arr)

    def get(self, name: str):
        pointer = self.lib.mpv_get_property_string(self.handle, name.encode())
        if not pointer:
            return None
        value = ctypes.cast(pointer, ctypes.c_char_p).value.decode("utf-8", "replace")
        self.lib.mpv_free(pointer)
        return value

    def set(self, name: str, value: str):
        return self.lib.mpv_set_property_string(self.handle, name.encode(), str(value).encode())

    def load(self, path: pathlib.Path):
        rc = self.command("loadfile", str(path))
        if rc != 0:
            raise RuntimeError(f"loadfile {path} failed: {rc}")
        # Wait for mpv to actually switch files. Waiting for
        # video-params/gamma alone is not enough on a second load: it is still
        # set from the previous file and the assertion races the new decoder.
        for _ in range(100):
            current = self.get("path")
            if current and pathlib.Path(current) == path:
                break
            time.sleep(0.05)
        # Let the decoder publish the new params; the script observes them.
        for _ in range(80):
            if self.get("video-params/gamma"):
                return
            time.sleep(0.05)

    def close(self):
        if self.handle:
            self.lib.mpv_destroy(self.handle)
            self.handle = None


def wait_for_log(log: pathlib.Path, needle: str, timeout: float = 5.0) -> str:
    deadline = time.monotonic() + timeout
    text = ""
    while time.monotonic() < deadline:
        if log.exists():
            text = log.read_text(encoding="utf-8", errors="replace")
            if needle in text:
                return text
        time.sleep(0.05)
    raise AssertionError(f"log {log} did not contain {needle!r}; got:\n{text[-3000:]}")


def wait_for_log_after(log: pathlib.Path, needle: str, offset: int, timeout: float = 5.0) -> str:
    deadline = time.monotonic() + timeout
    text = ""
    while time.monotonic() < deadline:
        if log.exists():
            text = log.read_text(encoding="utf-8", errors="replace")
            if needle in text[offset:]:
                return text
        time.sleep(0.05)
    raise AssertionError(f"log {log} did not contain {needle!r} after offset {offset}; got:\n{text[-3000:]}")


def wait_for_any_log(log: pathlib.Path, needles: list[str], timeout: float = 5.0) -> str:
    deadline = time.monotonic() + timeout
    text = ""
    while time.monotonic() < deadline:
        if log.exists():
            text = log.read_text(encoding="utf-8", errors="replace")
            if any(needle in text for needle in needles):
                return text
        time.sleep(0.05)
    raise AssertionError(f"log {log} did not contain any of {needles!r}; got:\n{text[-3000:]}")


def write_opts(config_dir: pathlib.Path, log: bool, mode: str = "auto"):
    path = config_dir / "script-opts" / "hdr_auto.conf"
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(f"log={'yes' if log else 'no'}\nmode={mode}\n", encoding="utf-8")


def case_idle_unknown(libmpv, script, work):
    config = work / "idle-unknown"
    write_opts(config, log=True)
    mpv = Mpv(libmpv, config, script, "HDR")
    try:
        before = mpv.get("vf")
        wait_for_log(config / "hdr_auto.log", "src=nil want=false")
        assert before is None or "@hdr" not in before
    finally:
        mpv.close()


def case_sdr_auto(libmpv, script, work, sdr):
    config = work / "sdr-auto"
    write_opts(config, log=True)
    mpv = Mpv(libmpv, config, script, "HDR")
    try:
        mpv.load(sdr)
        text = wait_for_log(config / "hdr_auto.log", "src=false want=true")
        wait_for_log(config / "hdr_auto.log", "appended @hdr")
        assert "gamma=bt.1886" in text
    finally:
        mpv.close()


def case_hdr_forced(libmpv, script, work, hdr):
    config = work / "hdr-forced"
    write_opts(config, log=True, mode="on")
    mpv = Mpv(libmpv, config, script, "HDR")
    try:
        mpv.load(hdr)
        text = wait_for_log(config / "hdr_auto.log", "src=true want=false")
        assert "gamma=pq" in text
        assert "appended @hdr" not in config.joinpath("hdr_auto.log").read_text(
            encoding="utf-8", errors="replace")
    finally:
        mpv.close()


def case_dolby_vision_forced(libmpv, script, work, dv):
    config = work / "dv-forced"
    write_opts(config, log=True, mode="on")
    mpv = Mpv(libmpv, config, script, "HDR")
    try:
        mpv.load(dv)
        text = wait_for_log(config / "hdr_auto.log", "src=true want=false")
        assert "gamma=pq" in text
    finally:
        mpv.close()


def case_sdr_hdr_sdr(libmpv, script, work, sdr, hdr):
    config = work / "sdr-hdr-sdr"
    write_opts(config, log=True)
    mpv = Mpv(libmpv, config, script, "HDR")
    log = config / "hdr_auto.log"
    try:
        mpv.load(sdr)
        wait_for_log(log, "src=false want=true")
        mpv.load(hdr)
        wait_for_log(log, "src=true want=false")
        offset = log.stat().st_size
        mpv.load(sdr)
        # The second SDR decision proves the previous HDR source was not cached:
        # the script re-reads video-params on every file-loaded. It must be
        # *after* the offset, or the first SDR line would satisfy this.
        text = wait_for_log_after(log, "src=false want=true", offset)
        decisions = [line for line in text.splitlines() if " src=false want=true" in line]
        assert len(decisions) >= 2, text[-3000:]
    finally:
        mpv.close()


def case_display_change(libmpv, script, work, sdr):
    config = work / "display-change"
    write_opts(config, log=True)
    mpv = Mpv(libmpv, config, script, "SDR")
    log = config / "hdr_auto.log"
    try:
        mpv.load(sdr)
        text = wait_for_log(log, "src=false want=false")
        assert "dh=false" in text
        assert "appended @hdr" not in text
        mpv.set("user-data/mpvw/color-kind", "HDR")
        text = wait_for_log(log, "want=true has=false dh=true")
        assert "src=false" in text
    finally:
        mpv.close()


def case_log_off(libmpv, script, work, sdr):
    config = work / "log-off"
    write_opts(config, log=False)
    mpv = Mpv(libmpv, config, script, "HDR")
    log = config / "hdr_auto.log"
    try:
        mpv.load(sdr)
        time.sleep(1.0)
        assert not log.exists() or log.stat().st_size == 0, "log was written while log=no"
    finally:
        mpv.close()


def case_log_live(libmpv, script, work, sdr):
    config = work / "log-live"
    write_opts(config, log=False)
    mpv = Mpv(libmpv, config, script, "HDR")
    log = config / "hdr_auto.log"
    try:
        mpv.load(sdr)
        time.sleep(0.8)
        assert not log.exists() or log.stat().st_size == 0
        rc = mpv.command("script-message-to", "hdr_auto", "log", "yes")
        assert rc == 0, rc
        wait_for_log(log, "log on")
        # A mode change after the switch must produce a new diagnostic line.
        mpv.command("script-message-to", "hdr_auto", "mode", "off")
        wait_for_log(log, "mode=off")
    finally:
        mpv.close()


def static_no_hdr_osd(script: pathlib.Path):
    text = script.read_text(encoding="utf-8")
    # The script comments may say OSD; the executable calls must not.
    for forbidden in ('show-text', 'osd-msg', 'osd_message'):
        assert forbidden not in text, f"{script} still contains {forbidden}"


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--libmpv", default=os.environ.get("MPVW_LIBMPV", str(DEFAULT_LIBMPV)))
    parser.add_argument("--script", default=str(DEFAULT_SCRIPT))
    parser.add_argument("--sdr", default=str(DEFAULT_SDR))
    parser.add_argument("--hdr", default=str(DEFAULT_HDR))
    parser.add_argument("--dv", default=str(DEFAULT_DV))
    parser.add_argument("--allow-missing", action="store_true",
                        help="skip a fixture-dependent case when its file is absent")
    args = parser.parse_args()

    libmpv = pathlib.Path(args.libmpv)
    script = pathlib.Path(args.script)
    if not libmpv.is_file():
        print(f"SKIP: libmpv not found: {libmpv}")
        return 0 if args.allow_missing else 1
    if not script.is_file():
        print(f"FAIL: script not found: {script}")
        return 1
    static_no_hdr_osd(script)

    fixtures = {
        "sdr": pathlib.Path(args.sdr),
        "hdr": pathlib.Path(args.hdr),
        "dv": pathlib.Path(args.dv),
    }
    missing = [name for name, path in fixtures.items() if not path.is_file()]
    if missing and not args.allow_missing:
        print("FAIL: missing fixtures: " + ", ".join(f"{k}={fixtures[k]}" for k in missing))
        return 1
    if missing:
        print("SKIP fixtures: " + ", ".join(missing))

    work = pathlib.Path(tempfile.mkdtemp(prefix="mpvw-hdr-auto-"))
    failures = []
    cases = [
        ("idle_unknown", lambda: case_idle_unknown(libmpv, script, work)),
        ("sdr_auto", lambda: case_sdr_auto(libmpv, script, work, fixtures["sdr"])),
        ("hdr_forced", lambda: case_hdr_forced(libmpv, script, work, fixtures["hdr"])),
        ("dolby_vision_forced", lambda: case_dolby_vision_forced(libmpv, script, work, fixtures["dv"])),
        ("sdr_hdr_sdr", lambda: case_sdr_hdr_sdr(libmpv, script, work, fixtures["sdr"], fixtures["hdr"])),
        ("display_change", lambda: case_display_change(libmpv, script, work, fixtures["sdr"])),
        ("log_off", lambda: case_log_off(libmpv, script, work, fixtures["sdr"])),
        ("log_live", lambda: case_log_live(libmpv, script, work, fixtures["sdr"])),
    ]
    for name, run in cases:
        needs = []
        if name in ("sdr_auto", "sdr_hdr_sdr", "display_change", "log_off", "log_live"):
            needs.append("sdr")
        if name in ("hdr_forced", "sdr_hdr_sdr"):
            needs.append("hdr")
        if name == "dolby_vision_forced":
            needs.append("dv")
        if any(fixtures[k] in missing for k in needs):
            print(f"SKIP {name}: missing fixture")
            continue
        try:
            run()
            print(f"PASS {name}")
        except Exception as ex:  # noqa: BLE001 - a harness reports, it does not crash
            failures.append((name, ex))
            print(f"FAIL {name}: {ex}")

    shutil.rmtree(work, ignore_errors=True)
    if failures:
        print(f"{len(failures)} case(s) failed")
        return 1
    print(f"{len(cases)} case(s) checked")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
