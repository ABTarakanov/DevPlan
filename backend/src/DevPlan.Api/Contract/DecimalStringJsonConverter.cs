using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DevPlan.Api.Contract;

/// <summary>
/// <c>decimal</c> в JSON — строкой (<c>"1234.50"</c>), чтобы деньги не проходили через <c>number</c>.
/// Пока в API нет денежных полей; конвертер заложен под план / факт и стоимость токенов.
/// </summary>
internal sealed partial class DecimalStringJsonConverter : JsonConverter<decimal>
{
    public const string Pattern = @"^-?\d+(\.\d+)?$";

    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Десятичное значение передаётся строкой, например \"1234.50\".");
        }

        var text = reader.GetString();
        if (text is null || !DecimalText().IsMatch(text)
            || !decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            throw new JsonException("Десятичное значение должно иметь вид \"1234.50\": цифры и точка, без пробелов и разделителей тысяч.");
        }

        return value;
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex DecimalText();
}
