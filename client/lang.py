"""Language of the client: English in the code, German from the table in lang_de.py.

T("{} is running", name) gives the text in the chosen language. Texts of tables that are built on import are marked with
N_("...") and go through T where they are printed. client/tests/test_lang.py fails when a text has no German version.
English is the default, --lang de or XPCTL_LANG=de changes it. Scripts read exit codes and --json, never these words.
"""
import os

LANGS = ("en", "de")
WITH_VALUE = ("-m", "--machine", "--host", "--port", "--read-timeout")     # global options that take the next word
current = "en"
_table = {}


def choose(argv=(), env=os.environ):
    """Set the language before the parser exists, its help texts depend on it. Unknown words mean English."""
    global current, _table
    want, words = env.get("XPCTL_LANG", ""), iter(argv)
    for w in words:
        if not w.startswith("-"):
            break                       # the command: what follows belongs to it
        if w == "--lang":
            want = next(words, "")
        elif w.startswith("--lang="):
            want = w[7:]
        elif w in WITH_VALUE:
            next(words, None)
    current = "de" if want.lower().startswith("de") else "en"
    if current == "de":
        from lang_de import DE
        _table = DE
    else:
        _table = {}


def T(text, *args):
    text = _table.get(text, text)
    return text.format(*args) if args else text


def N_(text):
    return text


choose()
