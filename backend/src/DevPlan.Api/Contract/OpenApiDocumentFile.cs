using System.Globalization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;

namespace DevPlan.Api.Contract;

/// <summary>
/// Документ OpenAPI файлом: команда <c>openapi &lt;путь&gt;</c> и тест «закоммиченный документ = документ API»
/// используют один и тот же текст. Без адресов серверов, концы строк — LF.
/// </summary>
internal static class OpenApiDocumentFile
{
    public const string Command = "openapi";

    public static string? OutputPath(string[] args) =>
        args is [Command, var path] ? path : null;

    public static string Render(IServiceProvider services)
    {
        var document = services.GetRequiredService<ISwaggerProvider>().GetSwagger(ApiContract.DocumentName);
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        document.SerializeAsV3(new OpenApiJsonWriter(text));
        return text.ToString().ReplaceLineEndings("\n").TrimEnd('\n') + "\n";
    }

    public static async Task WriteAsync(IServiceProvider services, string path)
    {
        var full = Path.GetFullPath(path);
        await File.WriteAllTextAsync(full, Render(services));
        await Console.Out.WriteLineAsync($"OpenAPI записан: {full}");
    }
}
