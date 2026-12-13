using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Ared.Core.AutoSheetData.Data;
using UnityEditor;

namespace Ared.Core.AutoSheetData.Editor
{
    internal static class SchemaUtils
    {
        private static readonly HashSet<string> CSharpKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
            "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
            "void", "volatile", "while"
        };

        internal static string ToCSharpType(EColumnType t) => t switch
        {
            EColumnType.Int => "int",
            EColumnType.Float => "float",
            _ => "string"
        };

        internal static string ToCSharpTypeName(Type type, string currentNamespace = null)
        {
            if (type == null) return "string";

            var typeParts = new Stack<string>();
            var cur = type;
            while (cur != null)
            {
                typeParts.Push(cur.Name);
                cur = cur.DeclaringType;
            }
            var nestedName = string.Join(".", typeParts);

            if (string.IsNullOrEmpty(type.Namespace))
                return $"global::{nestedName}";

            if (!string.IsNullOrEmpty(currentNamespace) &&
                string.Equals(type.Namespace, currentNamespace, StringComparison.Ordinal))
                return nestedName;

            return $"global::{type.Namespace}.{nestedName}";
        }

        internal static object ConvertValue(string raw, EColumnType t)
        {
            try
            {
                switch (t)
                {
                    case EColumnType.Int:
                        if (int.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var i)) return i;
                        return 0;
                    case EColumnType.Float:
                        if (float.TryParse((raw ?? "").Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var f)) return f;
                        return 0f;
                    default:
                        return raw ?? string.Empty;
                }
            }
            catch { return t == EColumnType.String ? raw ?? string.Empty : 0; }
        }

        internal static bool TryConvertEnumValue(string raw, Type enumType, out object result)
        {
            if (enumType == null || !enumType.IsEnum)
            {
                result = null;
                return false;
            }

            if (string.IsNullOrWhiteSpace(raw))
            {
                result = Activator.CreateInstance(enumType);
                return true;
            }

            var trimmed = raw.Trim();
            var names = Enum.GetNames(enumType);

            // 1. Exact case-insensitive name match
            foreach (var name in names)
            {
                if (string.Equals(name, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    result = Enum.Parse(enumType, name);
                    return true;
                }
            }

            // 2. Sanitized enum member name match (handles spaces, hyphens, leading digits, etc.)
            var sanitized = SanitizeEnumMemberName(trimmed);
            foreach (var name in names)
            {
                if (string.Equals(name, sanitized, StringComparison.OrdinalIgnoreCase))
                {
                    result = Enum.Parse(enumType, name);
                    return true;
                }
            }

            // 3. Normalized alphanumeric match (handles e.g. "main menu" <-> "MAIN_MENU" / "MainMenu")
            var normalizedInput = NormalizeForComparison(trimmed);
            if (!string.IsNullOrEmpty(normalizedInput))
            {
                foreach (var name in names)
                {
                    if (string.Equals(NormalizeForComparison(name), normalizedInput, StringComparison.OrdinalIgnoreCase))
                    {
                        result = Enum.Parse(enumType, name);
                        return true;
                    }
                }
            }

            // 4. Numeric enum value match (only if explicitly defined on the enum)
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal) &&
                Enum.IsDefined(enumType, intVal))
            {
                result = Enum.ToObject(enumType, intVal);
                return true;
            }

            result = Activator.CreateInstance(enumType);
            return false;
        }

        internal static EColumnType DetectColumnType(IEnumerable<string> cells)
        {
            if (cells == null)
                return EColumnType.String;

            bool hasAnyValue = false;
            bool hasFloat = false;

            foreach (var cell in cells)
            {
                if (string.IsNullOrWhiteSpace(cell))
                    continue;

                hasAnyValue = true;
                var cellType = DetectCellType(cell);
                if (cellType == EColumnType.String)
                    return EColumnType.String;

                if (cellType == EColumnType.Float)
                    hasFloat = true;
            }

            if (!hasAnyValue)
                return EColumnType.String;

            return hasFloat ? EColumnType.Float : EColumnType.Int;
        }

        internal static EColumnType DetectCellType(string sample)
        {
            if (string.IsNullOrWhiteSpace(sample))
                return EColumnType.String;

            var norm = sample.Trim();

            // If it looks like a float (has decimal separator or exponent), try float first
            bool looksFloat = norm.Contains(".") || norm.Contains(",") || norm.IndexOf('e') >= 0 || norm.IndexOf('E') >= 0;
            if (looksFloat)
            {
                var nf = norm.Replace(',', '.');
                if (float.TryParse(nf, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedFloat) &&
                    !float.IsNaN(parsedFloat) && !float.IsInfinity(parsedFloat))
                    return EColumnType.Float;
            }

            // Try integer (allow leading +/-, no thousands separators)
            if (int.TryParse(norm, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                return EColumnType.Int;

            // Fallback: very large whole numbers that overflow int can still fit in float
            {
                var nf = norm.Replace(',', '.');
                if (float.TryParse(nf, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedFloat) &&
                    !float.IsNaN(parsedFloat) && !float.IsInfinity(parsedFloat))
                    return EColumnType.Float;
            }

            return EColumnType.String;
        }

        internal static List<string> ExtractDistinctValues(IEnumerable<string> cells)
        {
            var result = new List<string>();
            if (cells == null) return result;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cell in cells)
            {
                if (string.IsNullOrWhiteSpace(cell)) continue;
                var trimmed = cell.Trim();
                if (seen.Add(trimmed))
                    result.Add(trimmed);
            }
            return result;
        }

        internal static string BuildDefaultEnumName(string sheetName, string columnName)
        {
            var sheetPart = string.IsNullOrWhiteSpace(sheetName) ? string.Empty : SanitizeEnumTypeName(sheetName);
            var colPart = string.IsNullOrWhiteSpace(columnName) ? "Value" : SanitizeEnumTypeName(columnName);
            if (string.IsNullOrEmpty(sheetPart))
                return colPart.StartsWith("E", StringComparison.Ordinal) && colPart.Length > 1 && char.IsUpper(colPart[1])
                    ? colPart
                    : $"E{colPart}";
            return $"E{sheetPart}{colPart}";
        }

        internal static string SanitizeEnumMemberName(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "None";

            var words = SplitWords(input);
            var sb = new StringBuilder();
            foreach (var word in words)
            {
                if (word.Length == 0) continue;
                sb.Append(char.ToUpperInvariant(word[0]));
                if (word.Length > 1) sb.Append(word.Substring(1));
            }

            var result = sb.ToString();
            if (string.IsNullOrEmpty(result)) return "Value";
            if (char.IsDigit(result[0])) result = "_" + result;
            if (CSharpKeywords.Contains(result)) result = "_" + result;
            return result;
        }

        internal static List<string> BuildUniqueEnumMembers(IEnumerable<string> rawValues)
        {
            var result = new List<string>();
            if (rawValues == null) return result;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in rawValues)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var member = SanitizeEnumMemberName(raw);
                if (seen.Add(member))
                    result.Add(member);
            }
            return result;
        }

        internal static Type ResolveEnumType(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
                return null;

            var trimmed = typeName.Trim();
            if (trimmed.StartsWith("global::", StringComparison.Ordinal))
                trimmed = trimmed.Substring("global::".Length);

            // Direct Type.GetType (handles assembly-qualified names)
            var direct = Type.GetType(trimmed);
            if (direct != null && direct.IsEnum)
                return direct;

            // Search all loaded assemblies by exact FullName
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(trimmed);
                if (t != null && t.IsEnum)
                    return t;
            }

            // Fallback: match nested types written with '.' instead of '+', or unique short name
            var allEnums = TypeCache.GetTypesDerivedFrom<Enum>();
            foreach (var t in allEnums)
            {
                if (t.FullName == null) continue;
                if (string.Equals(t.FullName.Replace('+', '.'), trimmed, StringComparison.Ordinal))
                    return t;
            }

            // Unique short name match
            Type shortMatch = null;
            int shortMatchCount = 0;
            foreach (var t in allEnums)
            {
                if (!t.IsPublic && !t.IsNestedPublic) continue;
                if (string.Equals(t.Name, trimmed, StringComparison.Ordinal))
                {
                    shortMatch = t;
                    shortMatchCount++;
                }
            }
            if (shortMatchCount == 1)
                return shortMatch;

            return null;
        }

        internal static string SanitizeClassName(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "Unnamed";
            var pascal = ToPascalCase(input);
            var sanitized = RemoveInvalidChars(pascal, true);
            if (string.IsNullOrEmpty(sanitized)) sanitized = "Unnamed";
            if (CSharpKeywords.Contains(sanitized)) sanitized = "_" + sanitized;
            return sanitized;
        }

        internal static string SanitizeEnumTypeName(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "EUnnamed";

            var words = SplitWords(input);
            var sb = new StringBuilder();
            foreach (var word in words)
            {
                if (word.Length == 0) continue;
                sb.Append(char.ToUpperInvariant(word[0]));
                if (word.Length > 1) sb.Append(word.Substring(1));
            }

            var result = sb.ToString();
            if (string.IsNullOrEmpty(result)) return "EUnnamed";
            if (char.IsDigit(result[0])) result = "_" + result;
            if (CSharpKeywords.Contains(result)) result = "_" + result;
            return result;
        }

        internal static string SanitizeFieldName(string input)
        {
            var camel = ToCamelCase(input);
            camel = RemoveInvalidChars(camel, true);
            if (string.IsNullOrEmpty(camel)) camel = "field";
            if (CSharpKeywords.Contains(camel)) camel = "_" + camel;
            return camel;
        }

        internal static List<string> MakeUnique(IEnumerable<string> names)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<string>();
            foreach (var n in names)
            {
                var name = n;
                int suffix = 1;
                while (!seen.Add(name)) name = $"{n}_{suffix++}";
                result.Add(name);
            }
            return result;
        }

        internal static string ComputeSchemaHash(IReadOnlyList<SpreadsheetConfig.ColumnSetting> columns)
        {
            if (columns == null || columns.Count == 0)
                return string.Empty;

            var parts = new List<string>(columns.Count);
            foreach (var c in columns)
            {
                var enumPart = c.type == EColumnType.Enum
                    ? $":{c.enumMode}:{c.generatedEnumName}:{c.existingEnumTypeName}:{string.Join(",", c.enumValues ?? new List<string>())}"
                    : string.Empty;
                parts.Add($"{c.columnName}={c.type}{enumPart}");
            }

            var joined = string.Join("|", parts);
            var bytes = Encoding.UTF8.GetBytes(joined);
            using (var sha = new System.Security.Cryptography.SHA1Managed())
            {
                var hash = sha.ComputeHash(bytes);
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        private static string NormalizeForComparison(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            var sb = new StringBuilder(input.Length);
            foreach (var c in input)
            {
                if (char.IsLetterOrDigit(c))
                    sb.Append(c);
            }
            return sb.ToString();
        }

        private static string ToPascalCase(string input)
        {
            if (string.IsNullOrEmpty(input)) return "Unnamed";
            var parts = SplitWords(input);
            var sb = new StringBuilder();
            foreach (var p in parts)
            {
                if (p.Length == 0) continue;
                sb.Append(char.ToUpperInvariant(p[0]));
                if (p.Length > 1) sb.Append(p.Substring(1).ToLowerInvariant());
            }
            return sb.Length == 0 ? "Unnamed" : sb.ToString();
        }

        private static string ToCamelCase(string input)
        {
            var pascal = ToPascalCase(input);
            if (string.IsNullOrEmpty(pascal)) return "unnamed";
            return char.ToLowerInvariant(pascal[0]) + pascal.Substring(1);
        }

        private static string RemoveInvalidChars(string input, bool firstCharMustBeLetter)
        {
            var sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                var c = input[i];
                if (i == 0 && firstCharMustBeLetter)
                {
                    if (char.IsLetter(c) || c == '_') sb.Append(c);
                    else sb.Append('_');
                }
                else
                {
                    if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
                    else sb.Append('_');
                }
            }
            return sb.ToString();
        }

        private static IEnumerable<string> SplitWords(string input)
        {
            var sb = new StringBuilder();
            foreach (var c in input) sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
            return sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}