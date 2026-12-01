using System.Text;
using DevPlan.Api.Users;

namespace DevPlan.IntegrationTests.Infrastructure;

/// <summary>Консоль для тестов команд: заранее заданные строки ввода и накопленный вывод.</summary>
public sealed class FakeConsoleIo(params string[] input) : IConsoleIo
{
    private readonly Queue<string> lines = new(input);

    public StringBuilder Output { get; } = new();

    public StringBuilder Errors { get; } = new();

    public string? ReadLine() => lines.Count > 0 ? lines.Dequeue() : null;

    public string? ReadSecret() => ReadLine();

    public void Write(string text) => Output.Append(text);

    public void WriteLine(string text) => Output.AppendLine(text);

    public void Error(string text) => Errors.AppendLine(text);
}
