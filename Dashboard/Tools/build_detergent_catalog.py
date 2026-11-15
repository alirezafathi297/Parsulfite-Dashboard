"""Generate the dashboard's recipe catalog from saved values and styles in Sheet1."""

import argparse
import colorsys
import json
import re
from decimal import Decimal, ROUND_HALF_UP
from pathlib import Path
from xml.etree import ElementTree

from openpyxl import load_workbook
from openpyxl.styles.colors import COLOR_INDEX
from openpyxl.utils import get_column_letter


DIGITS = str.maketrans("۰۱۲۳۴۵۶۷۸۹٠١٢٣٤٥٦٧٨٩٫", "01234567890123456789.")
PERSIAN_DIGITS = str.maketrans("0123456789", "۰۱۲۳۴۵۶۷۸۹")
FORMULA = re.compile(r"(?<![A-Z0-9])F\s*(\d+)", re.I)
ACTIVE = re.compile(r"(?<![A-Z0-9])A\s*(\d+(?:\.\d+)?)", re.I)
ACTIVE_LABEL = re.compile(r"اکتیو\s*(\d+(?:\.\d+)?)")
WEIGHT = re.compile(r"(?<![A-Z0-9])W\s*(\d+(?:\s*[,،]\s*\d+)*)", re.I)
PACK_SIZE = re.compile(r"(?<![\d*])(\d+(?:\s*(?:و|[-،,])\s*\d+)*)\s*(?:کیلو|kg)", re.I)
ALIAS = re.compile(r"([A-Z]{2})-F\s*(\d+)-A\s*\d+-W\s*\d+")
DATE = re.compile(r"^\d{4}[/\.]\d{1,2}")
EDGES = ("left", "top", "right", "bottom")
THEME = ("lt1", "dk1", "lt2", "dk2", "accent1", "accent2", "accent3", "accent4",
         "accent5", "accent6", "hlink", "folHlink")
DRAWING = "{http://schemas.openxmlformats.org/drawingml/2006/main}"
POINT_TO_PREVIEW_PIXEL = 10 / 9
CHARACTER_TO_PREVIEW_PIXEL = 6.7
# Excel rounds visible rows on screen independently of their stored point heights.
REFERENCE_ROW_PIXELS = {
    1: 23, 2: 22, 3: 41, 4: 22, 5: 24, 6: 21, 7: 38, 8: 38,
    9: 36, 10: 36, 11: 36, 12: 36, 19: 34, 20: 34, 21: 34,
    23: 34, 25: 38, 28: 38, 29: 29,
}


def text(cell):
    if cell.data_type == "e":
        raise ValueError(f"Excel error at {cell.coordinate}: {cell.value}")
    return "" if cell.value is None else str(cell.value).strip()


def distinct(values):
    return list(dict.fromkeys(value for value in values if value))


def package_weights(title, notes):
    explicit = {int(n) for code in WEIGHT.finditer(title) for n in re.findall(r"\d+", code[1])}
    sizes = set(explicit)
    for note in notes:
        note = re.sub(r"\((\d+)\s*زرد\)", r"\1", note.translate(DIGITS))
        for pattern in (PACK_SIZE, WEIGHT):
            for match in pattern.finditer(note):
                group = {int(n) for n in re.findall(r"\d+", match[1])}
                if not explicit or (len(group) > 1 and group & explicit):
                    sizes.update(group)
    return [f"W{n}" for n in sorted(sizes)]


def read_recipe(sheet, column):
    name = text(sheet.cell(1, column))
    title = name.translate(DIGITS).upper()
    headers = {row: distinct(text(sheet.cell(row, c)) for c in (column, column + 1))
               for row in range(2, 7)}
    date = next((v for v in headers[2] if DATE.match(v)), None)
    formula = FORMULA.search(title)
    brands = distinct(re.findall(r"PS234-4|[A-Z]{2,}", title[:formula.start()])) if formula else []
    formula = f"F{int(formula[1]):02}" if formula else None

    alias = None
    for value in headers[3]:
        code = ALIAS.fullmatch(value.upper())
        if code and code[1] not in brands and f"F{int(code[2]):02}" != formula:
            alias = dict(brand=code[1], formula=f"F{int(code[2]):02}")
            break

    notes = distinct(value for row in (2, 3, 5, 6) for value in headers[row]
                     if value != date and value.upper() not in {"درصد", "KG", "کیلوگرم", formula})
    active = next((m[1] for value in [title, *headers[3]] if (m := ACTIVE.search(value.translate(DIGITS)))), None)
    active_codes = [f"A{active}"] if active else []
    for value in headers[4]:
        label = ACTIVE_LABEL.fullmatch(value.translate(DIGITS))
        if label:
            active_codes.append(f"A{label[1]}")
            if active and active != label[1]:
                notes = distinct([*notes, value])

    return dict(name=name, brands=brands, formula=formula, alias=alias,
                activeCodes=distinct(active_codes), weights=package_weights(title, notes),
                date=date, notes=notes,
                sourceColumns=[f"{get_column_letter(column)}:{get_column_letter(column + 1)}"])


def theme_colors(workbook):
    scheme = ElementTree.fromstring(workbook.loaded_theme).find(f".//{DRAWING}clrScheme")
    colors = [scheme.find(DRAWING + key)[0] for key in THEME]
    return [color.get("lastClr") or color.get("val") for color in colors]


def rgb(color, theme, default):
    if color is None or color.type == "auto":
        return "#" + default
    if color.type == "theme":
        value = theme[color.theme]
    elif color.type == "indexed":
        value = COLOR_INDEX[color.indexed] if color.indexed < len(COLOR_INDEX) else default
    else:
        value = color.rgb
    value = value[-6:]
    if color.tint:
        red, green, blue = (int(value[n:n + 2], 16) / 255 for n in (0, 2, 4))
        hue, lightness, saturation = colorsys.rgb_to_hls(red, green, blue)
        lightness = lightness * (1 + color.tint) if color.tint < 0 else lightness + (1 - lightness) * color.tint
        value = "".join(f"{round(v * 255):02X}" for v in colorsys.hls_to_rgb(hue, lightness, saturation))
    return "#" + value.upper()


def display_value(cell, font_family):
    value = text(cell)
    if isinstance(cell.value, (float, int)):
        number_format = cell.number_format
        if re.fullmatch(r"0(?:\.0+)?", number_format):
            decimals = len(number_format.partition(".")[2])
            rounded = Decimal(value).quantize(Decimal(1).scaleb(-decimals), rounding=ROUND_HALF_UP)
            value = format(rounded, "f").replace(".", "/")
        elif number_format == "General":
            value = format(cell.value, ".15g")

    # Excel uses contextual digits in the Persian text and the B Zar date.
    if font_family == "B Zar" or re.search(r"[\u0600-\u06ff]", value):
        value = value.translate(PERSIAN_DIGITS)
    return value


def skips_cells_in_sum(cell, formula):
    if formula.data_type != "f" or not re.fullmatch(r"=[A-Z]+\d+(?:\+[A-Z]+\d+)+", formula.value):
        return False
    references = set(re.findall(r"[A-Z]+\d+", formula.value))
    rows = [int(ref[len(cell.column_letter):]) for ref in references if ref.rstrip("0123456789") == cell.column_letter]
    if len(rows) != len(references):
        return False
    for row in range(min(rows), max(rows) + 1):
        neighbor = cell.offset(row=row - cell.row)
        if neighbor.coordinate not in references and isinstance(neighbor.value, (int, float)):
            return True
    return False


def worksheet_cell(cell, row, column, span, styles, theme, formulas):
    font = cell.font
    family = font.name or "Calibri"
    style = dict(font=family, size=round((font.sz or 11) * POINT_TO_PREVIEW_PIXEL, 2), bold=bool(font.bold),
                 ink=rgb(font.color, theme, "000000"),
                 fill=rgb(cell.fill.fgColor, theme, "FFFFFF") if cell.fill.patternType == "solid" else "#FFFFFF",
                 left=cell.alignment.horizontal == "left", wrap=bool(cell.alignment.wrap_text))
    style_key = tuple(style.values())
    index = styles.setdefault(style_key, (len(styles), style))[0]
    value = display_value(cell, family)
    number_as_text = cell.number_format == "@" and cell.data_type == "s" and re.fullmatch(r"[+-]?\d+(\.\d+)?", value)
    omits_adjacent_cells = row == 25 and column == 0 and skips_cells_in_sum(cell, formulas[cell.coordinate])
    return dict(row=row - 1, column=column, rowSpan=span[0], columnSpan=span[1],
                style=index, edges=sum(1 << i for i, edge in enumerate(EDGES)
                                      if (side := getattr(cell.border, edge)) is not None and side.style),
                text=value, raw=text(cell) or None,
                indicator=bool(number_as_text or omits_adjacent_cells))


def sheet_preview(sheet, formulas, columns, last_row, widths, styles, theme, merged):
    preview = []
    for row in range(1, last_row + 1):
        for index, column in enumerate(columns):
            coordinate = (row, column)
            if coordinate in merged and merged[coordinate] is None:
                continue
            span = merged.get(coordinate, (1, 1))
            preview.append(worksheet_cell(sheet.cell(row, column), row, index, span, styles, theme, formulas))
    return dict(widths=[widths[c] for c in columns], cells=preview)


def build_catalog(workbook_path):
    book = load_workbook(workbook_path, data_only=True)
    sheet = book["Sheet1"]
    formulas = load_workbook(workbook_path, data_only=False)["Sheet1"]
    label_column = sheet["NM7"].column
    last_row = max(cell.row for cell in sheet["NM"] if text(cell))
    if not text(sheet["NM7"]) or last_row < 7:
        raise ValueError("Sheet1 must have its ingredient labels in column NM.")

    merged = {}
    for area in sheet.merged_cells.ranges:
        if area.max_row <= last_row:
            for cell in area.cells:
                merged[cell] = None
            merged[area.min_row, area.min_col] = (area.max_row - area.min_row + 1, area.max_col - area.min_col + 1)

    widths = {}
    hidden_columns = set()
    for dimension in sheet.column_dimensions.values():
        for c in range(dimension.min, dimension.max + 1):
            widths[c] = round(dimension.width * CHARACTER_TO_PREVIEW_PIXEL)
            if dimension.hidden:
                hidden_columns.add(c)
    theme = theme_colors(book)
    styles = {}
    entries = {}
    for column in range(1, label_column - 1):
        if not text(sheet.cell(1, column)):
            continue
        recipe = read_recipe(sheet, column)
        key = (recipe["name"].upper(), recipe["date"],
               tuple(text(sheet.cell(row, c)) for row in range(7, last_row + 1) for c in (column, column + 1)))
        if key in entries:
            entry, selected = entries[key]
            entry["sourceColumns"].extend(recipe["sourceColumns"])
            entry["notes"] = distinct([*entry["notes"], *recipe["notes"]])
            entry["activeCodes"] = distinct([*entry["activeCodes"], *recipe["activeCodes"]])
            entry["weights"] = sorted(set(entry["weights"] + recipe["weights"]), key=lambda code: int(code[1:]))
            entry["alias"] = entry["alias"] or recipe["alias"]
            if selected in hidden_columns and column not in hidden_columns:
                entries[key] = (entry, column)
        else:
            entries[key] = (recipe, column)

    recipes = []
    for recipe, column in entries.values():
        recipe["preview"] = sheet_preview(sheet, formulas, (column, column + 1, label_column),
                                          last_row, widths, styles, theme, merged)
        recipes.append(recipe)

    return dict(
        rowHeights=[REFERENCE_ROW_PIXELS.get(
            r, round((sheet.row_dimensions[r].height or sheet.sheet_format.defaultRowHeight) * POINT_TO_PREVIEW_PIXEL))
            for r in range(1, last_row + 1)],
        hiddenRows=[r - 1 for r in range(1, last_row + 1) if sheet.row_dimensions[r].hidden],
        styles=[style for _, style in styles.values()],
        recipes=recipes,
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("workbook", type=Path)
    parser.add_argument("output", type=Path, nargs="?",
                        default=Path(__file__).resolve().parents[1] / "ParSulfiteDashboard/Assets/detergent-recipes.json")
    args = parser.parse_args()
    catalog = build_catalog(args.workbook)
    recipes = catalog.pop("recipes")
    metadata = json.dumps(catalog, ensure_ascii=False, separators=(",", ":"))
    lines = ",\n".join("  " + json.dumps(recipe, ensure_ascii=False, separators=(",", ":")) for recipe in recipes)
    args.output.write_text(metadata[:-1] + ',\n"recipes":[\n' + lines + "\n]}\n", encoding="utf-8")
    print(f"Extracted {len(recipes)} recipes from Sheet1.")


if __name__ == "__main__":
    main()
