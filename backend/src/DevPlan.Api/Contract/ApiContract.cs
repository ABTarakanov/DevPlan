using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.OpenApi;

namespace DevPlan.Api.Contract;

/// <summary>
/// Контракт API — один источник для бэка и фронта: контроллеры, настройки JSON и документ OpenAPI,
/// из которого генерируется клиент фронта.
/// </summary>
internal static class ApiContract
{
    public const string DocumentName = "v1";

    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = null;
        options.Converters.Add(new DecimalStringJsonConverter());
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    }

    public static IServiceCollection AddApiContract(this IServiceCollection services)
    {
        services
            .AddControllers(options => options.ModelMetadataDetailsProviders.Add(new RussianValidationMetadataProvider()))
            .AddJsonOptions(options => Configure(options.JsonSerializerOptions))
            .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = ValidationProblems.Respond);

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc(DocumentName, new OpenApiInfo { Title = "DevPlan API", Version = DocumentName });
            options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "DevPlan.Api.xml"), includeControllerXmlComments: true);
            options.MapType<decimal>(DecimalSchema);
            options.SupportNonNullableReferenceTypes();
            options.NonNullableReferenceTypesAsRequired();
            options.UseAllOfToExtendReferenceSchemas();
        });

        return services;
    }

    private static OpenApiSchema DecimalSchema() => new()
    {
        Type = JsonSchemaType.String,
        Format = "decimal",
        Pattern = DecimalStringJsonConverter.Pattern,
    };
}
