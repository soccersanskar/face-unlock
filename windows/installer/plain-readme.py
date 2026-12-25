"""Makes the README of the edition without AI out of the normal one. Stops if anything about AI is left in it."""
import re, sys

text = open(sys.argv[1], encoding="utf-8").read()


def change(old, new):
    global text
    if text.count(old) != 1:
        sys.exit(f"README: expected this once, found it {text.count(old)} times: {old}")
    text = text.replace(old, new)


# Whole paragraphs and bullets that are only about AI.
for start in ("- **Ask Claude:**", "- **Claude Code and Codex:**", "- **Claude light:**"):
    text, n = re.subn(re.escape(start) + r".*\n", "", text)
    if n != 1:
        sys.exit("README: not found: " + start)
for start in ("**Claude Code:**", "**Codex:**", "**Ask Claude:**"):
    text, n = re.subn(r"\n" + re.escape(start) + r"(?:.+\n)+", "", text)
    if n != 1:
        sys.exit("README: not found: " + start)

change("# FaceNotch for Windows ", "# FaceNotch for Windows, full, no AI features, ")
change("It also puts a **notch**", "This is the edition without AI. It has no Ask Claude, no Claude light or limits and no Codex, also not in its settings. Knowing your face still takes small recognition models, which run on your PC only. Installing the normal edition over it, or the other way round, keeps your face and your settings.\n\nIt also puts a **notch**")
change("`FaceUnlockSetup.exe`", "`FaceUnlockSetup-NoAI.exe`")
change("the weather, your Claude limit, your next meeting", "the weather, your next meeting")
change("Calendar, Weather and Desktop, and one for Claude. Point", "Calendar, Weather and Desktop. Point")
change("Calendar, Note and Claude, and *0* opens Weather, once", "Calendar, Note and Weather, once")
change("such as your Claude limit, the battery", "such as the battery")
change(" You can also let through only those from the Claude app.", "")
change("the weather, your calendar, lyrics, questions to Claude and Discord once you set them up, and", "the weather, your calendar, lyrics and Discord once you set them up, and")
change("*Update* gets and installs it", "It stays the edition without AI. *Update* gets and installs it")
change(" It is at the right, or at the left while Claude's light has the right.", " It is at the right.")

change(", Anthropic C# SDK (Apache 2.0)", "")

# The name of a company that made one of the models has to stay.
left = [l for l in text.split("\n") if re.search(r"claude|codex|anthropic|\bAI\b", l.replace("Minivision AI", ""), re.I) and "without AI" not in l and "no AI features" not in l]
if left:
    sys.exit("README: still about AI:\n" + "\n".join(left))
print(text, end="")
