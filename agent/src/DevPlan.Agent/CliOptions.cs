namespace DevPlan.Agent;

/// <summary>Разбор аргументов: --ключ значение и флаги без значения.</summary>
public sealed class CliOptions
{
    private readonly Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase);

    public static CliOptions Parse(IReadOnlyList<string> args, int startIndex = 0)
    {
        var result = new CliOptions();
        for (var i = startIndex; i < args.Count; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                throw new AgentException($"Неизвестный аргумент: {arg}");
            }

            var name = arg[2..];
            if (name.Length == 0)
            {
                throw new AgentException("Пустой аргумент.");
            }

            if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                result.values[name] = args[++i];
            }
            else
            {
                result.values[name] = null;
            }
        }

        return result;
    }

    public string? Get(string name) => values.TryGetValue(name, out var value) ? value : null;

    public bool Has(string name) => values.ContainsKey(name);

    public string Required(string name) =>
        Get(name) is { Length: > 0 } value ? value : throw new AgentException($"Укажите --{name}.");

    public string DefaultConfigPath => Get("config") ?? "devplan.yaml";
}
