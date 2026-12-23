"""mpvw -> VapourSynth -> RIFE v4.10 -> mpv.

The interpolation card's only chain. It is the graph verified in stages
4A3-4A7: 8-bit SDR (YUV420P8) in, RGB float, vs-mlrt's TensorRT-RTX backend
with the v4.10 model at multi=2, YUV420P8/BT.709 out with explicit frame props.

Why the shape is narrow on purpose:
  * v4.10 is the model the delivered measurements belong to; v4.6 had a
    brightness error and was rejected in 4A3, and no other factor was verified
    in real time. The card offers no choice here because there is no honest
    second option to offer.
  * RIFE tensor shapes must be multiples of 32, so odd sizes are padded with
    borders and cropped back; resizing to reach the multiple would change the
    geometry the network sees.
  * Sources other than 8-bit SDR and rates above 31 fps are refused rather
    than silently colour-shifted or played below real time. The filter fails
    visibly, the card reports it, and playback continues without it.

Environment (set process-locally by the application):
  VSMLRT_PLUGINS_DIR   directory holding vstrt_rtx.dll and vsmlrt-cuda/
  VS_PROBE_RIFE_FP16   optional, defaults to fp16
"""
import os

import vapoursynth as vs

core = vs.core
PLUGINS = os.environ["VSMLRT_PLUGINS_DIR"]
PAD_MULTIPLE = 32
FP16 = os.environ.get("VS_PROBE_RIFE_FP16", "1") not in ("0", "", "false", "False")
MODEL = "v4_10"
FACTOR = 2


def _log(message):
    print("[mpv-rife] %s" % message)
    try:
        core.log_message(vs.MESSAGE_TYPE_INFORMATION, "[mpv-rife] %s" % message)
    except Exception:  # noqa: BLE001
        pass


source = video_in  # injected by mpv
source_format = source.format.name.lower()
if source_format != "yuv420p8":
    _log("refusing %s: only 8-bit SDR (YUV420P8) sources are verified" % source.format.name)
    raise ValueError("mpv-rife: unsupported source format %s" % source.format.name)

try:
    source_fps = float(container_fps)
except Exception:  # noqa: BLE001
    source_fps = 0.0

if source_fps > 31.0:
    _log("refusing %.3f fps: 2x would exceed the verified real-time range" % source_fps)
    raise ValueError("mpv-rife: source rate %.3f is outside the verified range" % source_fps)

_log("source %dx%d %s frames=%s fps=%.3f" % (
    source.width, source.height, source.format.name, source.num_frames, source_fps))

core.std.LoadPlugin(path=os.path.join(PLUGINS, "vstrt_rtx.dll"))
import vsmlrt  # noqa: E402

rgb_format = vs.RGBH if FP16 else vs.RGBS
rgb = core.resize.Bicubic(
    source, format=rgb_format,
    matrix_in_s="709", transfer_in_s="709", primaries_in_s="709",
    range_in_s="limited",
)

pad_h = ((rgb.height + PAD_MULTIPLE - 1) // PAD_MULTIPLE) * PAD_MULTIPLE
pad_w = ((rgb.width + PAD_MULTIPLE - 1) // PAD_MULTIPLE) * PAD_MULTIPLE
if pad_h != rgb.height or pad_w != rgb.width:
    top = (pad_h - rgb.height) // 2
    left = (pad_w - rgb.width) // 2
    rgb = core.std.AddBorders(
        rgb,
        left=left, right=pad_w - rgb.width - left,
        top=top, bottom=pad_h - rgb.height - top,
        color=[0.0, 0.0, 0.0])
    _log("padded to %dx%d for RIFE (borders, no scaling)" % (pad_w, pad_h))

backend = vsmlrt.BackendV2.TRT_RTX(fp16=FP16, device_id=0, num_streams=1)
interp = vsmlrt.RIFE(rgb, multi=FACTOR, model=getattr(vsmlrt.RIFEModel, MODEL), backend=backend)
_log("rife backend=TRT_RTX fp16=%s model=%s multi=%d -> %d frames" % (
    FP16, MODEL, FACTOR, interp.num_frames))

if interp.height != source.height or interp.width != source.width:
    interp = core.std.CropAbs(interp, width=source.width, height=source.height)
    _log("cropped back to %dx%d" % (source.width, source.height))

out = core.resize.Bicubic(
    interp, format=vs.YUV420P8,
    matrix_s="709", transfer_s="709", primaries_s="709",
    range_s="limited", chromaloc_s="left",
)

import math  # noqa: E402

if source_fps > 0:
    num, den = int(round(source_fps * FACTOR * 1000)), 1000
    divisor = math.gcd(num, den) or 1
    fps_num, fps_den = num // divisor, den // divisor
else:
    fps_num, fps_den = int(out.fps_num) or 48, int(out.fps_den) or 1

out = core.std.SetFrameProps(
    out,
    _DurationNum=fps_den,
    _DurationDen=fps_num,
    _SARNum=1,
    _SARDen=1,
    _Matrix=1,
    _Primaries=1,
    _Transfer=1,
    _Range=0,
    _ChromaLocation=0,
    _FieldBased=0,
)

_log("output %dx%d %s fps=%d/%d frames=%d" % (
    out.width, out.height, out.format.name, fps_num, fps_den, out.num_frames))
out.set_output()
