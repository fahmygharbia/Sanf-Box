#!/usr/bin/env python3
"""Reads the produced pack back and asserts its right-to-left geometry numerically.

Nothing here trusts the writer's intent: the positions come out of the PDF (or out of the PDF
LibreOffice makes from the .docx), and every ordering the pack promises is asserted on those
numbers. Run it after any change to a pack writer:

    python3 tools/verify_rtl.py out/pack.pdf
    python3 tools/verify_rtl.py out/pack.pdf --docx out/pack.docx
"""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

import fitz

# The words the card is built from, as the merchant reads them.
PRICES = "الأسعار"
STOCK = "المخزون"
DATA = "بيانات المنتج"
GROUP_TITLES = (PRICES, STOCK, DATA)

UNIT_PRICE_LABEL = "سعر الوحدة"
CARTON_PRICE_LABEL = "سعر الكرتونة"
UNITS_PER_CARTON_LABEL = "قطع/كرتونة"

STATUSES = ("نص", "صورة فقط", "مقروء من الصورة", "يحتاج مراجعة")

TOLERANCE = 1.0  # points; renderers round to the nearest point at these sizes


@dataclass(frozen=True)
class Word:
    x0: float
    y0: float
    x1: float
    y1: float
    text: str

    @property
    def cy(self) -> float:
        return (self.y0 + self.y1) / 2


def normalise(text: str) -> str:
    """The letters only, so a ligature or a reversed run still matches the word we expect."""
    text = re.sub(r"[\u064B-\u0652\u0670\u0640\u200E\u200F\u200B]", "", text)
    return text.replace("أ", "ا").replace("إ", "ا").replace("آ", "ا").replace("ى", "ي").replace("ة", "ه")


def key(text: str) -> str:
    """Same word, whatever order the renderer handed the letters back in."""
    return "".join(sorted(normalise(text).replace(" ", "")))


TITLE_KEYS = {key(title): title for title in GROUP_TITLES}
LABEL_KEYS = {key(label): label for label in (UNIT_PRICE_LABEL, CARTON_PRICE_LABEL, UNITS_PER_CARTON_LABEL)}
STATUS_KEYS = {key(status): status for status in STATUSES}


@dataclass
class Line:
    words: list[Word]

    @property
    def text(self) -> str:
        return " ".join(word.text for word in self.words)

    @property
    def x0(self) -> float:
        return min(word.x0 for word in self.words)

    @property
    def x1(self) -> float:
        return max(word.x1 for word in self.words)

    @property
    def y1(self) -> float:
        return max(word.y1 for word in self.words)

    def runs(self, keys: dict[str, str], width: int = 3) -> list[tuple[str, float, float]]:
        """Every contiguous run of words on this line whose joined key is one of `keys`."""
        found = []
        for start in range(len(self.words)):
            for size in range(1, width + 1):
                chunk = self.words[start:start + size]
                if len(chunk) < size:
                    continue
                joined = key("".join(word.text for word in chunk))
                if joined in keys:
                    found.append((keys[joined], min(w.x0 for w in chunk), max(w.x1 for w in chunk)))
        return found


def lines_of(page: fitz.Page) -> list[Line]:
    words = [Word(*raw[:4], raw[4]) for raw in page.get_text("words")]
    buckets: list[list[Word]] = []
    for word in sorted(words, key=lambda w: (round(w.cy, 1), w.x0)):
        for bucket in buckets:
            if abs(bucket[0].cy - word.cy) <= 2.0:
                bucket.append(word)
                break
        else:
            buckets.append([word])
    return [Line(sorted(bucket, key=lambda w: w.x0)) for bucket in buckets if bucket]


@dataclass
class Failure:
    page: int
    what: str


def check_pdf(path: Path) -> tuple[list[Failure], dict[str, int]]:
    document = fitz.open(path)
    failures: list[Failure] = []
    counts = {"cards": 0, "pictures": 0}

    for index in range(1, document.page_count):  # page 1 is the cover
        page = document[index]
        number = index + 1
        lines = lines_of(page)
        images = [fitz.Rect(info["bbox"]) for info in page.get_image_info()]

        # Where the card's own edges are on this page, read off the page instead of assumed.
        every_word = [word for line in lines for word in line.words]
        if not every_word:
            continue
        content_left = min(word.x0 for word in every_word)
        content_right = max(word.x1 for word in every_word)

        # A card starts on the line whose rightmost word is a bare row number.
        starts: list[int] = []
        for position, line in enumerate(lines):
            rightmost = max(line.words, key=lambda w: w.x1)
            if rightmost.text.isdigit() and len(rightmost.text) <= 3 and rightmost.x1 > content_right - 12:
                starts.append(position)

        for order, start in enumerate(starts):
            counts["cards"] += 1
            # A card opens a little above its header line: the status is set smaller, so its centre
            # sits above the name's centre and the line would otherwise fall outside the card.
            top = lines[start].words[0].cy - 14
            bottom = lines[starts[order + 1]].words[0].cy - 14 if order + 1 < len(starts) else float("inf")
            card = [line for line in lines if top <= line.words[0].cy < bottom]
            header = lines[start]

            # 1. The row number is the rightmost mark in the header band.
            row_number = max(header.words, key=lambda w: w.x1)
            if not row_number.text.isdigit():
                failures.append(Failure(number, f"card {order + 1}: the rightmost header mark is {row_number.text!r}, not the row number"))

            # 2. The status is the furthest left in the header band, the name between the two.
            band = [line for line in card if line.words[0].cy <= header.words[0].cy + 12]
            statuses = [(line, run) for line in band for run in line.runs(STATUS_KEYS)]
            if not statuses:
                failures.append(Failure(number, f"card {order + 1}: no status word found in the header band"))
            else:
                line, (_, sx0, sx1) = statuses[0]
                if sx1 >= row_number.x0 + TOLERANCE:
                    failures.append(Failure(number, f"card {order + 1}: status ends at x={sx1:.1f}, not left of the row number at x={row_number.x0:.1f}"))
                name = [w for w in header.words if w is not row_number and not (sx0 - 1 <= w.x0 <= sx1 + 1)]
                if name and max(w.x1 for w in name) > row_number.x1 + TOLERANCE:
                    failures.append(Failure(number, f"card {order + 1}: a name word reaches x={max(w.x1 for w in name):.1f}, right of the row number at x={row_number.x1:.1f}"))

            # 3. The three groups run prices, stock, product data from the right.
            title_lines = [line for line in card if len({run[0] for run in line.runs(TITLE_KEYS)}) == 3]
            if not title_lines:
                failures.append(Failure(number, f"card {order + 1}: the three group titles are not on one line"))
                continue
            titles = {run[0]: run for run in title_lines[0].runs(TITLE_KEYS)}
            prices_x1 = titles[PRICES][2]
            stock_x1 = titles[STOCK][2]
            data_x1 = titles[DATA][2]
            if not (prices_x1 > stock_x1 + TOLERANCE and stock_x1 > data_x1 + TOLERANCE):
                failures.append(Failure(number, f"card {order + 1}: groups out of order, prices end {prices_x1:.1f}, stock {stock_x1:.1f}, data {data_x1:.1f}"))

            # 4. Inside a group the label sits right of its value.
            for label_text in (UNIT_PRICE_LABEL, CARTON_PRICE_LABEL, UNITS_PER_CARTON_LABEL):
                wanted = key(label_text)
                for line in card:
                    runs = line.runs({wanted: label_text})
                    if not runs:
                        continue
                    _, lx0, lx1 = runs[0]
                    values = [w for w in line.words if w.x1 <= lx0 + TOLERANCE and w is not None]
                    if values:
                        vx1 = max(w.x1 for w in values)
                        if vx1 > lx0 + TOLERANCE:
                            failures.append(Failure(number, f"card {order + 1}: {label_text} at x={lx0:.1f} is not right of its value ending at x={vx1:.1f}"))
                    break

            # 5. The body starts at the right edge; the picture holds the left edge.
            body_words = [w for line in card[1:] for w in line.words]
            if body_words:
                rightmost_body = max(w.x1 for w in body_words)
                if rightmost_body < content_right - 14:
                    failures.append(Failure(number, f"card {order + 1}: the body stops at x={rightmost_body:.1f}, short of the right edge {content_right:.1f}"))
            card_images = [image for image in images if header.words[0].cy - 6 <= image.y0 <= card[-1].y1 + 6]
            if card_images:
                counts["pictures"] += 1
                image = min(card_images, key=lambda r: r.x0)
                if image.x0 > content_left + 14:
                    failures.append(Failure(number, f"card {order + 1}: the picture starts at x={image.x0:.1f}, not at the left edge {content_left:.1f}"))
                if image.x1 > titles[DATA][1] + TOLERANCE:
                    failures.append(Failure(number, f"card {order + 1}: the picture reaches x={image.x1:.1f}, into the fields starting at x={titles[DATA][1]:.1f}"))

    document.close()
    return failures, counts


def check_docx(path: Path) -> list[Failure]:
    """The .docx must declare itself right to left, not only contain Arabic."""
    import zipfile

    from lxml import etree

    namespace = {"w": "http://schemas.openxmlformats.org/wordprocessingml/2006/main"}
    with zipfile.ZipFile(path) as archive:
        root = etree.fromstring(archive.read("word/document.xml"))

    failures: list[Failure] = []
    paragraphs = root.findall(".//w:body//w:p", namespace)
    if not paragraphs:
        return [Failure(0, "the .docx has no paragraphs")]
    without_bidi = [p for p in paragraphs if p.find("w:pPr/w:bidi", namespace) is None]
    if without_bidi:
        failures.append(Failure(0, f"{len(without_bidi)} of {len(paragraphs)} paragraphs do not declare right to left"))

    for table in root.findall(".//w:tbl", namespace):
        if table.find("w:tblPr/w:bidiVisual", namespace) is None:
            failures.append(Failure(0, "a table does not declare right-to-left column order"))

    section = root.find(".//w:body/w:sectPr", namespace)
    if section is None or section.find("w:bidi", namespace) is None:
        failures.append(Failure(0, "the document section does not declare right to left"))
    return failures


def docx_as_pdf(path: Path) -> Path:
    out = Path(tempfile.mkdtemp())
    subprocess.run(
        ["soffice", "--headless", "--convert-to", "pdf", "--outdir", str(out), str(path)],
        check=True, capture_output=True, timeout=180,
    )
    return out / (path.stem + ".pdf")


def main() -> int:
    parser = argparse.ArgumentParser(description="Assert the pack's right-to-left geometry.")
    parser.add_argument("pdf", type=Path)
    parser.add_argument("--docx", type=Path, default=None)
    arguments = parser.parse_args()

    failures, counts = check_pdf(arguments.pdf)
    print(f"{arguments.pdf}: {counts['cards']} cards, {counts['pictures']} pictures")

    if arguments.docx:
        failures += check_docx(arguments.docx)
        rendered = docx_as_pdf(arguments.docx)
        docx_failures, docx_counts = check_pdf(rendered)
        print(f"{arguments.docx} rendered by LibreOffice: {docx_counts['cards']} cards, {docx_counts['pictures']} pictures")
        failures += [Failure(f.page, f"docx: {f.what}") for f in docx_failures]

    for failure in failures:
        print(f"FAIL page {failure.page}: {failure.what}")
    if failures:
        print(f"{len(failures)} failures")
        return 1
    print("right to left: every asserted ordering holds")
    return 0


if __name__ == "__main__":
    sys.exit(main())
