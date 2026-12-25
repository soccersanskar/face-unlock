"""Both programs bring the same .NET. The setup carries one copy, and the notch's folder gets links to it.

Usage: shared.py folder-of-the-app list.nsh. Takes the doubles out of Notch and writes the lines that put them back.
"""
import hashlib, os, sys

app, out = sys.argv[1:]
notch = os.path.join(app, "Notch")
print_of = lambda path: hashlib.sha256(open(path, "rb").read()).digest()
lines, saved = [], 0
for name in sorted(os.listdir(notch)):
    mine, theirs = os.path.join(notch, name), os.path.join(app, name)
    if os.path.isfile(mine) and os.path.isfile(theirs) and print_of(mine) == print_of(theirs):
        assert '"' not in name and "$" not in name, name
        saved += os.path.getsize(mine)
        os.remove(mine)
        lines.append(f'!insertmacro Share "{name}"\n')
assert len(lines) > 100, "the two programs no longer share .NET"
open(out, "w").writelines(lines)
print(f"{len(lines)} files shared, {saved // 1000000} MB")
