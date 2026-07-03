# Changelog

All notable changes to this package are documented here.
This project adheres to [Semantic Versioning](https://semver.org/).

## [2.3.2]

### Changed
- **Unregistered CSVs under `csvPath` are now skipped instead of throwing.** A `csvPath`
  commonly contains many unrelated CSVs where only a few are converted to ScriptableObjects.
  `CsvPostprocessor.ProcessCsv` previously threw `Can't find csv config: Asset Path[...]` for
  every `.csv` under `csvPath` that no reader config referenced, so editing any unrelated CSV
  raised an error. It now treats an unregistered file as a no-op (returns without processing).

## [2.3.1]

### Fixed
- **Cross-platform assembly matching.** `SetScriptAssembly` now normalizes directory
  separators before comparing `assemblyNames` against `Assembly.Location`. A config saved on
  Windows (e.g. `\Library\ScriptAssemblies\Assembly-CSharp.dll`) previously failed to match on
  macOS/Linux, logging `Not found assembly: ...`, leaving `ScriptAssemblies` empty and causing
  `CsvReaderUtils.GetType` to throw `Type is null` when importing a registered CSV.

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
