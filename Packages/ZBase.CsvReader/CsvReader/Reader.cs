#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Assertions;

namespace CsvReader
{
    public static class Reader
    {
        private static char s_csvSeparator;
        private static char s_primitiveArraySeparator;
        private static bool s_isCustomPrimitiveArray;

        // Per-file collector for data (per-cell) errors. Structural problems still fail fast;
        // bad cell values are gathered here and thrown together at the end of a public entry
        // point so the whole file can be fixed in one pass. Reset by BeginCollect.
        private static List<CsvCellError> s_cellErrors;

        public static object Deserialize(Type type, string text, string fieldSetValue, bool isArray = true)
        {
            BeginCollect(type);

            var rows = ParseCsv(text, s_csvSeparator);
            var result = isArray
                ? CreateArray(type, rows, fieldSetValue)
                : CreateSingle(type, rows, fieldSetValue);

            ThrowIfCellErrors(type);
            return result;
        }

        /// <summary>
        /// Deserialize a CSV directly into a <see cref="Dictionary{TKey,TValue}"/> keyed by the
        /// <typeparamref name="valueType"/> field marked with <see cref="CsvKeyAttribute"/>.
        /// Scope is a single CSV → single dictionary (keyed lookup); it does not aggregate
        /// multiple files. The returned dictionary is exactly <c>Dictionary&lt;keyType, valueType&gt;</c>
        /// so it can be assigned to the target field directly.
        /// </summary>
        public static object DeserializeToDictionary(Type keyType, Type valueType, string text)
        {
            BeginCollect(valueType);

            // Structural validation first (fails fast, independent of row data).
            var keyField = CsvReaderUtils.GetCsvKeyField(valueType);
            if (keyField.FieldType != keyType)
            {
                throw new InvalidOperationException(
                    $"Dictionary key type mismatch: field `{valueType.Name}.{keyField.Name}` is " +
                    $"`{keyField.FieldType.Name}` but the Dictionary key is `{keyType.Name}`. " +
                    "Make the [CsvKey] field the same type as the dictionary key."
                );
            }

            var rows = ParseCsv(text, s_csvSeparator);
            var array = (Array)CreateArray(valueType, rows, null);

            var dictType = typeof(Dictionary<,>).MakeGenericType(keyType, valueType);
            var dict = (IDictionary)Activator.CreateInstance(dictType);

            for (int i = 0; i < array.Length; i++)
            {
                var item = array.GetValue(i);
                var key = keyField.GetValue(item);

                if (key == null)
                {
                    s_cellErrors?.Add(new CsvCellError(-1, keyField.Name, string.Empty, "null [CsvKey] value"));
                    continue;
                }

                if (dict.Contains(key))
                {
                    s_cellErrors?.Add(new CsvCellError(-1, keyField.Name, key.ToString(),
                        "duplicate [CsvKey] value — keys must be unique in a Dictionary column"));
                    continue;
                }

                dict[key] = item;
            }

            ThrowIfCellErrors(valueType);
            return dict;
        }

        private static void BeginCollect(Type type)
        {
            s_csvSeparator = GetCsvSeparator(type);
            (s_isCustomPrimitiveArray, s_primitiveArraySeparator) = GetCsvPrimitiveArraySeparator(type);
            s_cellErrors = new List<CsvCellError>();
        }

        private static void ThrowIfCellErrors(Type type)
        {
            if (s_cellErrors != null && s_cellErrors.Count > 0)
            {
                throw new CsvReaderException(type.Name, s_cellErrors);
            }
        }

        /// <summary>
        /// Parse a single data cell, collecting (rather than throwing on) a bad value so the rest
        /// of the file can still be scanned. On failure it records a <see cref="CsvCellError"/>
        /// and returns the type default so deserialization can continue; the accumulated errors
        /// are thrown together by the public entry point.
        /// </summary>
        /// <param name="type">Target field/element type.</param>
        /// <param name="value">Raw cell value.</param>
        /// <param name="rowIndex">Internal row index (0-based, header included); reported as 1-based file line.</param>
        /// <param name="column">Column name for the error report.</param>
        private static object ParseCell(Type type, string value, int rowIndex, string column)
        {
            try
            {
                return GetPrimitiveValue(type, value);
            }
            catch (Exception ex)
            {
                s_cellErrors?.Add(new CsvCellError(rowIndex + 1, column, value, ex.Message));
                return GetPrimitiveValue(type, string.Empty);
            }
        }

        private static Dictionary<string, int> CreateTable(List<string[]> rows)
        {
            if (rows == null || rows.Count == 0)
            {
                throw new InvalidOperationException(
                    "CSV rỗng: không tìm thấy dòng header/dữ liệu để deserialize."
                );
            }

            Dictionary<string, int> table = new Dictionary<string, int>();

            for (int i = 0; i < rows[0].Length; i++)
            {
                string id = rows[0][i];
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }
                if (CsvReaderUtils.IsValidKeyFormat(id))
                {
                    var camelId = CsvReaderUtils.ConvertSnakeCaseToCamelCase(id);

                    if (!table.ContainsKey(camelId))
                    {
                        table.Add(camelId, i);
                    }
                    else
                    {
                        throw new Exception("Key is duplicate: " + id);
                    }
                }
                else
                {
                    throw new Exception("Key is not valid: " + id);
                }
            }

            return table;
        }

        private static object CreateSingle(Type type, List<string[]> rows, string fieldSetValue)
        {
            var table = CreateTable(rows);
            
            return Create(1, 0, rows, table, type);
        }

        private static object CreateArray(Type type, List<string[]> rows, string fieldSetValue)
        {
            var (countElement, startRows) = CountNumberElement(1, 0, 0, rows);
            Array arrayValue = Array.CreateInstance(type, countElement);

            var table = CreateTable(rows);

            var isPrimitive = CsvReaderUtils.IsPrimitive(type);
            if (isPrimitive)
            {
                if(table.TryGetValue(fieldSetValue, out var idx))
                {
                    for (int i = 0; i < arrayValue.Length; i++)
                    {
                        object rowData = ParseCell(type, rows[startRows[i]][idx], startRows[i], fieldSetValue);
                        arrayValue.SetValue(rowData, i);
                    }
                }else
                {
                    throw new Exception($"Not found field to set value: {fieldSetValue}");
                }
            }
            else
            {
                for (int i = 0; i < arrayValue.Length; i++)
                {
                    object rowData = isPrimitive ? GetPrimitiveValue(type, rows[startRows[i]][0]) : Create(startRows[i], 0, rows, table, type);
                    arrayValue.SetValue(rowData, i);
                }
            }
            
            return arrayValue;
        }

        static object Create(int index, int parentIndex, List<string[]> rows, Dictionary<string, int> table, Type type, string format = "{0}")
        {
            object variable = Activator.CreateInstance(type);

            FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            var cols = rows[index];

            foreach (FieldInfo field in fields)
            {
                var ignoredAttributes = field.GetCustomAttributes(typeof(CsvColumnIgnore), true);

                if (ignoredAttributes.Length > 0) continue;

                var converter = CsvReaderUtils.TryGetConverter(field);
                var fieldType = converter.GetFieldType(field);
                var isPrimitive = CsvReaderUtils.IsPrimitive(fieldType, s_isCustomPrimitiveArray);

                if (isPrimitive)
                {
                    var csvColumnName = GetFieldCsvColumnName(field, format);

                    if (table.TryGetValue(csvColumnName, out var idx))
                    {
                        SetValuePrimitive(variable, field, idx < cols.Length ? cols[idx] : string.Empty, converter,
                            index, csvColumnName);
                    }
                    else
                    {
                        throw new KeyNotFoundException(
                            $"CSV thiếu cột `{csvColumnName}` cho field `{field.Name}` của `{type.Name}` " +
                            $"(index={index}, parentIndex={parentIndex}). " +
                            $"Hãy thêm cột vào CSV, hoặc đánh dấu field bằng [CsvColumnIgnore]."
                        );
                    }
                }
                else
                {
                    var fieldFormat = GetCsvColumnFormat(field);

                    if (fieldType.IsArray)
                    {
                        var elementType = CsvReaderUtils.GetElementTypeFromFieldInfo(field);

                        string csvColumnName = GetFieldCsvColumnName(field, format);

                        int objectIndex;

                        var isElementPrimitive = CsvReaderUtils.IsPrimitive(elementType);

                        if (isElementPrimitive)
                        {
                            if (table.TryGetValue(csvColumnName, out var value))
                            {
                                objectIndex = value;
                                Assert.IsTrue(objectIndex < cols.Length);
                            }
                            else
                            {
                                throw new KeyNotFoundException(
                                    $"Key `{csvColumnName}` does not exist at index={index}, parentIndex={parentIndex}."
                                );
                            }
                        }
                        else
                        {
                            objectIndex = GetObjectIndex(elementType, table, fieldFormat);
                        }

                        var (countElement, startRows) = CountNumberElement(index, objectIndex, parentIndex, rows);

                        Array arrayValue = Array.CreateInstance(elementType, countElement);

                        for (int i = 0; i < arrayValue.Length; i++)
                        {
                            if (isElementPrimitive)
                            {
                                var value = rows[startRows[i]][objectIndex];
                                var primitiveValue = ParseCell(elementType, value, startRows[i], csvColumnName);
                                arrayValue.SetValue(primitiveValue, i);
                            }
                            else
                            {
                                var value = Create(startRows[i], objectIndex, rows, table, elementType, fieldFormat);
                                arrayValue.SetValue(value, i);
                            }
                        }

                        field.SetValue(variable, converter.Convert(arrayValue));
                    }
                    else
                    {
                        var typeName = fieldType.FullName;
                        if (typeName == null)
                        {
                            throw new Exception("Full name is nil");
                        }

                        Type elementType = CsvReaderUtils.GetType(typeName);

                        var objectIndex = GetObjectIndex(elementType, table);

                        var value = Create(index, objectIndex, rows, table, elementType, fieldFormat);

                        field.SetValue(variable, converter.Convert(value));
                    }
                }
            }

            return variable;
        }

        static void SetValuePrimitive(object variable, FieldInfo field, string value, in ConverterInfo converter,
            int rowIndex, string column)
        {
            var type = converter.GetFieldType(field);

            if (string.IsNullOrEmpty(value))
            {
                value = GetDefaultValue(field);
            }

            if (type.IsArray)
            {
                Type elementType = type.GetElementType();
                string[] element = value.Split(s_primitiveArraySeparator);
                Array arrayValue = Array.CreateInstance(elementType ?? throw new InvalidOperationException(), element.Length);

                for (int i = 0; i < element.Length; i++)
                {
                    // Route every element through ParseCell so string/enum/bool/numeric and empty
                    // values are handled consistently with scalar fields, and bad values are
                    // collected rather than aborting on the first one.
                    arrayValue.SetValue(ParseCell(elementType, element[i], rowIndex, column), i);
                }

                field.SetValue(variable, converter.Convert(arrayValue));
            }
            else
            {
                var primitiveValue = ParseCell(type, value, rowIndex, column);
                field.SetValue(variable, converter.Convert(primitiveValue));
            }
        }

        private static object GetPrimitiveValue(Type type, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                if (type == typeof(string))
                    return string.Empty;
                if (type.IsEnum)
                    return CsvReaderUtils.GetDefaultValue(type);
                if (type == typeof(bool))
                    return false;
                if (type.IsNumeric())
                    return Convert.ChangeType(0, type, CultureInfo.InvariantCulture);
                return Activator.CreateInstance(type);
            }

            if (type.IsEnum)
            {
                // Keep case-sensitive behaviour; wrap to give an actionable error with context.
                try
                {
                    return Enum.Parse(type, value);
                }
                catch (Exception)
                {
                    throw new FormatException(
                        $"Giá trị enum không hợp lệ: `{value}` cho kiểu `{type.Name}`. " +
                        $"Các giá trị hợp lệ: {string.Join(", ", Enum.GetNames(type))}."
                    );
                }
            }

            if (type == typeof(bool))
                return ParseBool(value);

            if (value.IndexOf('.') != -1 &&
                     (type == typeof(int) || type == typeof(long) ||
                      type == typeof(short)))
            {
                float f = (float) Convert.ChangeType(value, typeof(float), CultureInfo.InvariantCulture);
                return Convert.ChangeType(f, type, CultureInfo.InvariantCulture);
            }

            if (type == typeof(string))
                return value;

            return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Parse a boolean cell. Accepts <c>1</c>/<c>0</c> in addition to
        /// <c>true</c>/<c>false</c> (case-insensitive, trimmed) since spreadsheets
        /// commonly use numeric booleans.
        /// </summary>
        private static bool ParseBool(string value)
        {
            var v = value.Trim();

            if (v == "1")
                return true;
            if (v == "0")
                return false;
            if (bool.TryParse(v, out var b))
                return b;

            throw new FormatException(
                $"Giá trị bool không hợp lệ: `{value}`. Chấp nhận: 1/0/true/false."
            );
        }

        private static List<string[]> ParseCsv(string text, char separator = ',')
        {
            List<string[]> lines = new List<string[]>();
            List<string> line = new List<string>();
            StringBuilder token = new StringBuilder();
            bool quotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                if (quotes)
                {
                    if ((text[i] == '\\' && i + 1 < text.Length && text[i + 1] == '\"') ||
                        (text[i] == '\"' && i + 1 < text.Length && text[i + 1] == '\"'))
                    {
                        token.Append('\"');
                        i++;
                    }
                    else switch (text[i])
                    {
                        case '\\' when i + 1 < text.Length && text[i + 1] == 'n':
                            token.Append('\n');
                            i++;
                            break;
                        case '\"':
                        {
                            line.Add(token.ToString());
                            token = new StringBuilder();
                            quotes = false;
                            if (i + 1 < text.Length && text[i + 1] == separator)
                                i++;
                            break;
                        }
                        default:
                            token.Append(text[i]);
                            break;
                    }
                }
                else if (text[i] == '\r' || text[i] == '\n')
                {
                    if (token.Length > 0 || (i > 0 && text[i - 1] == separator))
                    {
                        line.Add(token.ToString());
                        token = new StringBuilder();
                    }

                    if (line.Count > 0)
                    {
                        lines.Add(line.ToArray());
                        line.Clear();
                    }
                }
                else if (text[i] == separator)
                {
                    line.Add(token.ToString());
                    token = new StringBuilder();
                }
                else if (text[i] == '\"')
                {
                    quotes = true;
                }
                else
                {
                    token.Append(text[i]);
                }
            }

            if (token.Length > 0 || (text.Length > 0 && text[text.Length - 1] == separator))
            {
                line.Add(token.ToString());
            }

            if (line.Count > 0)
            {
                lines.Add(line.ToArray());
            }

            return lines;
        }

        /// <summary>
        /// Returns the left-most column index that belongs to <paramref name="type"/> — i.e.
        /// the smallest column index among that type's mapped fields. Used as the "anchor"
        /// column when detecting where a nested object/array starts. Returns
        /// <see cref="int.MaxValue"/> when none of the type's fields are present in the table.
        /// </summary>
        /// <param name="type">The element type whose columns are being located.</param>
        /// <param name="table">Header name → column index map.</param>
        /// <param name="format">Optional column-name format inherited from the parent field.</param>
        /// <returns>The minimum column index of the type's fields.</returns>
        private static int GetObjectIndex(Type type, Dictionary<string, int> table, string format = "{0}")
        {
            int minIndex = int.MaxValue;
            FieldInfo[] fieldInfo = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (FieldInfo tmp in fieldInfo)
            {
                var fieldName = GetFieldCsvColumnName(tmp, format);
                if (table.TryGetValue(fieldName, out var idx))
                {
                    if (idx < minIndex)
                        minIndex = idx;
                }
                else
                {
                    //Debug.Log("Miss " + tmp.Name);
                }
            }

            return minIndex;
        }

        /// <summary>
        /// Counts how many elements a (possibly nested) array spans starting at
        /// <paramref name="rowIndex"/>, and returns the row index where each element begins.
        /// An element boundary is detected via the anchor column <paramref name="objectIndex"/>
        /// being non-empty while the parent column <paramref name="parentIndex"/> is empty
        /// (a continuation row of the same parent), stopping when the parent column starts a
        /// new record.
        /// </summary>
        /// <param name="rowIndex">Row to start scanning from.</param>
        /// <param name="objectIndex">Anchor column of the element type.</param>
        /// <param name="parentIndex">Anchor column of the parent record.</param>
        /// <param name="rows">All parsed CSV rows.</param>
        /// <returns>(element count, list of start-row indices).</returns>
        private static (int, List<int>) CountNumberElement(int rowIndex, int objectIndex, int parentIndex,
            List<string[]> rows)
        {
            int count = 0;
            var startRows = new List<int>();

            for (int i = rowIndex; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row.Length > objectIndex && row[objectIndex].Equals(string.Empty) == false)
                {
                    if (objectIndex == parentIndex)
                    {
                        count++;
                        startRows.Add(i);
                    }
                    else if ( row.Length > parentIndex && row[parentIndex].Equals(string.Empty) || i == rowIndex)
                    {
                        count++;
                        startRows.Add(i);
                    }
                    else
                    {
                        break;
                    }
                }
            }

            return (count, startRows);
        }

        private static string GetFieldCsvColumnName(FieldInfo fieldInfo, string format)
        {
            object[] attributes = fieldInfo.GetCustomAttributes(typeof(CsvColumnAttribute), true);

            if (attributes.Length > 0)
            {
                CsvColumnAttribute csvColumnAttribute = (CsvColumnAttribute)attributes[0];
                return CsvReaderUtils.ConvertSnakeCaseToCamelCase(string.Format(format, csvColumnAttribute.ColumnName));
            }

            return CsvReaderUtils.ConvertSnakeCaseToCamelCase(string.Format(format, fieldInfo.Name));
        }

        private static string GetCsvColumnFormat(FieldInfo fieldInfo)
        {
            object[] attributes = fieldInfo.GetCustomAttributes(typeof(CsvColumnFormatAttribute), true);
            if (attributes.Length > 0)
            {
                CsvColumnFormatAttribute csvColumnFormatAttribute = (CsvColumnFormatAttribute)attributes[0];
                return csvColumnFormatAttribute.ColumnFormat;
            }

            return "{0}";
        }

        private static char GetCsvSeparator(Type type)
        {
            char separator = ',';
            object[] attributes = type.GetCustomAttributes(typeof(CsvClassCustomSeparator), true);
            if (attributes.Length > 0)
            {
                CsvClassCustomSeparator csvColumnFormatAttribute = (CsvClassCustomSeparator)attributes[0];
                separator = csvColumnFormatAttribute.CustomSeparator;
            }

            return separator;
        }

        private static (bool ,char) GetCsvPrimitiveArraySeparator(Type type)
        {
            object[] attributes = type.GetCustomAttributes(typeof(CsvClassCustomPrimitiveArray), true);
            if (attributes.Length > 0)
            {
                CsvClassCustomPrimitiveArray csvColumnFormatAttribute = (CsvClassCustomPrimitiveArray)attributes[0];

                Assert.AreNotEqual(s_csvSeparator, csvColumnFormatAttribute.CustomSeparator);
                return (true, csvColumnFormatAttribute.CustomSeparator);
            }

            char defaultSeparator = '~';
            Assert.AreNotEqual(s_csvSeparator, defaultSeparator);

            return (false, defaultSeparator);
        }

        private static string GetDefaultValue(FieldInfo fieldInfo)
        {
            object[] attributes = fieldInfo.GetCustomAttributes(typeof(DefaultValueAttribute), true);
            if (attributes.Length > 0)
            {
                DefaultValueAttribute csvDefaultAttribute = (DefaultValueAttribute)attributes[0];

                return csvDefaultAttribute.Value.ToString();
            }

            var type = fieldInfo.FieldType;
            
            if (type == typeof(string))
            {
                return string.Empty;
            }
            if (type.IsNumeric())
            {
                return "0";
            }
            if (type == typeof(bool))
            {
                return "FALSE";
            }
            if (type.IsEnum)
            {
                return CsvReaderUtils.GetDefaultValue(type).ToString();
            }
                
            throw new Exception($"{typeof(Type).FullName} is not support default value. Current support (string, numeric, enum, true/false");
        }
    }
}
#endif
