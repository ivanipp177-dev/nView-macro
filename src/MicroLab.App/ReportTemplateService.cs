using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace MicroLab.App;

/// <summary>
/// Пользовательские Markdown-шаблоны отчёта измерений.
/// Эффективный шаблон: личный файл учётной записи → общий файл → встроенный стандартный.
/// Поля подставляются как {{Поле}}; блоки {{#if Поле}}...{{/if}} выводятся только при заполненном поле
/// (блоки не вкладываются друг в друга).
/// </summary>
public static class ReportTemplateService
{
    public const string GlobalTemplateFileName = "report-template.md";

    private static readonly Regex ConditionalBlockRegex = new(
        @"\{\{#if\s+([^\s{}]+)\s*\}\}(.*?)\{\{/if\}\}",
        RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex PlaceholderRegex = new(
        @"\{\{\s*([^\s{}][^{}]*?)\s*\}\}",
        RegexOptions.Compiled);

    /// <summary>Папка шаблонов (%LocalAppData%\SNL-macro).</summary>
    public static string TemplatesDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SNL-macro");

    public static string GetGlobalTemplatePath(string? directory = null) =>
        Path.Combine(directory ?? TemplatesDirectory, GlobalTemplateFileName);

    public static string GetUserTemplatePath(string? login, string? directory = null) =>
        Path.Combine(directory ?? TemplatesDirectory, $"report-template-{SanitizeLogin(login)}.md");

    /// <summary>Загружает эффективный шаблон: личный пользователя, иначе общий, иначе стандартный встроенный.</summary>
    public static string LoadTemplate(string? login, string? directory = null)
    {
        string baseDirectory = directory ?? TemplatesDirectory;
        string userPath = GetUserTemplatePath(login, baseDirectory);
        if (File.Exists(userPath)) return File.ReadAllText(userPath);
        string globalPath = GetGlobalTemplatePath(baseDirectory);
        if (File.Exists(globalPath)) return File.ReadAllText(globalPath);
        return DefaultTemplate;
    }

    /// <summary>Сохраняет шаблон в личный файл пользователя (создаёт папку, атомарная замена).</summary>
    public static void SaveTemplate(string? login, string template, string? directory = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        string path = GetUserTemplatePath(login, directory);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporaryPath = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporaryPath, template);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    /// <summary>
    /// Подставляет значения полей {{Поле}} и обрабатывает блоки {{#if Поле}}...{{/if}}.
    /// Неизвестные поля остаются как есть, чтобы пропущенную правку было видно в результате.
    /// </summary>
    public static string Render(string template, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(values);

        // Служебные HTML-комментарии шаблона (подсказки в редакторе) в отчёт не попадают;
        // вырезаем их до блоков и полей, чтобы внутри комментариев ничего не подставлялось.
        string result = MarkdownText.StripHtmlComments(template);
        result = ConditionalBlockRegex.Replace(result, match =>
            values.TryGetValue(match.Groups[1].Value, out string? value) && !string.IsNullOrWhiteSpace(value)
                ? match.Groups[2].Value
                : string.Empty);
        result = PlaceholderRegex.Replace(result, match =>
            values.TryGetValue(match.Groups[1].Value.Trim(), out string? value)
                ? value ?? string.Empty
                : match.Value);
        return result;
    }

    private static string SanitizeLogin(string? login)
    {
        string trimmed = string.IsNullOrWhiteSpace(login) ? "user" : login.Trim();
        char[] invalid = Path.GetInvalidFileNameChars();
        var builder = new System.Text.StringBuilder(trimmed.Length);
        foreach (char c in trimmed)
            builder.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        string sanitized = builder.ToString().Trim('.');
        return sanitized.Length == 0 ? "user" : sanitized;
    }

    /// <summary>Стандартный шаблон: воспроизводит прежнюю жёсткую компоновку отчёта.</summary>
    public const string DefaultTemplate = """
<!-- Шаблон отчёта измерений (Markdown). Поля: {{Организация}}, {{Лаборатория}}, {{Контакты}},
{{Заголовок}}, {{ОписаниеОбразца}}, {{Оператор}}, {{МодельМикроскопа}}, {{Изображение}},
{{СсылкаНаИзображение}}, {{ДатаСъёмки}}, {{ДатаОтчёта}}, {{Разрешение}}, {{Ширина}}, {{Высота}},
{{Увеличение}}, {{ФронтальнаяЛинза}}, {{Камера}}, {{СнимокПуть}}, {{Иллюстрация}},
{{ИллюстрацияИмя}}, {{ТаблицаИзмерений}}, {{Заключение}}.
Блок {{#if Поле}}...{{/if}} выводится, только если поле заполнено; блоки не вкладываются.
HTML-комментарии <!-- ... --> в готовый отчёт не попадают. -->
{{#if Организация}}**Организация:** {{Организация}}
{{/if}}{{#if Лаборатория}}**Лаборатория:** {{Лаборатория}}
{{/if}}{{#if Контакты}}**Контакты:** {{Контакты}}
{{/if}}
## Отчёт измерений — {{Заголовок}}

**Описание образца:** {{ОписаниеОбразца}}

**Оператор:** {{Оператор}}

{{#if МодельМикроскопа}}**Модель микроскопа:** {{МодельМикроскопа}}

{{/if}}- **Изображение:** {{СсылкаНаИзображение}}
**Дата съёмки:** {{ДатаСъёмки}} | **Дата отчёта:** {{ДатаОтчёта}}
**Разрешение:** {{Разрешение}} px | **Увеличение:** {{Увеличение}} | **Фронтальная линза:** {{ФронтальнаяЛинза}}

{{Иллюстрация}}

{{ТаблицаИзмерений}}

### Заключение

{{Заключение}}
""";
}

/// <summary>Утилиты предобработки Markdown перед показом и экспортом.</summary>
internal static class MarkdownText
{
    private static readonly Regex HtmlCommentRegex = new(
        "<!--.*?-->",
        RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>Вырезает HTML-комментарии &lt;!-- ... --&gt; (служебный текст шаблонов и источников).</summary>
    public static string StripHtmlComments(string markdown) =>
        string.IsNullOrEmpty(markdown) ? markdown : HtmlCommentRegex.Replace(markdown, string.Empty);
}
