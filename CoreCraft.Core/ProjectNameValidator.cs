using System.Text.RegularExpressions;

namespace CoreCraft.Core;

public static partial class ProjectNameValidator
{
    private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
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

    public static void Validate(string? projectName, string paramName = "projectName")
    {
        if (!TryValidate(projectName, out var errorMessage))
        {
            throw new ArgumentException(errorMessage, paramName);
        }
    }

    public static bool TryValidate(string? projectName, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(projectName))
        {
            errorMessage = "Project name is required.";
            return false;
        }

        if (!ValidProjectNameRegex().IsMatch(projectName))
        {
            errorMessage =
                "Project name must start with an ASCII letter and contain only ASCII letters, digits, or underscores.";
            return false;
        }

        if (WindowsReservedNames.Contains(projectName))
        {
            errorMessage = $"Project name '{projectName}' is a reserved Windows device name.";
            return false;
        }

        if (CSharpKeywords.Contains(projectName))
        {
            errorMessage = $"Project name '{projectName}' cannot be a C# keyword.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    [GeneratedRegex(@"^[a-zA-Z][a-zA-Z0-9_]*$")]
    private static partial Regex ValidProjectNameRegex();
}
