using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace DevPlan.Api.Contract;

/// <summary>
/// Ответ 400 при ошибке разбора или проверки тела запроса — по-русски и без внутренностей:
/// <c>title</c> «Проверьте введённые данные.», <c>errors</c> — по полям запроса.
/// </summary>
internal static partial class ValidationProblems
{
    public const string Title = "Проверьте введённые данные.";

    public const string RequiredMessage = "Обязательное поле.";

    public const string InvalidValueMessage = "Недопустимое значение.";

    public const string UnreadableBodyMessage = "Тело запроса не прочитано: ожидается JSON по описанию API.";

    public static IActionResult Respond(ActionContext context)
    {
        var problem = new ValidationProblemDetails(Errors(context.ModelState, BodyParameters(context)))
        {
            Title = Title,
            Status = StatusCodes.Status400BadRequest,
        };
        return new BadRequestObjectResult(problem)
        {
            ContentTypes = { "application/problem+json" },
        };
    }

    public static Dictionary<string, string[]> Errors(ModelStateDictionary modelState, IReadOnlySet<string> bodyParameters)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (key, entry) in modelState)
        {
            foreach (var error in entry.Errors)
            {
                foreach (var (field, message) in Translate(key, error.ErrorMessage, bodyParameters))
                {
                    if (!errors.TryGetValue(field, out var list))
                    {
                        errors[field] = list = [];
                    }

                    if (!list.Contains(message, StringComparer.Ordinal))
                    {
                        list.Add(message);
                    }
                }
            }
        }

        if (errors.Count > 1 && errors.TryGetValue("", out var whole) && whole is [UnreadableBodyMessage])
        {
            errors.Remove("");
        }

        return errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal);
    }

    private static IEnumerable<(string Field, string Message)> Translate(
        string key, string message, IReadOnlySet<string> bodyParameters)
    {
        var field = FieldName(key);

        var missing = MissingRequired().Match(message);
        if (missing.Success)
        {
            foreach (Match property in QuotedName().Matches(missing.Groups["names"].Value))
            {
                yield return (Join(field, property.Groups["name"].Value), RequiredMessage);
            }

            yield break;
        }

        if (bodyParameters.Contains(key))
        {
            yield return ("", UnreadableBodyMessage);
        }
        else if (IsRussian(message))
        {
            yield return (field, message);
        }
        else if (field.Length == 0)
        {
            yield return ("", UnreadableBodyMessage);
        }
        else
        {
            yield return (field, InvalidValueMessage);
        }
    }

    private static string FieldName(string key)
    {
        if (key == "$")
        {
            return "";
        }

        return key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
    }

    private static HashSet<string> BodyParameters(ActionContext context) =>
        context.ActionDescriptor.Parameters
            .Where(p => p.BindingInfo?.BindingSource == BindingSource.Body)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

    private static string Join(string prefix, string name) => prefix.Length == 0 ? name : $"{prefix}.{name}";

    private static bool IsRussian(string message) => message.Any(c => c is >= 'А' and <= 'я' or 'ё' or 'Ё');

    [GeneratedRegex(@"missing required properties(?: including)?:\s*(?<names>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex MissingRequired();

    [GeneratedRegex(@"'(?<name>[^']+)'", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedName();
}

/// <summary>Русские тексты проверок DataAnnotations, если у атрибута нет своего.</summary>
internal sealed class RussianValidationMetadataProvider : IValidationMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        foreach (var attribute in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
        {
            if (attribute.ErrorMessage is not null || attribute.ErrorMessageResourceName is not null)
            {
                continue;
            }

            attribute.ErrorMessage = attribute switch
            {
                RequiredAttribute => ValidationProblems.RequiredMessage,
                MaxLengthAttribute => "Не длиннее {1} символов.",
                StringLengthAttribute => "Не длиннее {1} символов.",
                RangeAttribute => "Значение — от {1} до {2}.",
                RegularExpressionAttribute => ValidationProblems.InvalidValueMessage,
                _ => ValidationProblems.InvalidValueMessage,
            };
        }
    }
}
