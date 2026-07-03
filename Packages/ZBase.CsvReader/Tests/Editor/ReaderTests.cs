#if UNITY_EDITOR && ODIN_INSPECTOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;

namespace CsvReader.Tests
{
    /// <summary>
    /// Reflection helpers + shared fixtures for exercising the (mostly private) parsing
    /// internals of <see cref="Reader"/> without going through the Unity asset pipeline.
    /// </summary>
    internal static class ReaderReflection
    {
        private static readonly MethodInfo s_parseCsv = typeof(Reader).GetMethod(
            "ParseCsv", BindingFlags.NonPublic | BindingFlags.Static);

        private static readonly MethodInfo s_getPrimitiveValue = typeof(Reader).GetMethod(
            "GetPrimitiveValue", BindingFlags.NonPublic | BindingFlags.Static);

        public static List<string[]> ParseCsv(string text, char separator = ',')
        {
            Assert.IsNotNull(s_parseCsv, "Reader.ParseCsv not found via reflection (renamed?).");
            return (List<string[]>)s_parseCsv.Invoke(null, new object[] { text, separator });
        }

        public static object GetPrimitiveValue(Type type, string value)
        {
            Assert.IsNotNull(s_getPrimitiveValue, "Reader.GetPrimitiveValue not found via reflection (renamed?).");
            return s_getPrimitiveValue.Invoke(null, new object[] { type, value });
        }

        public static void RunInCulture(string cultureName, Action action)
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(cultureName);
                action();
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }
    }

    [TestFixture]
    public class CsvParserTests
    {
        [Test]
        public void Parses_Simple_Grid()
        {
            var rows = ReaderReflection.ParseCsv("a,b,c\r\nd,e,f");

            Assert.AreEqual(2, rows.Count);
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, rows[0]);
            CollectionAssert.AreEqual(new[] { "d", "e", "f" }, rows[1]);
        }

        [Test]
        public void Quoted_Field_Keeps_Embedded_Separator()
        {
            var rows = ReaderReflection.ParseCsv("\"a,b\",c");

            Assert.AreEqual(1, rows.Count);
            CollectionAssert.AreEqual(new[] { "a,b", "c" }, rows[0]);
        }

        [Test]
        public void Doubled_Quote_Is_Unescaped_To_Single_Quote()
        {
            // CSV: "a""b",c  ->  a"b | c
            var rows = ReaderReflection.ParseCsv("\"a\"\"b\",c");

            Assert.AreEqual(1, rows.Count);
            CollectionAssert.AreEqual(new[] { "a\"b", "c" }, rows[0]);
        }

        [Test]
        public void Quoted_Field_Keeps_Embedded_Newline()
        {
            // A CR/LF *inside* quotes must NOT split the row.
            var rows = ReaderReflection.ParseCsv("\"line1\r\nline2\",tail");

            Assert.AreEqual(1, rows.Count);
            CollectionAssert.AreEqual(new[] { "line1\r\nline2", "tail" }, rows[0]);
        }

        [Test]
        public void Trailing_Separator_Produces_Empty_Last_Field()
        {
            var rows = ReaderReflection.ParseCsv("a,b,");

            Assert.AreEqual(1, rows.Count);
            CollectionAssert.AreEqual(new[] { "a", "b", "" }, rows[0]);
        }

        [Test]
        public void Trailing_Separator_Before_Newline_Produces_Empty_Field()
        {
            var rows = ReaderReflection.ParseCsv("a,b,\r\nc,d,e");

            Assert.AreEqual(2, rows.Count);
            CollectionAssert.AreEqual(new[] { "a", "b", "" }, rows[0]);
            CollectionAssert.AreEqual(new[] { "c", "d", "e" }, rows[1]);
        }

        [Test]
        public void Custom_Separator_Is_Respected()
        {
            var rows = ReaderReflection.ParseCsv("a;b;c", ';');

            Assert.AreEqual(1, rows.Count);
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, rows[0]);
        }
    }

    [TestFixture]
    public class PrimitiveValueTests
    {
        private enum SampleEnum
        {
            Alpha,
            Beta,
            Gamma
        }

        [Test]
        public void Float_Parses_With_InvariantCulture_Under_CommaDecimalLocale()
        {
            // Regression guard for locale-dependent parsing: "1.5" must be 1.5f even when
            // the current culture uses ',' as the decimal separator (e.g. de-DE).
            ReaderReflection.RunInCulture("de-DE", () =>
            {
                var value = (float)ReaderReflection.GetPrimitiveValue(typeof(float), "1.5");
                Assert.AreEqual(1.5f, value, 0.0001f);
            });
        }

        [Test]
        public void Double_Parses_With_InvariantCulture_Under_CommaDecimalLocale()
        {
            ReaderReflection.RunInCulture("de-DE", () =>
            {
                var value = (double)ReaderReflection.GetPrimitiveValue(typeof(double), "1234.56");
                Assert.AreEqual(1234.56d, value, 0.0001d);
            });
        }

        [Test]
        public void Int_Parses_Regardless_Of_Culture()
        {
            ReaderReflection.RunInCulture("fr-FR", () =>
            {
                var value = (int)ReaderReflection.GetPrimitiveValue(typeof(int), "42");
                Assert.AreEqual(42, value);
            });
        }

        [Test]
        public void Enum_Parses_By_Name()
        {
            var value = (SampleEnum)ReaderReflection.GetPrimitiveValue(typeof(SampleEnum), "Beta");
            Assert.AreEqual(SampleEnum.Beta, value);
        }

        [Test]
        public void Bool_Parses_TrueFalse_Words()
        {
            Assert.IsTrue((bool)ReaderReflection.GetPrimitiveValue(typeof(bool), "TRUE"));
            Assert.IsFalse((bool)ReaderReflection.GetPrimitiveValue(typeof(bool), "FALSE"));
        }

        [Test]
        public void Empty_Value_Returns_Type_Default()
        {
            Assert.AreEqual(string.Empty, ReaderReflection.GetPrimitiveValue(typeof(string), ""));
            Assert.AreEqual(0, (int)ReaderReflection.GetPrimitiveValue(typeof(int), ""));
            Assert.AreEqual(0f, (float)ReaderReflection.GetPrimitiveValue(typeof(float), ""), 0.0001f);
            Assert.IsFalse((bool)ReaderReflection.GetPrimitiveValue(typeof(bool), ""));
        }
    }

    /// <summary>
    /// Proves the downloader escaping (<see cref="CsvDownloaderUtils.EscapeCsvField"/>) and the
    /// reader parser round-trip: any raw cell value survives Escape -> Parse unchanged.
    /// This is the guarantee that prevents cells containing commas/quotes/newlines from
    /// corrupting the generated CSV.
    /// </summary>
    [TestFixture]
    public class CsvEscapeRoundTripTests
    {
        [TestCase("plain")]
        [TestCase("with,comma")]
        [TestCase("with\"quote")]
        [TestCase("with \"\"double\"\" quotes")]
        [TestCase("multi\r\nline")]
        [TestCase("trailing,")]
        [TestCase("")]
        public void Single_Value_RoundTrips(string raw)
        {
            var line = CsvDownloaderUtils.EscapeCsvField(raw);
            var rows = ReaderReflection.ParseCsv(line);

            if (raw.Length == 0)
            {
                // An empty field on its own line yields no row (nothing to add).
                Assert.AreEqual(0, rows.Count);
                return;
            }

            Assert.AreEqual(1, rows.Count);
            Assert.AreEqual(1, rows[0].Length);
            Assert.AreEqual(raw, rows[0][0]);
        }

        [Test]
        public void Multiple_Values_On_One_Line_RoundTrip()
        {
            var raw = new[] { "hello, world", "he said \"hi\"", "normal" };

            var line = string.Join(",", Array.ConvertAll(raw, s => CsvDownloaderUtils.EscapeCsvField(s)));
            var rows = ReaderReflection.ParseCsv(line);

            Assert.AreEqual(1, rows.Count);
            CollectionAssert.AreEqual(raw, rows[0]);
        }
    }

    /// <summary>
    /// End-to-end <see cref="Reader.Deserialize"/> over a flat POCO, exercising the whole
    /// pipeline (parse -> table -> element counting -> reflection field set) under a
    /// comma-decimal locale.
    /// </summary>
    [TestFixture]
    public class ReaderDeserializeTests
    {
        public class MonsterRow
        {
            public string name;
            public int hp;
            public int level;
            public float rate;
        }

        private const string Csv =
            "name,hp,level,rate\r\n" +
            "goblin,100,3,1.5\r\n" +
            "orc,250,7,0.25\r\n";

        [Test]
        public void Deserialize_Array_Populates_All_Fields()
        {
            ReaderReflection.RunInCulture("de-DE", () =>
            {
                var result = (MonsterRow[])Reader.Deserialize(typeof(MonsterRow), Csv, "name", isArray: true);

                Assert.AreEqual(2, result.Length);

                Assert.AreEqual("goblin", result[0].name);
                Assert.AreEqual(100, result[0].hp);
                Assert.AreEqual(3, result[0].level);
                Assert.AreEqual(1.5f, result[0].rate, 0.0001f);

                Assert.AreEqual("orc", result[1].name);
                Assert.AreEqual(250, result[1].hp);
                Assert.AreEqual(7, result[1].level);
                Assert.AreEqual(0.25f, result[1].rate, 0.0001f);
            });
        }
    }
}
#endif
