// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HSB.Routing;
using HSB.Components.WebSockets;

namespace HSB.Routing;

/// <summary>Why the values of a request do not fit the parameters of its handler.</summary>
internal sealed class BindingException(string message) : Exception(message);

/// <summary>
/// The code behind a route: a controller method or the delegate of a minimal route. It is checked when the route is
/// registered, so a handler HSB cannot call is reported at start-up instead of failing every request.
/// </summary>
internal sealed class RouteAction
{
    private readonly record struct Source(ParameterInfo Parameter, NamedParameterAttribute? Named);

    private readonly Delegate? handler;
    private readonly Source[] sources;

    /// <summary>The controller class, or null for a delegate.</summary>
    public Type? Controller { get; }

    /// <summary>The method that runs; attributes such as <c>[RequireAuth]</c> are read from it.</summary>
    public MethodInfo Method { get; }

    public StreamBodyAttribute? StreamBody { get; }

    private RouteAction(Type? controller, MethodInfo method, Delegate? handler, ParameterInfo[] parameters, bool webSocket, string name)
    {
        Controller = controller;
        Method = method;
        this.handler = handler;
        StreamBody = method.GetCustomAttribute<StreamBodyAttribute>();

        if (method.ContainsGenericParameters)
        {
            throw Invalid(name, "cannot be generic");
        }

        if (method.ReturnType != typeof(void) && method.ReturnType != typeof(ValueTask) &&
            !typeof(Task).IsAssignableFrom(method.ReturnType))
        {
            throw Invalid(name, "must return void, Task or ValueTask: the response is written through Response");
        }

        if (method.ReturnType == typeof(void) && method.IsDefined(typeof(AsyncStateMachineAttribute), false))
        {
            throw Invalid(name, "is 'async void': return Task, so that the server can wait for it and handle its errors");
        }

        sources = parameters.Select(parameter => new Source(parameter, parameter.GetCustomAttribute<NamedParameterAttribute>())).ToArray();
        foreach (var (parameter, named) in sources)
        {
            var type = parameter.ParameterType;
            if (named == null)
            {
                if (type != typeof(Request) && type != typeof(Response) && type != typeof(Configuration) &&
                    !(webSocket && type == typeof(WebSocketConnection)))
                {
                    throw Invalid(name, $"has a parameter '{parameter.Name}' of type {type.Name}: mark it [NamedParameter], or use Request, Response or Configuration");
                }
            }
            else if (webSocket)
            {
                throw Invalid(name, "is a WebSocket endpoint, which does not bind [NamedParameter] values");
            }
            else if (named.Body)
            {
                if (StreamBody != null)
                {
                    throw Invalid(name, "streams its body ([StreamBody]), so it cannot take parameters from it");
                }
            }
            else if (!ValueConverter.IsScalar(type))
            {
                throw Invalid(name, $"has a parameter '{parameter.Name}' of type {type.Name}, which cannot be read from a route or query value");
            }
        }
    }

    private static InvalidOperationException Invalid(string name, string problem) => new($"Invalid route handler {name}: it {problem}.");

    public static RouteAction ForMethod(Type controller, MethodInfo method, bool webSocket = false)
    {
        var name = $"{controller.FullName}.{method.Name}";
        return method.IsStatic
            ? throw Invalid(name, "is static: controller routes are instance methods")
            : new RouteAction(controller, method, null, method.GetParameters(), webSocket, name);
    }

    public static RouteAction ForDelegate(Delegate handler, string path)
    {
        // a delegate closed over the first parameter of a static method does not expose it
        var parameters = handler.Method.GetParameters();
        var visible = handler.GetType().GetMethod("Invoke")!.GetParameters().Length;
        return new RouteAction(null, handler.Method, handler, parameters[(parameters.Length - visible)..], false, $"of '{path}'");
    }

    /// <summary>The arguments for one request. Throws <see cref="BindingException"/> when its values do not fit.</summary>
    public object?[] Bind(Request request, Response response, Configuration configuration, WebSocketConnection? socket = null)
    {
        var arguments = new object?[sources.Length];
        JsonDocument? body = null;
        try
        {
            for (var i = 0; i < sources.Length; i++)
            {
                var (parameter, named) = sources[i];
                if (named == null)
                {
                    var type = parameter.ParameterType;
                    arguments[i] = type == typeof(Request) ? request
                        : type == typeof(Response) ? response
                        : type == typeof(Configuration) ? configuration
                        : socket;
                }
                else if (named.Body)
                {
                    body ??= ParseBody(request);
                    arguments[i] = body.RootElement.TryGetProperty(named.Name, out var element) && element.ValueKind != JsonValueKind.Null
                        ? Convert(named, () => ValueConverter.FromJson(element, parameter.ParameterType))
                        : Missing(parameter, named);
                }
                else
                {
                    // an empty value counts as missing, except for an optional string, which can be empty
                    arguments[i] = request.Parameters.TryGetValue(named.Name, out var text) &&
                                   (text.Length > 0 || parameter.ParameterType == typeof(string) && !named.Required)
                        ? Convert(named, () => ValueConverter.FromText(text, parameter.ParameterType))
                        : Missing(parameter, named);
                }
            }

            return arguments;
        }
        finally
        {
            body?.Dispose();
        }
    }

    private static JsonDocument ParseBody(Request request)
    {
        try
        {
            var document = JsonDocument.Parse(request.Body.Length == 0 ? "{}" : request.Body);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
        }
        catch (JsonException)
        {
            // reported below
        }

        throw new BindingException("The body must be a JSON object");
    }

    private static object? Convert(NamedParameterAttribute named, Func<object?> conversion)
    {
        try
        {
            return conversion();
        }
        catch (FormatException)
        {
            throw new BindingException($"Invalid value for parameter {named.Name}");
        }
    }

    private static object? Missing(ParameterInfo parameter, NamedParameterAttribute named)
    {
        if (named.Required)
        {
            throw new BindingException($"Missing value for parameter {named.Name}");
        }

        var type = parameter.ParameterType;
        if (parameter.HasDefaultValue && parameter.DefaultValue != null)
        {
            // the default of a nullable enum is reported as its underlying number
            var plain = Nullable.GetUnderlyingType(type) ?? type;
            return plain.IsEnum ? Enum.ToObject(plain, parameter.DefaultValue) : parameter.DefaultValue;
        }

        return type.IsValueType && Nullable.GetUnderlyingType(type) == null ? Activator.CreateInstance(type) : null;
    }

    /// <summary>Runs the handler: for a controller, on a new instance that is disposed afterwards.</summary>
    public async ValueTask InvokeAsync(object?[] arguments, Request request, Response response)
    {
        if (handler != null)
        {
            await AwaitAsync(handler.DynamicInvoke(arguments));
            return;
        }

        var instance = CreateController(Controller!, request, response);
        try
        {
            await AwaitAsync(Method.Invoke(instance, BindingFlags.DoNotWrapExceptions, null, arguments, null));
        }
        finally
        {
            switch (instance)
            {
                case IAsyncDisposable asynchronous:
                    await asynchronous.DisposeAsync();
                    break;
                case IDisposable disposable:
                    disposable.Dispose();
                    break;
            }
        }
    }

    private static async ValueTask AwaitAsync(object? result)
    {
        switch (result)
        {
            case Task task:
                await task;
                break;
            case ValueTask valueTask:
                await valueTask;
                break;
        }
    }

    /// <summary>A new controller with the request and the response put into its fields of those types, inherited ones too.</summary>
    private static object CreateController(Type controller, Request request, Response response)
    {
        var instance = Activator.CreateInstance(controller, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DoNotWrapExceptions,
            null, null, null)!;
        for (var type = controller; type != null && type != typeof(object); type = type.BaseType)
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (field.FieldType == typeof(Request))
                {
                    field.SetValue(instance, request);
                }
                else if (field.FieldType == typeof(Response))
                {
                    field.SetValue(instance, response);
                }
            }
        }

        return instance;
    }
}
