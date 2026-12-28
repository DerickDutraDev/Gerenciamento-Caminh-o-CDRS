"""Validate the aggregate line counts from ReportGenerator's Cobertura XML."""

import sys
from pathlib import Path
from xml.etree import ElementTree

MINIMUM = 95


def check(path: Path) -> bool:
    root = ElementTree.parse(path).getroot()
    covered = int(root.attrib["lines-covered"])
    total = int(root.attrib["lines-valid"])
    if root.tag != "coverage" or not 0 <= covered <= total or total == 0:
        raise ValueError("Contagem de linhas inválida.")
    print(f"Cobertura de linhas: {covered}/{total} ({covered / total:.3%}). Mínimo: {MINIMUM}%.")
    return 100 * covered >= MINIMUM * total


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("Uso: python scripts/check_coverage.py <Cobertura.xml>")
    try:
        if not check(Path(sys.argv[1])):
            sys.exit("Cobertura abaixo do mínimo exigido.")
    except (OSError, ElementTree.ParseError, KeyError, ValueError) as error:
        sys.exit(f"Relatório de cobertura inválido: {error}")
