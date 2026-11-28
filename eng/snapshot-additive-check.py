# -*- coding: utf-8 -*-
"""Dowód, że snapshoty zmieniły się tylko addytywnie.

Dla każdego zmienionego pliku w tests/snapshots porównuje wersję z gałęzi bazowej (git show BASE:plik) z wersją bieżącą
po usunięciu NOWYCH pól/fragmentów. Po usunięciu obie wersje muszą być identyczne (łącznie z kolejnością zgłoszeń).
Użycie: python eng/snapshot-additive-check.py <repo> <ref-bazowy>
"""
import io
import json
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


def strip_report(text):
    lines = text.split("\n")
    out = []
    skipping = False
    for line in lines:
        # Nowa sekcja „Wskaźnik automatyczny”: od nagłówka do nagłówka następnej sekcji raportu.
        if line == "Wskaźnik automatyczny":
            skipping = True
            continue
        if skipping:
            if line in ("Podsumowanie kontroli", "Zgłoszenia"):
                skipping = False
            else:
                continue
        # Word: kolumna „Krytyczność” w tabeli wystąpień (trzecia komórka wiersza).
        if line.startswith("| Nr | Waga | Krytyczność | Zgłoszenie |"):
            line = line.replace("| Nr | Waga | Krytyczność | Zgłoszenie |", "| Nr | Waga | Zgłoszenie |")
        else:
            line = re.sub(r"^(\| \d+ \| (?:błąd|ostrzeżenie|informacja)) \| (?:%s) \| " % LEVELS, r"\1 | ", line)
        # Word: dopisek przy szczegółach kontroli w tabeli podsumowania.
        line = re.sub(r" \(poziom (?:%s)\): " % LEVELS, ": ", line)
        # Excel: nagłówek i komórka „Waga i krytyczność”.
        line = line.replace("| Nr | Waga i krytyczność | Zgłoszenie |", "| Nr | Waga | Zgłoszenie |")
        line = re.sub(r" ⏎ Krytyczność: (?:%s) \| " % LEVELS, " | ", line)
        out.append(line)
    return PDF_PAGES.sub("PDF: %PDF-, strony: N", "\n".join(out))


changed = [l[3:].strip().strip('"') for l in git("status", "--short", "--", "tests/snapshots").splitlines() if l.strip()]
committed = git("diff", "--name-only", base, "HEAD", "--", "tests/snapshots").splitlines()
files = sorted(set(changed) | set(committed))
ok = bad = pdf_longer = 0
# Raport ma nową sekcję i kolumnę, więc PDF bywa dłuższy o stronę – liczba stron nie jest porównywana (zliczana osobno).
PDF_PAGES = re.compile(r"PDF: %PDF-, strony: \d+")
kinds = {}
for path in files:
    try:
        old = git("show", "%s:%s" % (base, path))
    except subprocess.CalledProcessError:
        print("NOWY PLIK:", path)
        bad += 1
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
        same = strip_report(new) == PDF_PAGES.sub("PDF: %PDF-, strony: N", old)
        if PDF_PAGES.search(new).group(0) != PDF_PAGES.search(old).group(0):
            pdf_longer += 1
    kind = path.split("/")[2] + " " + (".comments.txt" if path.endswith(".comments.txt") else ".report.txt" if path.endswith(".report.txt") else ".json")
    kinds.setdefault(kind, [0, 0])[0 if same else 1] += 1
    if same:
        ok += 1
    else:
        bad += 1
        print("RÓŻNICA:", path)
for kind, (good, wrong) in sorted(kinds.items()):
    print("%-22s identyczne po usunięciu nowych pól: %d, różne: %d" % (kind, good, wrong))
print("RAZEM plików: %d, identycznych po usunięciu nowych pól: %d, różnych: %d" % (len(files), ok, bad))
print("Raporty z inną liczbą stron PDF (dłuższy raport): %d" % pdf_longer)
sys.exit(1 if bad else 0)
