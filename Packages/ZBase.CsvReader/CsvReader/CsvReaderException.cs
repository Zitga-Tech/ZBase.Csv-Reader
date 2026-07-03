#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;

namespace CsvReader
{
    /// <summary>
    /// A single per-cell data error found while deserializing a CSV. Unlike structural
    /// problems (missing column, empty file, unknown type) which fail fast, cell errors
    /// are collected across the whole file so every bad value can be fixed in one pass.
    /// </summary>
    public readonly struct CsvCellError
    {
        /// <summary>1-based line in the CSV file as seen in a spreadsheet/text editor (the header is line 1).</summary>
        public readonly int Row;

        /// <summary>Column the value belongs to (header/field name).</summary>
        public readonly string Column;

        /// <summary>The offending raw cell value.</summary>
        public readonly string Value;

        /// <summary>Why the value could not be parsed.</summary>
        public readonly string Reason;

        public CsvCellError(int row, string column, string value, string reason)
        {
            Row = row;
            Column = column;
            Value = value;
            Reason = reason;
        }

        public override string ToString()
        {
            var where = Row > 0 ? $"row {Row}" : "row ?";
            return $"  {where}  col `{Column}`  `{Value}` → {Reason}";
        }
    }

    /// <summary>
    /// Thrown when deserialization finds one or more <b>data</b> errors in a CSV.
    /// It aggregates every <see cref="CsvCellError"/> from the file (so the whole file can be
    /// fixed in a single pass) and, once the postprocessor enriches it, names the source asset.
    /// Structural errors (missing column, empty CSV, unknown type) throw plain exceptions and
    /// fail fast instead of being collected here.
    /// </summary>
    public sealed class CsvReaderException : Exception
    {
        /// <summary>Source CSV asset path. Empty until the postprocessor sets it (the reader has no file context).</summary>
        public string FilePath { get; set; } = string.Empty;

        /// <summary>Name of the data class being deserialized.</summary>
        public string ClassName { get; }

        /// <summary>Every per-cell data error found in the file.</summary>
        public IReadOnlyList<CsvCellError> CellErrors { get; }

        public CsvReaderException(string className, IReadOnlyList<CsvCellError> cellErrors)
            : base(BuildMessage(className, string.Empty, cellErrors))
        {
            ClassName = className;
            CellErrors = cellErrors ?? Array.Empty<CsvCellError>();
        }

        /// <summary>
        /// Rebuilds the full message including <see cref="FilePath"/> (which the postprocessor
        /// sets after construction). Prefer this over <see cref="Exception.Message"/> when logging.
        /// </summary>
        public string ToConsoleString()
        {
            return BuildMessage(ClassName, FilePath, CellErrors);
        }

        private static string BuildMessage(string className, string filePath, IReadOnlyList<CsvCellError> cellErrors)
        {
            var count = cellErrors?.Count ?? 0;
            var sb = new StringBuilder();
            sb.Append("CSV import FAILED");
            if (!string.IsNullOrEmpty(filePath))
                sb.Append($" [{filePath}]");
            sb.Append($": {count} data error(s) in `{className}`.");

            if (cellErrors != null)
            {
                foreach (var error in cellErrors)
                {
                    sb.Append('\n');
                    sb.Append(error);
                }
            }

            sb.Append("\nFix the value(s) above and re-import.");
            return sb.ToString();
        }
    }
}
#endif
