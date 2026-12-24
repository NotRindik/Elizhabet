using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

public class DevCommandRegistry : IDisposable
{
    private const BindingFlags Methods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private readonly Dictionary<Type, object> _targets = new();
    private readonly DevConsole _console;

    public List<DevCommand> Commands { get; } = new();

    public DevCommandRegistry(DevConsole console)
    {
        _console = console;
        foreach (var type in typeof(DevCommandRegistry).Assembly.GetTypes())
        foreach (var method in type.GetMethods(Methods))
        {
            if (!method.IsDefined(typeof(DevCommandAttribute), false)) continue;
            Add(type, method);
        }
        Commands.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
    }

    public DevCommand Find(string name)
    {
        string latin = DevMatch.ToLatin(name);
        return Commands.Find(c => Is(c, name)) ?? Commands.Find(c => Is(c, latin));
    }

    public void Dispose()
    {
        foreach (var target in _targets.Values)
            (target as IDisposable)?.Dispose();
        _targets.Clear();
    }

    private static bool Is(DevCommand command, string name) =>
        DevMatch.Same(command.Name, name) || command.Alias != null && DevMatch.Same(command.Alias, name);

    private void Add(Type type, MethodInfo method)
    {
        var attribute = method.GetCustomAttribute<DevCommandAttribute>();
        if (Find(attribute.Name) != null)
        {
            Debug.LogError($"[DevConsole] Command '{attribute.Name}' is declared twice, {type.Name}.{method.Name} is skipped");
            return;
        }
        if (!method.IsStatic && typeof(UnityEngine.Object).IsAssignableFrom(type))
        {
            Debug.LogError($"[DevConsole] '{attribute.Name}' must be static, {type.Name} is a Unity object");
            return;
        }
        Commands.Add(new DevCommand(attribute, method, method.IsStatic ? null : Target(type)));
    }

    private object Target(Type type)
    {
        if (_targets.TryGetValue(type, out var target))
            return target;
        bool wantsConsole = type.GetConstructor(new[] { typeof(DevConsole) }) != null;
        return _targets[type] = wantsConsole ? Activator.CreateInstance(type, new object[] { _console }) : Activator.CreateInstance(type);
    }
}
