#if UNITY_EDITOR
using System.Collections.Generic;

namespace CsvReader
{
    /// <summary>
    /// Accumulates the data-error reports produced during a single asset-import batch so the
    /// <see cref="CsvValidationWindow"/> can present every failure across every CSV at once.
    /// The postprocessor calls <see cref="BeginBatch"/> before importing and <see cref="Report"/>
    /// for each file whose deserialization threw a <see cref="CsvReaderException"/>.
    /// </summary>
    public static class CsvValidationReport
    {
        private static readonly List<CsvReaderException> s_entries = new List<CsvReaderException>();

        public static IReadOnlyList<CsvReaderException> Entries => s_entries;

        public static bool HasErrors => s_entries.Count > 0;

        /// <summary>Total per-cell errors across all reported files.</summary>
        public static int TotalCellErrors
        {
            get
            {
                var total = 0;
                foreach (var entry in s_entries)
                {
                    total += entry.CellErrors.Count;
                }

                return total;
            }
        }

        /// <summary>Clear the report at the start of an import batch.</summary>
        public static void BeginBatch()
        {
            s_entries.Clear();
        }

        /// <summary>Record a failed file's aggregated data errors.</summary>
        public static void Report(CsvReaderException exception)
        {
            if (exception != null)
            {
                s_entries.Add(exception);
            }
        }

        public static void Clear()
        {
            s_entries.Clear();
        }
    }
}
#endif
