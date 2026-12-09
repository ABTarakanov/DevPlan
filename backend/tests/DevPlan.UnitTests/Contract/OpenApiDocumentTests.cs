using DevPlan.Api.Contract;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace DevPlan.UnitTests.Contract;

/// <summary>
/// Закоммиченный <c>frontend/openapi.json</c> — часть контракта: из него генерируется клиент фронта.
/// Тест ловит расхождение при <c>dotnet test</c>, не дожидаясь фронтовой проверки.
/// </summary>
public sealed class OpenApiDocumentTests
{
    [Fact]
    public void Committed_document_matches_the_api()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IWebHostEnvironment>(new TestWebHostEnvironment());
        services.AddApiContract();

        // В приложении части MVC — сборка самого API; в тесте её нужно подключить явно.
        services.AddControllers().AddApplicationPart(typeof(ApiContract).Assembly);
        using var provider = services.BuildServiceProvider();

        var actual = OpenApiDocumentFile.Render(provider);
        var expected = File.ReadAllText(CommittedDocument()).ReplaceLineEndings("\n");

        Assert.True(
            actual == expected,
            $"frontend/openapi.json разошёлся с API: выполните `npm run api:generate` и закоммитьте результат."
                + Environment.NewLine
                + FirstDifference(expected, actual));
    }

    private static string CommittedDocument()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "frontend", "openapi.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(
            "Не найден frontend/openapi.json: тест должен запускаться из дерева репозитория.");
    }

    private static string FirstDifference(string expected, string actual)
    {
        var expectedLines = expected.Split('\n');
        var actualLines = actual.Split('\n');

        for (var index = 0; index < Math.Min(expectedLines.Length, actualLines.Length); index++)
        {
            if (expectedLines[index] != actualLines[index])
            {
                return $"Первая разница — строка {index + 1}:"
                    + Environment.NewLine
                    + $"  в файле: {expectedLines[index].Trim()}"
                    + Environment.NewLine
                    + $"  в API:   {actualLines[index].Trim()}";
            }
        }

        return $"Строк в файле: {expectedLines.Length}, в API: {actualLines.Length}.";
    }

    /// <summary>SwaggerGen требует окружение веб-хоста; документу достаточно пути к сборке.</summary>
    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "DevPlan.UnitTests";

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        public string WebRootPath { get; set; } = AppContext.BaseDirectory;

        public string EnvironmentName { get; set; } = "Testing";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
