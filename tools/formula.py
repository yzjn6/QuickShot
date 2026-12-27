"""QuickShot optional offline worker. One request per isolated process."""
import io
import os
from pathlib import Path
import re
import sys

ROOT = Path(sys.executable).resolve().parents[2]
os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["MPLBACKEND"] = "Agg"
os.environ["MPLCONFIGDIR"] = str(ROOT / "font-cache")
os.environ["OMP_NUM_THREADS"] = "2"


def recognize(data):
    from PIL import Image
    from rapid_latex_ocr import LaTeXOCR
    import numpy as np
    files = [ROOT / "models" / name for name in
             ("image_resizer.onnx", "encoder.onnx", "decoder.onnx", "tokenizer.json")]
    if not all(p.is_file() for p in files):
        raise FileNotFoundError()
    with Image.open(io.BytesIO(data)) as source:
        if source.width * source.height > 16000000:
            raise ValueError()
        source = source.convert("RGBA")
        flat = Image.new("RGB", source.size, "white")
        flat.paste(source, mask=source.getchannel("A"))
        if flat.convert("L").getextrema()[0] == flat.convert("L").getextrema()[1]:
            raise ValueError()
    np.random.seed(0)
    engine = LaTeXOCR(image_resizer_path=files[0], encoder_path=files[1],
                      decoder_path=files[2], tokenizer_json=files[3])
    text, _ = engine(np.asarray(flat))
    if not text.strip() or len(text) > 8192:
        raise ValueError()
    return text.strip().encode("utf-8")


def render(data):
    import matplotlib
    from matplotlib.mathtext import MathTextParser
    from matplotlib.font_manager import FontProperties
    from PIL import Image
    import numpy as np
    matplotlib.rcParams["text.usetex"] = False
    text = data.decode("utf-8").strip()
    for left, right in (("$$","$$"), ("$","$"), (r"\(",r"\)"), (r"\[",r"\]")):
        if text.startswith(left) and text.endswith(right):
            text = text[len(left):-len(right)].strip()
            break
    if not text or len(text) > 2048 or "$" in text:
        raise ValueError()
    text = re.sub(r"\\(?:dfrac|tfrac)\b", r"\\frac", text)
    expression = "$" + text.replace("\n", " ") + "$"
    font = FontProperties(size=22)
    layout = MathTextParser("path").parse(expression, dpi=144, prop=font)
    if layout.width > 12000 or layout.height > 3000 or layout.width * layout.height > 6000000:
        raise ValueError()
    pixels = MathTextParser("agg").parse(expression, dpi=144, prop=font)
    mask = Image.fromarray(np.asarray(pixels.image))
    canvas = Image.new("RGB", (mask.width + 40, mask.height + 40), "white")
    canvas.paste((20, 28, 40), (20, 20, mask.width+20, mask.height+20), mask)
    output = io.BytesIO()
    canvas.save(output, format="PNG")
    return output.getvalue()


if __name__ == "__main__":
    try:
        data = sys.stdin.buffer.read(32000001)
        if len(data) > 32000000:
            raise ValueError()
        operation = {"read": recognize, "render": render}[sys.argv[1]]
        sys.stdout.buffer.write(operation(data))
    except Exception as error:
        print(type(error).__name__, file=sys.stderr)
        sys.exit(2)
