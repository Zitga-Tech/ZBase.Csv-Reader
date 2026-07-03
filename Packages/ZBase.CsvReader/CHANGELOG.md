# Changelog

All notable changes to this package are documented here.
This project adheres to [Semantic Versioning](https://semver.org/).

## [2.4.0]

### Added
- **Native `Dictionary<K,V>` columns** via the new `[CsvKey]` attribute. Mark the row type's key
  field with `[CsvKey]` and make the target field a `Dictionary<K,V>`; the reader builds the
  dictionary directly (no convert method needed). Duplicate keys are reported as data errors.
  Scope is one CSV → one dictionary; the holder must serialize dictionaries (Odin
  `SerializedScriptableObject`). Merged-folder mode does not support Dictionary fields and fails
  fast with a clear message.
- **Validation Report window** (Tools → Csv-Reader → Validation Report) listing every data error
  from the last import batch, grouped by file, with a shortcut to open the offending CSV. It is
  focused automatically after an import that produced errors.
- `Reader.DeserializeToDictionary`, `CsvReaderException` (+ `CsvCellError`), and
  `CsvValidationReport` are public API for tooling/tests.

### Changed — error model
- **Per-cell data errors are now collected, not aborted on the first one.** An invalid enum,
  non-numeric number, bad bool, or duplicate `[CsvKey]` no longer stops at the first offending
  cell: every bad value in a file is gathered and thrown together as a single
  `CsvReaderException` naming each `row` / `column` / `value`, so the whole file can be fixed in
  one pass. As before, **nothing is written** for a file with data errors.
- Structural problems (empty CSV, missing column, unknown type, unconfigured assemblies) still
  **fail fast** and halt the import.
- A file with data errors no longer blocks the rest of the import batch — other CSVs still
  import, and all errors across the batch land in the Validation Report.

> Migration: code that caught the specific `FormatException`/`KeyNotFoundException` previously
> thrown for a bad *cell* should catch `CsvReaderException` instead (it exposes `CellErrors`).
> Structural exceptions are unchanged.

## [2.3.0]

### ⚠ Behavior changes (may change generated data — re-import your CSVs and diff)
- **Numbers/floats now parse with `InvariantCulture`.** Previously parsing used the machine
  locale, so on comma-decimal locales (e.g. `de-DE`, `fr-FR`) a value like `1.5` could bake
  incorrectly. Data generated on such machines will now change to the correct value.
- **`bool` now accepts `1`/`0`** (in addition to `true`/`false`, case-insensitive). Cells
  that previously errored will now parse.
- **Fail-fast on empty CSV and missing columns.** An empty CSV, or a class field with no
  matching column, now throws a clear error instead of logging and continuing. Add the
  missing column or mark the field with `[CsvColumnIgnore]`.
- Header validation uses `ToLowerInvariant` (fixes the Turkish-I locale edge case).

### Added
- **Export CSV Template**: button on a Csv Info (and `CsvTemplateExporter`) that generates
  the expected CSV header row for a data class and copies it to the clipboard.
- `CsvReaderUtils.ConvertCamelCaseToSnakeCase` helper.
- EditMode test suite under `Tests/Editor` (parser, primitive-value/culture, escape
  round-trip, end-to-end deserialize).
- README with quickstart, attribute reference and naming conventions.

### Fixed
- **Google Sheet downloader**: cell values are now escaped per RFC 4180, so commas, quotes
  and newlines round-trip correctly through the reader instead of corrupting the CSV.
- **Google Sheet downloader**: `isDownloading` is always reset via `try/finally`, so a failed
  download no longer locks the Download buttons until a domain reload.
- **Postprocessor**: a misconfigured `fieldSetValue` now throws a clear error naming the
  field/class instead of a `NullReferenceException`.
- **`CsvReaderUtils.GetType`**: throws an actionable message when no Script Assemblies are
  configured instead of a `NullReferenceException`.
- Enum parse failures now report the offending value and the valid names.
- CSV parser: correct handling of BOM, whitespace-only header columns, and trailing
  separators.
- Class dropdown now lists only concrete `ScriptableObject` types.

### Changed / Performance
- Postprocessor calls `AssetDatabase.SaveAssets()` **once** per import batch instead of once
  per file/asset.
- Only lowercase `.csv` files are processed; a case-variant such as `.CSV` inside the csv
  folder now logs a rename hint instead of being silently ignored.

## [2.2.0]
- Add custom converter mechanism (`IConvert<TFrom, TTo>` + `[Converter]`).
- Fixed null ReaderData.
