namespace HSB.Components.Controller;

/// <summary>
/// Marks a class whose methods marked <c>[Get]</c>, <c>[Post]</c>, … or <c>[Ws]</c> are routes under <paramref name="path"/>.
/// A new instance, made with its public parameterless constructor, serves each request and is disposed afterwards if it is
/// disposable; its <see cref="Request"/> and <see cref="Response"/> fields are filled in.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public class Controller(string path, bool enabled = true) : Attribute
{
    public string Path { get; } = path;

    /// <summary>A disabled controller is never served.</summary>
    public bool Enabled { get; set; } = enabled;

    /// <summary>Set to false for a controller served only where <see cref="Configuration.AddController{T}"/> asks for it.</summary>
    public bool AutoDiscover { get; set; } = true;
}
