using MicroLab.App;

namespace MicroLab.Tests;

public sealed class ReportTemplateServiceTests
{
    [Fact]
    public void Render_SubstitutesKnownFieldsAndKeepsUnknown()
    {
        var values = new Dictionary<string, string>
        {
            ["Организация"] = "ООО «Линза»",
            ["Оператор"] = "Иванов И.И.",
        };

        string rendered = ReportTemplateService.Render(
            "**Организация:** {{Организация}}; оператор {{ Оператор }}; поле {{НетТакогоПоля}}.",
            values);

        Assert.Equal("**Организация:** ООО «Линза»; оператор Иванов И.И.; поле {{НетТакогоПоля}}.", rendered);
    }

    [Fact]
    public void Render_ConditionalBlocks_FollowFilledFields()
    {
        var values = new Dictionary<string, string>
        {
            ["Организация"] = "ООО «Линза»",
            ["Лаборатория"] = "",
        };

        string rendered = ReportTemplateService.Render(
            "{{#if Организация}}Орг.: {{Организация}}\n{{/if}}{{#if Лаборатория}}Лаб.: {{Лаборатория}}\n{{/if}}Конец",
            values);

        Assert.Equal("Орг.: ООО «Линза»\nКонец", rendered);
    }

    [Fact]
    public void DefaultTemplate_RendersLikeStandardReportLayoutConditionally()
    {
        var values = new Dictionary<string, string>
        {
            ["Организация"] = "Организация X",
            ["Лаборатория"] = "",
            ["Контакты"] = "",
            ["Заголовок"] = "sample",
            ["ОписаниеОбразца"] = "образец №1",
            ["Оператор"] = "Петров П.П.",
            ["МодельМикроскопа"] = "",
            ["СсылкаНаИзображение"] = "[sample.png](sample.png)",
            ["ДатаСъёмки"] = "2026-12-30 10:00:00",
            ["ДатаОтчёта"] = "2026-12-30 11:00:00",
            ["Разрешение"] = "1920×1080",
            ["Увеличение"] = "4×",
            ["ФронтальнаяЛинза"] = "—",
            ["Иллюстрация"] = "![Снимок с линиями измерений](sample_wm.png)",
            ["ТаблицаИзмерений"] = "| Фигура | Результат | Дополнительные сведения |\n|---|---|---|\n| Линия | 12 мкм |  |",
            ["Заключение"] = "Дефектов не выявлено.",
        };

        string rendered = ReportTemplateService.Render(ReportTemplateService.DefaultTemplate, values);

        Assert.DoesNotContain("<!--", rendered);
        Assert.DoesNotContain("Шаблон отчёта измерений (Markdown). Поля:", rendered);
        Assert.Contains("**Организация:** Организация X", rendered);
        Assert.DoesNotContain("**Лаборатория:**", rendered);
        Assert.DoesNotContain("**Модель микроскопа:**", rendered);
        Assert.Contains("## Отчёт измерений — sample", rendered);
        Assert.Contains("- **Изображение:** [sample.png](sample.png)", rendered);
        Assert.Contains("![Снимок с линиями измерений](sample_wm.png)", rendered);
        Assert.Contains("| Линия | 12 мкм |", rendered);
        Assert.EndsWith("Дефектов не выявлено.", rendered.TrimEnd());
    }

    [Fact]
    public void Render_StripsHtmlCommentsBeforeSubstitutingFields()
    {
        var values = new Dictionary<string, string>
        {
            ["Организация"] = "ООО «Линза»",
        };

        string rendered = ReportTemplateService.Render(
            "<!-- Подсказка: {{Организация}} и {{#if Организация}}блок{{/if}} -->\n**Организация:** {{Организация}}",
            values);

        Assert.Equal("\n**Организация:** ООО «Линза»", rendered);
    }

    [Fact]
    public void SaveAndLoad_PerUserTemplate_RoundTripsWithSanitizedLogin()
    {
        string directory = Path.Combine(Path.GetTempPath(), "MicroLab.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            ReportTemplateService.SaveTemplate("a/b", "личный шаблон {{Оператор}}", directory);

            string userPath = ReportTemplateService.GetUserTemplatePath("a/b", directory);
            Assert.True(File.Exists(userPath));
            Assert.Contains("a_b", Path.GetFileName(userPath));
            Assert.Equal("личный шаблон {{Оператор}}", ReportTemplateService.LoadTemplate("a/b", directory));
            Assert.Equal("личный шаблон {{Оператор}}", File.ReadAllText(userPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LoadTemplate_FallsBackToGlobalThenDefault()
    {
        string directory = Path.Combine(Path.GetTempPath(), "MicroLab.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Assert.Equal(ReportTemplateService.DefaultTemplate,
                ReportTemplateService.LoadTemplate("someone", directory));

            File.WriteAllText(ReportTemplateService.GetGlobalTemplatePath(directory), "общий шаблон");
            Assert.Equal("общий шаблон", ReportTemplateService.LoadTemplate("someone", directory));

            ReportTemplateService.SaveTemplate("someone", "личный шаблон", directory);
            Assert.Equal("личный шаблон", ReportTemplateService.LoadTemplate("someone", directory));
            Assert.Equal("общий шаблон", ReportTemplateService.LoadTemplate("other-user", directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
