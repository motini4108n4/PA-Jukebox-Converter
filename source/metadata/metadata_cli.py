"""Bridge the Adventure C# exporter to the reviewed GTI Mutagen backend."""
import io
import json
from pathlib import Path
import sys
from tag_backend import write_tags

def load_cover(path):
    if not path:
        return None, "image/png"
    from PIL import Image
    path=Path(path)
    # Validate user-provided image; preserve PNG/JPEG bytes, otherwise convert.
    with Image.open(path) as image:
        image.verify()
    ext=path.suffix.lower()
    if ext in (".png",".jpg",".jpeg"):
        with Image.open(path) as image:
            fmt=image.format
        if fmt in ("PNG","JPEG"):
            return path.read_bytes(), "image/png" if fmt=="PNG" else "image/jpeg"
    with Image.open(path) as image:
        data=io.BytesIO()
        image.convert("RGB").save(data,format="JPEG",quality=90)
        return data.getvalue(),"image/jpeg"

def main():
    if len(sys.argv)!=3:
        raise ValueError("Usage: metadata-tag <audio-file> <metadata-json>")
    doc=json.loads(Path(sys.argv[2]).read_text(encoding="utf-8"))
    tags={k:str(v) for k,v in doc["Tags"].items() if v is not None}
    cover,mime=load_cover(doc.get("Cover"))
    write_tags(sys.argv[1],tags,cover,mime)
    return 0

if __name__=="__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print(str(exc),file=sys.stderr)
        sys.exit(1)
