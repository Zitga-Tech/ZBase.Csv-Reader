#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CsvReader
{
    public class CsvPostprocessor : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            bool isReaderConfigUpdated = false;
            bool anyCsvProcessed = false;
#if GOOGLE_SHEET_DOWNLOADER
            bool isDownloaderConfigUpdated = false;
#endif

            // Start a fresh validation batch only when the import actually contains CSVs, so
            // an unrelated asset import doesn't wipe a report the user is still reading.
            bool hasCsvImport = importedAssets.Any(
                p => Path.GetExtension(p).Equals(".csv", StringComparison.Ordinal));
            if (hasCsvImport)
            {
                CsvValidationReport.BeginBatch();
            }

            foreach (string assetPath in importedAssets)
            {
                var extension = Path.GetExtension(assetPath);

                if (extension.Equals(".csv", StringComparison.Ordinal))
                {
                    anyCsvProcessed |= ProcessCsv(assetPath);
                    continue;
                }

                // Only lowercase `.csv` is processed. Warn (instead of silently skipping)
                // when a case-variant like `.CSV` lands inside the configured csv folder.
                if (extension.Equals(".csv", StringComparison.OrdinalIgnoreCase)
                    && string.IsNullOrEmpty(CsvConfig.Instance.csvPath) == false
                    && assetPath.IndexOf(CsvConfig.Instance.csvPath, StringComparison.Ordinal) != -1)
                {
                    Debug.LogError(
                        $"CsvReader chỉ xử lý file có phần mở rộng `.csv` (chữ thường). " +
                        $"File `{assetPath}` có phần mở rộng `{extension}` nên bị bỏ qua — hãy đổi tên thành `.csv`.");
                    continue;
                }

                if (extension != ".asset")
                {
                    continue;
                }

                if (isReaderConfigUpdated == false &&
                    assetPath.IndexOf(CsvConfig.Instance.readerConfigPath, StringComparison.Ordinal) != -1)
                {
                    isReaderConfigUpdated = true;
                    continue;
                }

#if GOOGLE_SHEET_DOWNLOADER
                if (isDownloaderConfigUpdated == false && assetPath.IndexOf(CsvConfig.Instance.downloaderConfigPath,
                        StringComparison.Ordinal) != -1)
                {
                    isDownloaderConfigUpdated = true;
                    continue;
                }
#endif

                if (isReaderConfigUpdated
#if GOOGLE_SHEET_DOWNLOADER
                    && isDownloaderConfigUpdated
#endif
                   )
                {
                    break;
                }
            }

            // Persist everything dirtied during CSV processing in a single flush
            // instead of calling SaveAssets once per file/asset.
            if (anyCsvProcessed)
            {
                AssetDatabase.SaveAssets();
            }

            // Surface any collected data errors after the batch completes.
            if (hasCsvImport)
            {
                CsvValidationWindow.ShowIfErrors();
            }

            if (isReaderConfigUpdated)
            {
                CsvDataController.Instance.SetReaderData();
            }

#if GOOGLE_SHEET_DOWNLOADER
            if (isDownloaderConfigUpdated)
            {
                var guids = AssetDatabase.FindAssets("t:ScriptableObject",
                    new[] { CsvConfig.Instance.downloaderConfigPath });

                CsvDataController.Instance.downloaderData = guids.Select(AssetDatabase.GUIDToAssetPath)
                    .Select(AssetDatabase.LoadAssetAtPath<GoogleSheetGroupConfig>).Where(data => data).ToArray();
            }
#endif
        }

        static bool ProcessCsv(string assetPath)
        {
            if (CsvConfig.Instance.csvPath.Equals(string.Empty))
            {
                throw new ArgumentException("Csv path can't be null");
            }

            if (assetPath.IndexOf(CsvConfig.Instance.csvPath, StringComparison.Ordinal) == -1)
            {
                return false;
            }

            var classInformation = CsvDataController.Instance.GetClassInfo(assetPath) ??
                                   throw new ArgumentNullException(
                                       $"Can't find csv config: Asset Path[{assetPath}]");

            foreach (var csvInfo in classInformation.csvInformations)
            {
                var collectionType = CsvReaderUtils.GetType(csvInfo.className) ??
                                     throw new ArgumentNullException(
                                         $"Class name is null: Class Name[{csvInfo.className}], Asset Path[{assetPath}]");

                if (CsvConfig.Instance.scriptableObjectPath.Equals(string.Empty))
                {
                    throw new ArgumentException("ScriptableObject path can't be null");
                }

                if (csvInfo.csvType == CsvData.CsvInfo.CsvType.File)
                {
                    string nameAsset = $"{csvInfo.className}.asset";

                    string assetFile = $"{CsvConfig.Instance.scriptableObjectPath}/{nameAsset}";

                    var gm = GetScriptableObject(assetFile, collectionType);

                    if (csvInfo.csvFile != null)
                    {
                        SetFileToScriptableObject(gm, csvInfo, csvInfo.csvFile.text, assetPath);
                    }
                }
                else
                {
                    // Get all files in the same folders.
                    var directoryInfo = new DirectoryInfo(csvInfo.csvFolderPath);
                    FileInfo[] files = directoryInfo.GetFiles("*.csv");

                    if (csvInfo.separateScriptableObject)
                    {
                        foreach (var file in files)
                        {
                            var distinctPart = file.Name;
                            if (string.IsNullOrEmpty(csvInfo.fileStartWith) == false && distinctPart.StartsWith(csvInfo.fileStartWith))
                            {
                                distinctPart = distinctPart.Substring(csvInfo.fileStartWith.Length);
                            }
                            else if (string.IsNullOrEmpty(csvInfo.fileStartWith) == false)
                            {
                                continue;
                            }

                            if (!assetPath.EndsWith(distinctPart))
                            {
                                continue;
                            }

                            var relativeFilePath = Path.Combine(csvInfo.csvFolderPath, file.Name);

                            var convertedFilePath = relativeFilePath.Replace("\\", "/");
                            var textAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(convertedFilePath);

                            if (textAsset)
                            {
                                distinctPart = distinctPart.Replace(".csv", "");
                                string nameAsset = $"{csvInfo.className}{distinctPart}.asset";
                                string assetFile = $"{CsvConfig.Instance.scriptableObjectPath}/{nameAsset}";

                                var gm = GetScriptableObject(assetFile, collectionType);

                                SetFileToScriptableObject(gm, csvInfo, textAsset.text, convertedFilePath);
                            }
                        }
                    }
                    else
                    {
                        // Get ScriptableObject Info
                        string nameAsset = $"{csvInfo.className}.asset";
                        string assetFile = $"{CsvConfig.Instance.scriptableObjectPath}/{nameAsset}";

                        var gm = GetScriptableObject(assetFile, collectionType);

                        var field = gm.GetType().GetField(csvInfo.fieldSetValue,
                                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                                    ?? throw new ArgumentException(
                                        $"Field to set value not found: Field[{csvInfo.fieldSetValue}], " +
                                        $"Class[{csvInfo.className}], Asset Path[{assetPath}]");

                        // Native Dictionary columns are single-CSV keyed only; this branch merges
                        // many files into one field, which has no single key source. Fail fast.
                        if (CsvReaderUtils.TryGetDictionaryTypes(field.FieldType, out _, out _))
                        {
                            throw new NotSupportedException(
                                $"Dictionary column `{csvInfo.fieldSetValue}` on `{csvInfo.className}` cannot be built from " +
                                "a merged folder (non-separate). Dictionary columns are supported for a single CSV file, or " +
                                "a folder with 'separate ScriptableObject' enabled (one CSV → one dictionary).");
                        }

                        var dataType = CsvReaderUtils.GetElementTypeFromFieldInfo(field);
                        // ===================

                        Type genericListType = typeof(List<>).MakeGenericType(dataType);
                        var resultList = (IList)Activator.CreateInstance(genericListType);
                        {
                            foreach (var file in files)
                            {
                                var relativeFilePath = Path.Combine(csvInfo.csvFolderPath, file.Name);
                                var convertedFilePath = relativeFilePath.Replace("\\", "/");
                                var textAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(convertedFilePath);

                                if (textAsset
                                    && TryDeserialize(convertedFilePath, dataType, textAsset.text, csvInfo.fieldSetValue,
                                        isArray: true, out var resultObj)
                                    && resultObj is Array result)
                                {
                                    foreach (var item in result)
                                        resultList.Add(item);
                                }
                            }

                            Array resultArray = Array.CreateInstance(dataType, resultList.Count);
                            resultList.CopyTo(resultArray, 0);
                            field.SetValue(gm, resultArray);

                            RunConvertMethod(gm, csvInfo, field);
                        }

                        EditorUtility.SetDirty(gm);
                    }
                }
            }

            Debug.Log("Reimport Asset: " + assetPath);

            return true;
        }

        static Object GetScriptableObject(string assetFile, Type collectionType)
        {
            var gm = AssetDatabase.LoadAssetAtPath(assetFile, collectionType);
            if (gm == null)
            {
                gm = ScriptableObject.CreateInstance(collectionType);
                AssetDatabase.CreateAsset(gm, assetFile);
            }

            return gm;
        }

        static void SetFileToScriptableObject(Object gm, CsvData.CsvInfo csvInfo, string text, string sourcePath)
        {
            var field = gm.GetType().GetField(csvInfo.fieldSetValue,
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                        ?? throw new ArgumentException(
                            $"Field to set value not found: Field[{csvInfo.fieldSetValue}], " +
                            $"Class[{csvInfo.className}], Type[{gm.GetType().FullName}]");

            // Native Dictionary column: build a keyed lookup from the [CsvKey] field of the row type.
            if (CsvReaderUtils.TryGetDictionaryTypes(field.FieldType, out var keyType, out var valueType))
            {
                if (TryDeserializeDictionary(sourcePath, keyType, valueType, text, out var dictResult))
                {
                    field.SetValue(gm, dictResult);
                    RunConvertMethod(gm, csvInfo, field);
                    EditorUtility.SetDirty(gm);
                }

                return;
            }

            var dataType = CsvReaderUtils.GetElementTypeFromFieldInfo(field);

            var isArray = field.FieldType.IsArray;

            if (TryDeserialize(sourcePath, dataType, text, csvInfo.fieldSetValue, isArray, out var result) == false)
            {
                return;
            }

            field.SetValue(gm, result);

            RunConvertMethod(gm, csvInfo, field);

            EditorUtility.SetDirty(gm);
        }

        static void RunConvertMethod(Object gm, CsvData.CsvInfo csvInfo, FieldInfo field)
        {
            if (csvInfo.IsUsingConvertMethod() == false)
            {
                return;
            }

            var method = gm.GetType().GetMethod(csvInfo.convertMethod);
            method?.Invoke(gm, null);
            if (field.IsPrivate) field.SetValue(gm, null);
        }

        /// <summary>
        /// Deserialize an array/single value, catching aggregated data errors so the import can
        /// keep going and every file's errors land in the validation report. Structural problems
        /// still propagate (fail fast). Returns false (and writes nothing) when the file had data errors.
        /// </summary>
        static bool TryDeserialize(string sourcePath, Type dataType, string text, string fieldSetValue,
            bool isArray, out object result)
        {
            try
            {
                result = Reader.Deserialize(dataType, text, fieldSetValue, isArray);
                return true;
            }
            catch (CsvReaderException ex)
            {
                ReportCsvException(sourcePath, ex);
                result = null;
                return false;
            }
        }

        static bool TryDeserializeDictionary(string sourcePath, Type keyType, Type valueType, string text,
            out object result)
        {
            try
            {
                result = Reader.DeserializeToDictionary(keyType, valueType, text);
                return true;
            }
            catch (CsvReaderException ex)
            {
                ReportCsvException(sourcePath, ex);
                result = null;
                return false;
            }
        }

        static void ReportCsvException(string sourcePath, CsvReaderException ex)
        {
            if (string.IsNullOrEmpty(ex.FilePath))
            {
                ex.FilePath = sourcePath;
            }

            CsvValidationReport.Report(ex);
            Debug.LogError(ex.ToConsoleString(), AssetDatabase.LoadMainAssetAtPath(ex.FilePath));
        }
    }
}
#endif