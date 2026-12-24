"""Draws icon.js with Edge and writes ../RigLights/app.ico. Run: python make_icon.py  (needs Pillow and Edge)"""
import io, pathlib, struct, subprocess, tempfile
from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
DRAWN = 1024  # draw big, then shrink, for clean edges


def draw(size, folder):
    page, shot = folder / f"{size}.html", folder / f"{size}.png"
    page.write_text(f"<body style='margin:0'><script>{(HERE / 'icon.js').read_text('utf-8')}\n"
                    f"document.body.innerHTML = icon({size})</script>", "utf-8")
    subprocess.run([EDGE, "--headless", "--disable-gpu", f"--user-data-dir={folder / 'edge'}", "--hide-scrollbars",
                    "--force-device-scale-factor=1", "--default-background-color=00000000",
                    f"--window-size={DRAWN},{DRAWN}", f"--screenshot={shot}", page.as_uri()],
                   check=True, capture_output=True, timeout=60)
    with Image.open(shot) as im:
        return im.convert("RGBA").resize((size, size), Image.LANCZOS)


def as_bitmap(im):
    w, h = im.size
    pixels = im.transpose(Image.FLIP_TOP_BOTTOM).tobytes("raw", "BGRA")
    mask = bytes((w + 31) // 32 * 4 * h)  # unused with 32-bit colour, but the format needs it
    return struct.pack("<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, len(pixels) + len(mask), 0, 0, 0, 0) + pixels + mask


def as_png(im):
    out = io.BytesIO()
    im.save(out, "PNG", optimize=True)
    return out.getvalue()


def main():
    with tempfile.TemporaryDirectory() as t:
        parts = [as_png(im) if im.width >= 128 else as_bitmap(im) for im in (draw(s, pathlib.Path(t)) for s in SIZES)]
    head, offset = struct.pack("<HHH", 0, 1, len(SIZES)), 6 + 16 * len(SIZES)
    for size, data in zip(SIZES, parts):
        head += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    (HERE.parent / "RigLights" / "app.ico").write_bytes(head + b"".join(parts))


if __name__ == "__main__":
    main()
