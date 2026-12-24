using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

public class DevCommand
{
    private readonly MethodInfo _method;
    private readonly object _target;

    public string Name { get; }
    public string Help { get; }
    public string Group { get; }
    public string Alias { get; }
    public bool Closes { get; }
    public IReadOnlyList<DevParameter> Parameters { get; }

    public DevCommand(DevCommandAttribute attribute, MethodInfo method, object target)
    {
        _method = method;
        _target = target;
        Name = attribute.Name;
        Help = attribute.Help;
        Group = attribute.Group;
        Alias = attribute.Alias;
        Closes = attribute.Closes;
        Parameters = method.GetParameters().Select(p => new DevParameter(p)).ToList();
    }

    public string Usage => string.Join(" ", Parameters.Select(p => p.Usage).Prepend(Name));

    public string Invoke(object[] values)
    {
        try
        {
            return _method.Invoke(_target, values) as string;
        }
        catch (TargetInvocationException e)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException ?? e).Throw();
            throw;
        }
    }
}

public class DevParameter
{
    private static readonly string[] BoolValues = { "on", "off" };

    private readonly DevArgAttribute _source;
    private readonly Type _type;

    public string Name { get; }
    public bool Optional { get; }
    public object Default { get; }
    public bool IsCommandLine { get; }

    public DevParameter(ParameterInfo info)
    {
        Name = info.Name;
        Optional = info.IsOptional;
        Default = info.IsOptional ? info.DefaultValue : null;
        IsCommandLine = info.IsDefined(typeof(CommandLineAttribute));
        _source = info.GetCustomAttribute<DevArgAttribute>();
        _type = Nullable.GetUnderlyingType(info.ParameterType) ?? info.ParameterType;
    }

    public string Usage => Optional ? $"[{Name}{DefaultText}]" : $"<{Name}>";

    private string DefaultText => Default == null || Equals(Default, "")
        ? "" : "=" + (Default is bool on ? BoolValues[on ? 0 : 1] : Convert.ToString(Default, CultureInfo.InvariantCulture));

    public IEnumerable<string> Values(DevArgContext context)
    {
        if (_source != null) return _source.Values(context);
        if (_type == typeof(bool)) return BoolValues;
        return _type.IsEnum ? Enum.GetNames(_type) : Array.Empty<string>();
    }

    public bool TryParse(string text, DevArgContext context, out object value, out string resolved, out string error)
    {
        value = null;
        resolved = text;
        error = null;

        if (_type == typeof(bool))
            return ParseBool(text, out value, out resolved) || Fail($"{Name}: on or off, not '{text}'", out error);

        if (_source != null || _type.IsEnum)
        {
            var values = Values(context).ToList();
            bool strict = _source == null || _source.Strict;
            string found = DevMatch.Exact(values, text) ?? (strict ? DevMatch.Unique(values, text) : null);
            if (found == null && strict)
            {
                int similar = values.Count(v => DevMatch.Score(v, text, out _) >= 0);
                return Fail(similar > 1 ? $"{Name}: '{text}' fits {similar} values" : $"{Name}: no '{text}'", out error);
            }
            resolved = found ?? text;
        }

        if (_type.IsEnum)
        {
            value = Enum.Parse(_type, resolved);
            return true;
        }
        if (_type == typeof(string))
        {
            value = resolved;
            return true;
        }
        if (_type == typeof(int))
        {
            bool ok = int.TryParse(resolved, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number);
            value = number;
            return ok || Fail($"{Name}: a whole number, not '{text}'", out error);
        }
        if (_type == typeof(float))
        {
            bool ok = float.TryParse(resolved.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float number);
            value = number;
            return ok || Fail($"{Name}: a number, not '{text}'", out error);
        }
        return Fail($"{Name}: type {_type.Name} is not supported", out error);
    }

    private static bool ParseBool(string text, out object value, out string resolved)
    {
        string word = DevMatch.ToLatin(text).ToLowerInvariant();
        bool on = word is "on" or "true" or "1" or "yes";
        bool off = word is "off" or "false" or "0" or "no";
        value = on;
        resolved = on ? BoolValues[0] : BoolValues[1];
        return on || off;
    }

    private static bool Fail(string message, out string error)
    {
        error = message;
        return false;
    }
}
