# ZBase.CsvReader

The fastest way to convert CSV into ScriptableObjects in Unity. CSV files are baked into
strongly-typed ScriptableObjects **at edit time**, so there is **zero parsing cost at
runtime** — you ship plain assets.

> Full docs: https://haivd.notion.site/Csv-Reader-399f96ed1be84031825eebc0d13bba64

## Requirements

- Unity **2021.3+** (developed/tested on Unity 6).
- **Odin Inspector** (used by the config windows and for serializing complex generated data
  such as `Dictionary`). Editor-only.

## How it works

1. You declare a plain data class (the "row" type) and a `ScriptableObject` that holds it.
2. You register the class + target CSV/folder in **Tools → Csv-Reader**.
3. When a `.csv` under the configured `csvPath` is imported, an `AssetPostprocessor`
   deserializes it and writes/updates the ScriptableObject automatically.

## Quick start

```csharp
using UnityEngine;

namespace Game
{
    public class HeroConfig : ScriptableObject
    {
        public HeroConfigItem[] items;   // <- this field is filled from the CSV
    }

    [System.Serializable]
    public class HeroConfigItem
    {
        public int id;
        public HeroType type;            // enums are supported
        public float health;
        public float armor;
    }

    public enum HeroType { None, Warrior, Ranger, Healer }
}
```

CSV (`hero_config.csv`):

```
id,type,health,armor
1,Warrior,100,10
2,Ranger,80,5
```

Then in **Tools → Csv-Reader**:
1. **Home** – pick the assembly that contains your data classes, set `csvPath` and
   `scriptableObjectPath`.
2. **Controller → Create New** – create a Reader Config asset.
3. In the Reader Config, add a Class Info (`Game.HeroConfig`) and a Csv Info pointing at the
   CSV file, and choose the **field to set value** (`items`).

Drop/re-import the CSV → `HeroConfig.asset` is generated and kept in sync.

> Tip: use the **Export CSV Template** button on a Csv Info to copy the exact header row a
> class expects to the clipboard.

## Column naming convention

CSV headers must be **lowercase**; `snake_case` maps to `camelCase` fields:

| CSV header   | C# field       |
|--------------|----------------|
| `id`         | `id`           |
| `drop_rate`  | `dropRate`     |
| `stage_id`   | `stageId`      |

Duplicate or non-lowercase headers are rejected with an error.

## Supported types

`string`, `bool`, all numeric types, `enum`, arrays (`T[]`), nested objects and nested
arrays (hierarchical CSV), and primitive arrays packed into one cell.

- **bool** accepts `1`/`0` and `true`/`false` (case-insensitive).
- **numbers** are parsed with `InvariantCulture` (locale-independent — `1.5` is always 1.5).
- **`Dictionary<K,V>`** is supported natively for a single CSV via `[CsvKey]` (below). For
  aggregating multiple CSVs, or for other keyed shapes, use a **convert method**.

## Attributes

| Attribute | Target | Purpose |
|---|---|---|
| `[CsvColumn(ColumnName = "max_amount")]` | field | Map a field to a differently named column |
| `[CsvColumnIgnore]` | field | Skip this field entirely |
| `[CsvKey]` | field | Mark the row-type field used as the key of a native `Dictionary<K,V>` column |
| `[CsvColumnFormat(ColumnFormat = "fc_{0}")]` | field | Prefix/format the columns of a nested type |
| `[CsvClassCustomSeparator(';')]` | class/struct | Use a non-comma CSV separator |
| `[CsvClassCustomPrimitiveArray('~')]` | class/struct | Pack primitive arrays into one cell, split by the given char |
| `[Converter(typeof(MyConverter))]` | field | Convert the parsed value into a custom type |
| `[DefaultValue(...)]` | field | Default used when the cell is empty |

### Custom converter

```csharp
[Converter(typeof(CustomIntConverter))]
public CustomInt stage;

public readonly struct CustomIntConverter : IConvert<int, CustomInt>
{
    public CustomInt Convert(object value) => (int)value;
}
```

### Native Dictionary (`[CsvKey]`)

For a single CSV that should become a keyed lookup, make the target field a
`Dictionary<K,V>` and mark the row type's key field with `[CsvKey]`. The reader builds the
dictionary directly — no convert method needed. Duplicate keys are reported as data errors.

```csharp
using System.Collections.Generic;
using Sirenix.OdinInspector;   // SerializedScriptableObject persists the Dictionary

public class StageConfig : SerializedScriptableObject
{
    public Dictionary<int, StageInfo> stages;   // <- field to set value
}

[System.Serializable]
public class StageInfo
{
    [CsvKey] public int id;    // becomes the dictionary key (still read as a normal column)
    public int hp;
}
```

- The `[CsvKey]` field type must equal the dictionary key type; there must be exactly one.
- The holder must serialize dictionaries — inherit **`SerializedScriptableObject`** (Odin).
- Scope is **one CSV → one dictionary**. The merged-folder mode does not support Dictionary
  fields (there is no single key source); use *separate ScriptableObject* or a single file.

### Convert method (post-processing, e.g. aggregating multiple CSVs)

Register a method name in the Csv Info; it runs after the array is populated. Use this to
aggregate rows/several CSVs into a `Dictionary` and null out the temporary private array —
the pattern for shapes `[CsvKey]` can't express (e.g. merging many source files).

## Folder mode

A Csv Info can target a **folder** instead of a single file:
- **separate ScriptableObject** – one SO per file (optionally filtered by `fileStartWith`).
- otherwise – all files are merged into a single SO.

## Google Sheet downloader (optional)

Add the scripting define `GOOGLE_SHEET_DOWNLOADER` and provide a Google service-account
credential to download sheets straight into `csvPath`. Cell values are escaped (RFC 4180)
so commas/quotes/newlines round-trip correctly.

> Security: keep the credential file **out of source control and builds**.

## Error handling

**Structural problems fail fast** with an actionable message (and no asset is written):
- the CSV is empty,
- a class field has no matching column (add the column or mark it `[CsvColumnIgnore]`),
- an unknown class/type or unconfigured Script Assemblies.

**Data (per-cell) problems are collected, not aborted on the first one.** Every bad value in
a file — invalid enum, non-numeric number, bad bool, duplicate `[CsvKey]` — is gathered and
reported together as a single `CsvReaderException`, naming each `row` / `column` / `value`, so
the whole file can be fixed in one pass. Nothing is written for a file that has data errors.

Errors from an import batch are also listed in **Tools → Csv-Reader → Validation Report**,
grouped by file with a shortcut to open the offending CSV. The window is focused automatically
after an import that produced errors.

Only lowercase `.csv` files are processed; a `.CSV` file inside `csvPath` logs a rename hint.

## Testing

EditMode tests live in `Tests/Editor`. Run them via **Window → General → Test Runner**.

## License

MIT. See `CHANGELOG.md` for version history.
