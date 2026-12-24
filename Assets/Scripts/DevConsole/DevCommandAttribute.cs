using System;
using System.Collections.Generic;

[AttributeUsage(AttributeTargets.Method)]
public class DevCommandAttribute : Attribute
{
    public string Name { get; }
    public string Help { get; }
    public string Group { get; set; } = "Other";
    public string Alias { get; set; }
    public bool Closes { get; set; }

    public DevCommandAttribute(string name, string help)
    {
        Name = name;
        Help = help;
    }
}

[AttributeUsage(AttributeTargets.Parameter)]
public abstract class DevArgAttribute : Attribute
{
    public virtual bool Strict => true;

    public abstract IEnumerable<string> Values(DevArgContext context);
}

[AttributeUsage(AttributeTargets.Parameter)]
public class CommandLineAttribute : Attribute
{
}

public class DevArgContext
{
    public DevCommandRegistry Registry { get; }
    public IReadOnlyList<string> Previous { get; }

    public DevArgContext(DevCommandRegistry registry, IReadOnlyList<string> previous)
    {
        Registry = registry;
        Previous = previous;
    }
}

public class DevCommandException : Exception
{
    public DevCommandException(string message) : base(message)
    {
    }
}
