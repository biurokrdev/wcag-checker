# -*- coding: utf-8 -*-
"""Dowód, że snapshoty zmieniły się tylko addytywnie.

Dla każdego zmienionego pliku w tests/snapshots porównuje wersję z gałęzi bazowej (git show BASE:plik) z wersją bieżącą
po usunięciu NOWYCH pól/fragmentów. Po usunięciu obie wersje muszą być identyczne (łącznie z kolejnością zgłoszeń).

Porównywane są snapshoty wyników (*.json) i komentarzy (*.comments.txt). Osobno, bez wpływu na kod wyjścia, zliczane są:
- *.report.txt – tekst raportu do pobrania; układ raportu zmieniono celowo (docs/raport-uklad.md), więc porównanie
  „po usunięciu nowych pól” nie ma sensu. Treść raportu pilnują testy ReportLayoutTests i same snapshoty;
- pliki nowe – nie ma ich w wersji bazowej (np. tests/snapshots/**/final/*), więc nie ma czego porównać.

Kod wyjścia: 0, gdy wszystkie porównywalne pliki są identyczne po usunięciu nowych pól; 1, gdy którykolwiek się różni.
Użycie: python eng/snapshot-additive-check.py <repo> <ref-bazowy>
"""
import io
import json
import os
import re
import subprocess
import sys

repo, base = sys.argv[1], sys.argv[2]
NEW_KEYS = {"criticality", "criticalityLabel", "criticalityCounts", "score"}
LEVELS = "krytyczny|wysoki|średni|niski"


def git(*args):
    return subprocess.run(["git", "-C", repo] + list(args), capture_output=True, check=True).stdout.decode("utf-8")


def strip_json(node):
    if isinstance(node, dict):
        return {k: strip_json(v) for k, v in node.items() if k not in NEW_KEYS}
    if isinstance(node, list):
        return [strip_json(v) for v in node]
    return node


def strip_comments(text):
    return re.sub(r"  ·  poziom krytyczności: (?:%s)" % LEVELS, "", text)


changed = [l[3:].strip().strip('"') for l in git("status", "--short", "--", "tests/snapshots").splitlines() if l.strip()]
committed = git("diff", "--name-only", base, "HEAD", "--", "tests/snapshots").splitlines()
files = sorted(set(changed) | set(committed))
ok = bad = 0
new_files = []
reports = []
kinds = {}
for path in files:
    if not os.path.exists(os.path.join(repo, path)):
        print("USUNIĘTY PLIK:", path)
        bad += 1
        continue
    if path.endswith(".received.txt") or path.endswith(".received.json"):
        continue
    try:
        old = git("show", "%s:%s" % (base, path))
    except subprocess.CalledProcessError:
        new_files.append(path)
        continue
    if path.endswith(".report.txt"):
        reports.append(path)
        continue
    new = io.open(repo + "/" + path, encoding="utf-8", newline="").read().replace("\r\n", "\n")
    old = old.replace("\r\n", "\n")
    if path.endswith(".json"):
        a, b = strip_json(json.loads(old)), strip_json(json.loads(new))
        same = json.dumps(a, ensure_ascii=False) == json.dumps(b, ensure_ascii=False)
        # Stare snapshoty nie mogły zawierać nowych kluczy.
        same = same and json.dumps(a, ensure_ascii=False) == json.dumps(json.loads(old), ensure_ascii=False)
    elif path.endswith(".comments.txt"):
        same = strip_comments(new) == old
    else:
        same = new == old
    kind = path.split("/")[2] + " " + (".comments.txt" if path.endswith(".comments.txt") else ".json" if path.endswith(".json") else "inne")
    kinds.setdefault(kind, [0, 0])[0 if same else 1] += 1
    if same:
        ok += 1
    else:
        bad += 1
        print("RÓŻNICA:", path)


def by_folder(paths):
    folders = {}
    for path in paths:
        folder = path.rsplit("/", 1)[0]
        folders[folder] = folders.get(folder, 0) + 1
    return ", ".join("%s: %d" % item for item in sorted(folders.items())) or "brak"


for kind, (good, wrong) in sorted(kinds.items()):
    print("%-22s identyczne po usunięciu nowych pól: %d, różne: %d" % (kind, good, wrong))
print("RAZEM plików porównywalnych: %d, identycznych po usunięciu nowych pól: %d, różnych: %d" % (ok + bad, ok, bad))
print("Raporty (*.report.txt) – układ raportu zmieniony celowo, nieporównywane: %d (%s)" % (len(reports), by_folder(reports)))
print("Pliki nowe (brak w %s), nieporównywane: %d (%s)" % (base, len(new_files), by_folder(new_files)))
print("WYNIK: %s" % ("RÓŻNICE – zmiana nie jest addytywna" if bad else "OK – zmiany wyłącznie addytywne"))
sys.exit(1 if bad else 0)
