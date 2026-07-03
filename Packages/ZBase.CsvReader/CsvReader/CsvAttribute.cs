using System;

namespace CsvReader
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public class CsvClassCustomSeparator : Attribute
    {
        public readonly char CustomSeparator;

        public CsvClassCustomSeparator(char customSeparator = ',')
        {
            this.CustomSeparator = customSeparator;
        }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public class CsvClassCustomPrimitiveArray : Attribute
    {
        public readonly char CustomSeparator;

        public CsvClassCustomPrimitiveArray(char customSeparator = '~')
        {
            this.CustomSeparator = customSeparator;
        }
    }

    public class CsvColumnAttribute : Attribute
    {
        #region Properties

        public string ColumnName { get; set; }

        #endregion Properties
    }

    public class CsvColumnIgnore : Attribute
    {
    }

    /// <summary>
    /// Marks the field of a row/element type that serves as the key when the CSV is
    /// deserialized into a <see cref="System.Collections.Generic.Dictionary{TKey,TValue}"/>.
    /// The field is still read as a normal column; it is additionally used as the dictionary key.
    /// Exactly one field per element type may carry this attribute.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public class CsvKeyAttribute : Attribute
    {
    }

    public class CsvColumnFormatAttribute : Attribute
    {
        #region Properties

        public string ColumnFormat { get; set; }

        #endregion Properties
    }
}