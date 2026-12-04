namespace HSB.Components.Attributes;

/// <summary>
/// Takes a handler parameter from a route or query value, or from a property of a JSON body. Numbers, booleans, enums,
/// <see cref="Guid"/>, dates and times (and their nullable forms) can be read; body properties may be of any type JSON can
/// fill. A value that does not fit is answered with <c>400</c>. A missing value gives the parameter its C# default.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false)]
public class NamedParameter(string name, bool required = false, bool body = false) : Attribute
{
    public string Name { get; } = name;

    /// <summary>A request without this value is answered with <c>400</c> before the handler runs.</summary>
    public bool Required { get; set; } = required;

    /// <summary>The value is a property of the JSON object sent as body, instead of a route or query value.</summary>
    public bool Body { get; set; } = body;
}
