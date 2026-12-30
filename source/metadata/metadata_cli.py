"""Bridge the Adventure C# exporter to the reviewed GTI Mutagen backend."""
import io,struct,zlib
import json
from pathlib import Path
import sys
from tag_backend import write_tags

def load_cover(path):
    if not path:return None,"image/png"
    # The managed entry point verifies and decodes the PNG/JPEG before passing this path.
    raw=Path(path).read_bytes()
    if raw.startswith(b"\x89PNG\r\n\x1a\n"):
        pos=8;ended=False
        while pos+12<=len(raw):
            ln=struct.unpack_from(">I",raw,pos)[0];stop=pos+12+ln
            if stop>len(raw):raise ValueError("Truncated PNG chunk.")
            body=raw[pos+4:pos+8+ln]
            if zlib.crc32(body)&0xffffffff!=struct.unpack_from(">I",raw,pos+8+ln)[0]:raise ValueError("Invalid PNG checksum.")
            pos=stop
            if body[:4]==b"IEND":ended=True;break
        if not ended:raise ValueError("PNG end missing.")
        return raw,"image/png"
    if raw.startswith(b"\xff\xd8\xff"):return raw,"image/jpeg"
    raise ValueError("Cover must be a valid PNG or JPEG image.")

def process(audio, metadata):
    doc=json.loads(Path(metadata).read_text(encoding="utf-8"))
    tags={k:str(v) for k,v in doc["Tags"].items() if v is not None}
    cover,mime=load_cover(doc.get("Cover"))
    write_tags(audio,tags,cover,mime)
def main():
    if len(sys.argv)==2 and sys.argv[1]=="--server":
        # stdout is reserved for line-delimited replies; UTF-8 paths on Windows.
        sys.stdin.reconfigure(encoding="utf-8")
        sys.stdout.reconfigure(encoding="utf-8")
        for line in sys.stdin:
            try:
                req=json.loads(line)
                if req.get("shutdown"):return 0
                process(req["Audio"],req["Metadata"]);reply={"ok":True}
            except Exception as exc:reply={"ok":False,"error":str(exc)}
            print(json.dumps(reply,ensure_ascii=False),flush=True)
        return 0
    if len(sys.argv)!=3:raise ValueError("Usage: metadata-tag <audio-file> <metadata-json>")
    process(sys.argv[1],sys.argv[2])
    return 0

if __name__=="__main__":
    try:sys.exit(main())
    except Exception as exc:
        print(str(exc),file=sys.stderr);sys.exit(1)
