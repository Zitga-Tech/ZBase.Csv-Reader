#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;

namespace CsvReader
{
    /// <summary>
    /// Generates a CSV header template from a data class so content designers know exactly
    /// which columns to fill in. Best-effort and mirrors <see cref="Reader"/> semantics:
    /// primitive fields and primitive arrays become one column each; nested objects and
    /// arrays-of-object are expanded (respecting <see cref="CsvColumnAttribute"/>,
    /// <see cref="CsvColumnFormatAttribute"/>, <see cref="CsvColumnIgnore"/> and
    /// <see cref="ConverterAttribute"/>). Deeply or irregularly nested layouts may still
    /// need manual adjustment.
    /// </summary>
    public static class CsvTemplateExporter
    {
        private const BindingFlags FieldFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>
        /// Build the header for a reader config entry (class name + the field the CSV is
        /// deserialized into). Handles primitive-array configs where the column is named
        /// after the field itself.
        /// </summary>
        public static string BuildHeaderForConfig(string className, string fieldSetValue, char separator = ',')
        {
            var type = CsvReaderUtils.GetType(className);

            if (string.IsNullOrEmpty(fieldSetValue))
            {
                return BuildHeader(type, separator);
            }

            var field = type.GetField(fieldSetValue, FieldFlags);
            if (field == null)
            {
                throw new ArgumentException(
                    $"Không tìm thấy field `{fieldSetValue}` trong `{className}` để xuất template.");
            }

            var elementType = CsvReaderUtils.GetElementTypeFromFieldInfo(field);

            // A primitive (array) target is read from a single column named after the field.
            if (CsvReaderUtils.IsPrimitive(elementType))
            {
                return CsvReaderUtils.ConvertCamelCaseToSnakeCase(field.Name);
            }

            return BuildHeader(elementType, separator);
        }

        /// <summary>
        /// Build the header row for a row/element type.
        /// </summary>
        public static string BuildHeader(Type type, char separator = ',')
        {
            var separatorAttr = type.GetCustomAttribute<CsvClassCustomSeparator>();
            if (separatorAttr != null)
            {
                separator = separatorAttr.CustomSeparator;
            }

            var columns = new List<string>();
            CollectColumns(type, "{0}", columns, new HashSet<Type>());
            return string.Join(separator.ToString(), columns);
        }

        private static void CollectColumns(Type type, string inheritedFormat, List<string> columns, HashSet<Type> visited)
        {
            if (type == null || visited.Contains(type))
            {
                return;
            }

            visited.Add(type);

            foreach (var field in type.GetFields(FieldFlags))
            {
                if (field.GetCustomAttributes(typeof(CsvColumnIgnore), true).Length > 0)
                {
                    continue;
                }

                Type csvType;
                try
                {
                    csvType = CsvReaderUtils.TryGetConverter(field).GetFieldType(field);
                }
                catch (Exception)
                {
                    csvType = field.FieldType;
                }

                var columnBase = GetColumnBaseName(field);

                if (IsSingleColumn(csvType))
                {
                    columns.Add(string.Format(inheritedFormat, columnBase));
                    continue;
                }

                // Nested object / array-of-object: children use THIS field's format,
                // replacing the inherited one (matches Reader.Create semantics).
                var childFormat = GetColumnFormat(field);
                var elementType = csvType.IsArray ? csvType.GetElementType() : csvType;
                CollectColumns(elementType, childFormat, columns, visited);
            }

            visited.Remove(type);
        }

        private static bool IsSingleColumn(Type csvType)
        {
            if (CsvReaderUtils.IsPrimitive(csvType))
            {
                return true;
            }

            if (csvType.IsArray)
            {
                var element = csvType.GetElementType();
                return element != null && CsvReaderUtils.IsPrimitive(element);
            }

            return false;
        }

        private static string GetColumnBaseName(FieldInfo field)
        {
            var attributes = field.GetCustomAttributes(typeof(CsvColumnAttribute), true);
            if (attributes.Length > 0)
            {
                return ((CsvColumnAttribute)attributes[0]).ColumnName;
            }

            return CsvReaderUtils.ConvertCamelCaseToSnakeCase(field.Name);
        }

        private static string GetColumnFormat(FieldInfo field)
        {
            var attributes = field.GetCustomAttributes(typeof(CsvColumnFormatAttribute), true);
            if (attributes.Length > 0)
            {
                return ((CsvColumnFormatAttribute)attributes[0]).ColumnFormat;
            }

            return "{0}";
        }
    }
}
#endif
