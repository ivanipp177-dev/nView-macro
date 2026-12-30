using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MicroLab.Methods.Abstractions;

namespace MicroLab.App;

/// <summary>Loads editable method definitions from the application's methods folder.</summary>
internal static class MarkdownMethodCatalog
{
    /// <summary>
    /// Ищет папку методик: сначала рядом с exe, затем вверх по дереву каталогов
    /// (запуск из сборки репозитория, где methods/ лежит в корне репозитория).
    /// </summary>
    public static string? ResolveMethodsFolder(string baseDirectory)
    {
        var dir = new DirectoryInfo(baseDirectory);
        for (int level = 0; level < 7 && dir is not null; level++)
        {
            string candidate = Path.Combine(dir.FullName, "methods");
            if (Directory.Exists(candidate)) return candidate;
            // Запасной вариант: файлы методик лежат прямо в папке с exe.
            if (level == 0 && dir.Exists && Directory.EnumerateFiles(dir.FullName, "*.md").Any()) return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    public static IReadOnlyList<IMicroscopeMethod> LoadFromBaseDirectory(string baseDirectory,
        Action<string>? onSkipped = null) =>
        ResolveMethodsFolder(baseDirectory) is { } folder ? Load(folder, onSkipped) : [];

    public static IReadOnlyList<IMicroscopeMethod> Load(string folder, Action<string>? onSkipped = null)
    {
        if (!Directory.Exists(folder)) return [];
        var methods = new List<IMicroscopeMethod>();
        foreach (string path in Directory.EnumerateFiles(folder, "*.md").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            try { methods.Add(Parse(Normalize(File.ReadAllText(path)))); }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or System.Xml.XmlException)
            {
                // Invalid method files are skipped; valid methods remain available.
                onSkipped?.Invoke($"Методика пропущена ({Path.GetFileName(path)}): {ex.Message}");
            }
        }
        return methods;
    }

    /// <summary>Срезает BOM/пустые строки в начале файла и случайный обратный слэш перед разделителем фронта.</summary>
    private static string Normalize(string text)
    {
        string normalized = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return normalized.StartsWith("\\---", StringComparison.Ordinal) ? normalized[1..] : normalized;
    }

    private static IMicroscopeMethod Parse(string markdown)
    {
        string id = FrontMatter(markdown, "id") ?? throw new InvalidDataException("Missing method id.");
        string name = FrontMatter(markdown, "title") ?? throw new InvalidDataException("Missing method title.");
        XElement info = ReadElement(markdown, "method-info");
        XElement checklist = ReadElement(markdown, "checklist");
        string summary = info.Element("summary")?.Value.Trim() ?? "";
        var steps = new List<MethodStepDefinition>();
        foreach (XElement step in checklist.Elements("step"))
        {
            string stepId = (string?)step.Attribute("id") ?? throw new InvalidDataException("Step id missing.");
            string title = (string?)step.Attribute("title") ?? stepId;
            string shortText = string.Join(" ", step.Nodes().OfType<XText>().Select(t => t.Value.Trim()).Where(t => t.Length > 0));
            string details = Section(markdown, stepId);
            IReadOnlyList<string> instructions = ToInstructions(details);
            IReadOnlyList<MethodActionDefinition> actions = step.Elements("action")
                .Select(action => new MethodActionDefinition(
                    (string?)action.Attribute("command") ?? "",
                    (string?)action.Attribute("label") ?? "Выполнить",
                    (string?)action.Attribute("focus")))
                .Where(action => action.CommandId.Length > 0)
                .ToArray();
            IReadOnlyList<MethodOptionDefinition> options = step.Elements("option")
                .Select(option => new MethodOptionDefinition(
                    (string?)option.Attribute("id") ?? "",
                    (string?)option.Attribute("label") ?? ""))
                .Where(option => option.Id.Length > 0 && option.Label.Length > 0)
                .ToArray();
            steps.Add(new MethodStepDefinition(stepId, title, shortText, instructions, Actions: actions, Options: options));
        }
        if (steps.Count == 0) throw new InvalidDataException("Method has no checklist steps.");
        return new ParsedMethod(id, name, summary, steps);
    }

    private static XElement ReadElement(string text, string tag)
    {
        Match match = Regex.Match(text, $"<{tag}\\b[^>]*>(.*?)</{tag}>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (!match.Success) throw new InvalidDataException($"Missing <{tag}> block.");
        return XElement.Parse(match.Value, LoadOptions.PreserveWhitespace);
    }

    private static string? FrontMatter(string text, string key)
    {
        Match fm = Regex.Match(text, @"\A---\s*\r?\n(.*?)\r?\n---", RegexOptions.Singleline);
        if (!fm.Success) return null;
        Match value = Regex.Match(fm.Groups[1].Value, $@"(?m)^\s*{Regex.Escape(key)}:\s*(.+?)\s*$");
        return value.Success ? value.Groups[1].Value.Trim().Trim('"', '\'') : null;
    }

    private static string Section(string markdown, string id)
    {
        Match match = Regex.Match(markdown,
            $@"(?ms)^##\s+[^\r\n]*\{{#{Regex.Escape(id)}\}}\s*\r?\n(.*?)(?=^##\s+|<method-admin-notes\b|\z)");
        return match.Success ? match.Groups[1].Value.Trim() : "";
    }

    private static IReadOnlyList<string> ToInstructions(string section)
    {
        if (string.IsNullOrWhiteSpace(section)) return [];
        return Regex.Split(section, @"\r?\n\s*\r?\n")
            .Select(block => Regex.Replace(block.Trim(), @"(?m)^\s*(?:\d+\.|[-*])\s*", "").Trim())
            .Select(block => Regex.Replace(block, @"\*\*(.*?)\*\*", "$1"))
            .Where(block => block.Length > 0 && !block.StartsWith(">", StringComparison.Ordinal))
            .ToArray();
    }

    private sealed record ParsedMethod(string Id, string Name, string Summary, IReadOnlyList<MethodStepDefinition> Steps)
        : IMicroscopeMethod
    {
        public override string ToString() => Name;
    }
}
