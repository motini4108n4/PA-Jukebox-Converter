# SPDX-License-Identifier: GPL-3.0-or-later
from pathlib import Path,PurePosixPath
import sys,zipfile
archive=Path(sys.argv[1]);runtime=Path(sys.argv[2]).resolve()
assert not (runtime/'mutagen').exists()
with zipfile.ZipFile(archive) as z:
 for n in z.namelist():
  parts=PurePosixPath(n).parts
  if len(parts)<3 or parts[1]!='mutagen' or n.endswith('/'):continue
  assert all(x not in ('','.','..') and ':' not in x and chr(92) not in x for x in parts)
  f=runtime.joinpath(*parts[1:]);f.parent.mkdir(parents=True,exist_ok=True);f.write_bytes(z.read(n))
