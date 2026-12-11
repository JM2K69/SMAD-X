#!/usr/bin/env python3
"""
Rejoue un scénario de commandes du poste (cp, mv, ls, cat…) sur un vrai bash et un vrai GNU coreutils, et fige leurs
sorties au format des relevés de fidélité de SMAG-X (SMAG-X.Tests/Fidelity/shell/<scénario>.coreutils.txt).

Le scénario est celui de SMAG-X : « write chemin contenu » et « mkdir dossier » préparent les fichiers, « $ commande »
lance une commande dans le dossier courant (cd compris). Les commandes tournent dans un dossier temporaire, supprimé à
la fin, en langue C, l'entrée vide (une question de -i reçoit la fin du fichier) ; « ls » est lancé en colonnes
(ls -C, sur 500 colonnes), comme dans un terminal, sans tabulations (-T0) : à l'écran, les deux s'alignent pareil.

Usage : python shellcheck.py <scénario.txt> <hôte ssh | local> > <scénario>.coreutils.txt
L'hôte doit avoir bash et GNU coreutils ; rien n'est laissé sur lui. « local » lance le bash de ce poste (sous Windows,
celui de Git, ou celui que désigne la variable BASH), pour les commandes internes de bash comme echo.
"""
import base64
import os
import subprocess
import sys


def steps(path):
    for raw in open(path, encoding="utf-8").read().splitlines():
        if not raw.strip() or raw.startswith("#"):
            continue
        kind, _, rest = raw.partition(" ")
        yield kind, rest


def content(text):
    # Les échappements des scénarios : \n, \t, \\
    out, i = [], 0
    while i < len(text):
        if text[i] == "\\" and i + 1 < len(text):
            out.append({"n": "\n", "t": "\t", "\\": "\\"}.get(text[i + 1], text[i + 1]))
            i += 2
        else:
            out.append(text[i])
            i += 1
    return "".join(out)


def b64(text):
    return base64.b64encode(text.encode("utf-8")).decode("ascii")


def script(path):
    lines = [
        "set -u",
        "export LANG=C LC_ALL=C COLUMNS=500",
        "shopt -s expand_aliases",
        "alias ls='ls -C -T0'",
        "W=$(mktemp -d)",
        "trap 'rm -rf \"$W\"' EXIT",
        "mkdir -p \"$W/home/alice/projet\" && cd \"$W/home/alice/projet\"",
        "run() {",
        "  local cmd; cmd=$(printf '%s' \"$1\" | base64 -d)",
        "  eval \"$cmd\" > \"$W/.out\" 2> \"$W/.err\" < /dev/null",
        "  local code=$?",
        "  printf '%s\\t%s\\t%s\\t%s\\n' \"$1\" \"$(base64 -w0 < \"$W/.out\")\" \"$(base64 -w0 < \"$W/.err\")\" \"$code\"",
        "}",
    ]
    for kind, rest in steps(path):
        if kind == "write":
            name, _, text = rest.partition(" ")
            lines.append(f"mkdir -p \"$(dirname '{name}')\" && printf '%s' '{b64(content(text))}' | base64 -d > '{name}'")
        elif kind == "mkdir":
            lines.append(f"mkdir -p '{rest}'")
        elif kind == "$":
            lines.append(f"run '{b64(rest)}'")
        else:
            raise SystemExit(f"étape inconnue : {kind}")
    return "\n".join(lines) + "\n"


def stream(tag, text):
    out = []
    parts = text.split("\n")
    for i, line in enumerate(parts):
        last = i == len(parts) - 1
        if last and line == "":
            break
        line = line.replace("\\", "\\\\").replace("\x1b", "\\e").replace("\t", "\\t").replace("\r", "\\r")
        out.append(f"{tag}{'% ' if last else ' '}{line}")
    return out


def main():
    scenario, host = sys.argv[1], sys.argv[2]
    # En octets : sous Windows, le mode texte changerait les fins de ligne du script en CRLF
    if host == "local":
        command = [os.environ.get("BASH", r"C:\Program Files\Git\bin\bash.exe" if os.name == "nt" else "bash"), "-s"]
    else:
        command = ["ssh", "-o", "BatchMode=yes", host, "bash -s"]
    result = subprocess.run(command, input=script(scenario).encode("utf-8"), capture_output=True)
    if result.returncode != 0:
        raise SystemExit(result.stderr.decode("utf-8", "replace"))
    out = []
    for row in result.stdout.decode("utf-8").splitlines():
        cmd, so, se, code = row.split("\t")
        out.append("$ " + base64.b64decode(cmd).decode("utf-8"))
        out += stream("1", base64.b64decode(so).decode("utf-8"))
        out += stream("2", base64.b64decode(se).decode("utf-8"))
        out.append(f"= {code}")
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stdout.write("\n".join(out) + "\n")


if __name__ == "__main__":
    main()
