using MicroLab.App;

namespace MicroLab.Tests;

public sealed class MethodCatalogTests
{
    private const string SampleMethod = """
        ---
        id: sample
        title: "Тестовая методика"
        ---
        <method-info><summary>Описание</summary></method-info>
        <checklist><step id="s1" title="Шаг 1">Текст шага</step></checklist>
        """;

    private static string CreateRepoLayout()
    {
        string root = Path.Combine(Path.GetTempPath(), "MicroLab.Tests", Guid.NewGuid().ToString("N"));
        string methodsDir = Path.Combine(root, "methods");
        Directory.CreateDirectory(methodsDir);
        File.WriteAllText(Path.Combine(methodsDir, "sample.md"), SampleMethod);
        return root;
    }

    [Fact]
    public void ResolveMethodsFolder_PrefersFolderNextToExe()
    {
        string root = CreateRepoLayout();
        try
        {
            string exeDir = Path.Combine(root, "bin");
            Directory.CreateDirectory(Path.Combine(exeDir, "methods"));

            Assert.Equal(Path.Combine(exeDir, "methods"), MarkdownMethodCatalog.ResolveMethodsFolder(exeDir));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ResolveMethodsFolder_WalksUpFromBuildOutputToRepoRoot()
    {
        string root = CreateRepoLayout();
        try
        {
            string exeDir = Path.Combine(root, "src", "MicroLab.App", "bin", "Debug", "net10.0-windows");
            Directory.CreateDirectory(exeDir);

            Assert.Equal(Path.Combine(root, "methods"), MarkdownMethodCatalog.ResolveMethodsFolder(exeDir));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LoadFromBaseDirectory_ParsesMethodsFromRepoRootLayout()
    {
        string root = CreateRepoLayout();
        try
        {
            string exeDir = Path.Combine(root, "src", "MicroLab.App", "bin", "Debug", "net10.0-windows");
            Directory.CreateDirectory(exeDir);

            var methods = MarkdownMethodCatalog.LoadFromBaseDirectory(exeDir);

            var method = Assert.Single(methods);
            Assert.Equal("sample", method.Id);
            Assert.Equal("Тестовая методика", method.Name);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Load_ParsesMethodFileWithStrayBackslashBeforeFrontMatter()
    {
        string root = CreateRepoLayout();
        try
        {
            string methodsDir = Path.Combine(root, "methods");
            File.WriteAllText(Path.Combine(methodsDir, "broken.md"), "\\---\n" + SampleMethod["---".Length..]);

            var methods = MarkdownMethodCatalog.Load(methodsDir);

            Assert.Contains(methods, method => method.Id == "sample");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Load_ReportsSkippedInvalidFiles()
    {
        string root = CreateRepoLayout();
        try
        {
            string methodsDir = Path.Combine(root, "methods");
            File.WriteAllText(Path.Combine(methodsDir, "invalid.md"), "нет фронтальной части");
            var skipped = new List<string>();

            var methods = MarkdownMethodCatalog.Load(methodsDir, skipped.Add);

            Assert.Single(methods);
            string message = Assert.Single(skipped);
            Assert.Contains("invalid.md", message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ResolveMethodsFolder_FallsBackToExeFolderItself()
    {
        string root = Path.Combine(Path.GetTempPath(), "MicroLab.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "EDF.md"), SampleMethod);

            Assert.Equal(root, MarkdownMethodCatalog.ResolveMethodsFolder(root));
            Assert.Single(MarkdownMethodCatalog.LoadFromBaseDirectory(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LoadFromBaseDirectory_WithoutMethodsFolder_ReturnsEmpty()
    {
        string root = Path.Combine(Path.GetTempPath(), "MicroLab.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Assert.Empty(MarkdownMethodCatalog.LoadFromBaseDirectory(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
