using System.Linq;
using System.Text;
using UnityEngine.InputSystem;

public class ConsoleCommands
{
    private readonly DevConsole _console;

    public ConsoleCommands(DevConsole console) => _console = console;

    [DevCommand("help", "List the commands or explain one", Group = "Console")]
    private string Help([Commands] string command = "")
    {
        if (command != "")
        {
            var found = _console.Registry.Find(command);
            return $"{found.Usage}\n{found.Help}" + (found.Alias != null ? $"\nAlso: {found.Alias}" : "");
        }

        var text = new StringBuilder();
        foreach (var group in _console.Registry.Commands.GroupBy(c => c.Group).OrderBy(g => g.Key))
        {
            text.AppendLine(group.Key);
            foreach (var item in group)
                text.AppendLine($"    {item.Usage}  -  {item.Help}");
        }
        return text.ToString().TrimEnd();
    }

    [DevCommand("clear", "Clear the output", Group = "Console")]
    private void Clear() => _console.ClearOutput();

    [DevCommand("bind", "Run a command by a key while the console is closed", Group = "Console")]
    private string Bind(Key key, [CommandLine] string command)
    {
        _console.Binds.Set(key, command);
        return $"{key}: {command}";
    }

    [DevCommand("unbind", "Remove a command from a key", Group = "Console")]
    private string Unbind(Key key) => _console.Binds.Remove(key) ? $"{key} is free" : $"Nothing is bound to {key}";

    [DevCommand("binds", "List the bound keys", Group = "Console")]
    private string Binds()
    {
        var binds = _console.Binds.binds;
        return binds.Count == 0 ? "No binds" : string.Join("\n", binds.Select(b => $"{b.key}: {b.line}"));
    }
}
