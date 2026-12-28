"""Local PP-OCRv6 worker. Image bytes enter via stdin, geometry and text leave via stdout."""
import base64
from pathlib import Path
import struct
import sys
import cv2
import numpy as np
import rapidocr

models = Path(rapidocr.__file__).parent / "models"
params = {"Global.use_cls": False, "Global.return_word_box": True,
          "Global.return_single_char_box": True, "Global.log_level": "error",
          "EngineConfig.onnxruntime.intra_op_num_threads": 3}
for kind, name in (("Det", "PP-OCRv6_det_small"), ("Rec", "PP-OCRv6_rec_small"),
                   ("Cls", "ch_ppocr_mobile_v2.0_cls_mobile")):
    file = models / (name + ".onnx")
    if not file.is_file():
        raise FileNotFoundError(file)
    params[kind + ".model_path"] = str(file)
engine = rapidocr.RapidOCR(params=params)


def emit(kind, text, points, scale, confidence):
    xy = np.asarray(points) / scale
    x, y = np.floor(xy.min(axis=0)).astype(int)
    right, bottom = np.ceil(xy.max(axis=0)).astype(int)
    print(kind, x, y, right, bottom, base64.b64encode(text.encode()).decode(), round(float(confidence) * 1000))


def recognize(data):
    image = cv2.imdecode(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)
    h, w = image.shape[:2]
    # Neutral UI text often has coloured subpixel fringes. Suppress those
    # before resizing, leaving colourful pages intact.
    if np.mean(np.ptp(image[::3, ::3], axis=2) <= 32) >= .85:
        gray = cv2.cvtColor(image, cv2.COLOR_BGR2GRAY)
        image = cv2.cvtColor(gray, cv2.COLOR_GRAY2BGR)
    scale = min(2.0, 1600 / max(h, w)) if max(h, w) < 1000 and min(h, w) < 240 else 1
    if scale > 1:
        image = cv2.resize(image, None, fx=scale, fy=scale, interpolation=cv2.INTER_CUBIC)
    result = engine(image)
    for i, text in enumerate(result.txts or ()):
        if not text.strip() or result.scores[i] < .60:
            continue
        emit("L", text, result.boxes[i], scale, result.scores[i])
        if result.word_results:
            for word, confidence, points in result.word_results[i]:
                if word:
                    emit("W", word, points, scale, confidence)


if "--check" in sys.argv:
    sys.exit(0)

while True:
    header = sys.stdin.buffer.read(4)
    if not header:
        break
    length, = struct.unpack("<I", header)
    if not 0 < length <= 64000000:
        break
    recognize(sys.stdin.buffer.read(length))
    print(".", flush=True)
