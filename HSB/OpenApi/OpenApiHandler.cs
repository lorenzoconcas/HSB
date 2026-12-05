// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using HSB.Constants;
using HSB.Routing;
using HSB.OpenApi.Attributes;
using HSB.OpenApi.Models;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.OpenApi;

internal static partial class OpenApiBuilder
{
    

    [System.Text.RegularExpressions.GeneratedRegex(@":([A-Za-z_]\w*)")]
    private static partial System.Text.RegularExpressions.Regex RouteParameter();

    private static void MergeInto(PathItem target, PathItem source)
    {
        target.Get ??= source.Get;
        target.Post ??= source.Post;
        target.Put ??= source.Put;
        target.Delete ??= source.Delete;
        target.Patch ??= source.Patch;
        target.Options ??= source.Options;
        target.Head ??= source.Head;
        target.Trace ??= source.Trace;
        target.Query ??= source.Query;
    }

    private static Dictionary<string, PathItem> GetPaths(List<Map> routes, SchemaRegistry schemas, SecurityDescriber security)
    {
        var paths = new Dictionary<string, PathItem>();

        foreach (var route in routes)
        {
            //group subroutes by path
            var groups = route.SubRoutes.GroupBy(r => r.Path).ToArray();
            
            foreach (var group in groups)
            {
                var methods = group.ToList();

                var pathItem = new PathItem()
                {
                    Get = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Get), schemas, security),
                    Post = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Post), schemas, security),
                    Put = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Put), schemas, security),
                    Delete = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Delete), schemas, security),
                    Patch = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Patch), schemas, security),
                    Options = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Options), schemas, security),
                    Head = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Head), schemas, security),
                    Trace = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Trace), schemas, security),
                    Query = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Query), schemas, security)
                };
                
                var suggestedTag = route.Class?.GetCustomAttribute<ApiTagAttribute>()?.Tag ?? "default";

                pathItem.Get?.Tags = [suggestedTag];
                pathItem.Post?.Tags = [suggestedTag];
                pathItem.Put?.Tags = [suggestedTag];
                pathItem.Delete?.Tags = [suggestedTag];
                pathItem.Patch?.Tags = [suggestedTag];
                pathItem.Options?.Tags = [suggestedTag];
                pathItem.Head?.Tags = [suggestedTag];
                pathItem.Trace?.Tags = [suggestedTag];
                pathItem.Query?.Tags = [suggestedTag];


                // Minimal routes produce one map per registration, so GET /users and POST /users arrive separately:
                // their operations belong to the same path item (a duplicate key used to crash server start-up).
                var fullPath = PathUtils.JoinPath(route.Path, group.Key);

                // OpenAPI writes path parameters as {id}, HSB routes as :id; every {id} must also be declared as a parameter
                var pathParameters = RouteParameter().Matches(fullPath).Select(m => m.Groups[1].Value).Distinct().ToList();
                fullPath = RouteParameter().Replace(fullPath, "{$1}");
                foreach (var operation in new[] {pathItem.Get, pathItem.Post, pathItem.Put, pathItem.Delete, pathItem.Patch, pathItem.Options, pathItem.Head, pathItem.Trace, pathItem.Query})
                {
                    if (operation == null) continue;
                    operation.Parameters ??= [];
                    // a parameter described with [ApiParameter] that is part of the path is that path parameter
                    foreach (var described in operation.Parameters.Where(p => pathParameters.Contains(p.Name)))
                    {
                        described.In = "path";
                        described.Required = true;
                    }

                    foreach (var name in pathParameters.Where(n => !operation.Parameters.Any(p => p.Name == n && p.In == "path")))
                    {
                        operation.Parameters.Add(new Parameter(name, "Path parameter")
                        {
                            In = "path",
                            Required = true,
                            Schema = new Schema {Type = "string"}
                        });
                    }
                }
                if (paths.TryGetValue(fullPath, out var existing))
                {
                    MergeInto(existing, pathItem);
                }
                else
                {
                    paths.Add(fullPath, pathItem);
                }
            }
        }
        
       
        return paths;
    }

    private static void CollectAllResponseModels(SchemaRegistry schemas)
    {
        string[] excludeList = ["System", "Microsoft", "Internal", "HSB"];
        var models = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !excludeList.Any(e => a.FullName!.StartsWith(e)))
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => (type.IsClass || type.IsInterface) && type.GetCustomAttribute<ApiResponseModelAttribute>() != null);

        foreach (var model in models)
        {
            schemas.Define(model);
        }
    }

    private static Operation? GetOperation(RoutableMethod routableMethod, SchemaRegistry schemas, SecurityDescriber security)
    {

        if (routableMethod.MethodInfo is null && routableMethod.Delegate is null) return null;
      
        var method = routableMethod.MethodInfo;
        var del = routableMethod.Delegate;
        var summary = (del?.Method ?? method)?.GetCustomAttribute<ApiSummaryAttribute>()?.Summary ??  "No summary provided";
        var description = (del?.Method ?? method)?.GetCustomAttribute<ApiDescriptionAttribute>()?.Description ?? "No description provided";
        var operationId = (del?.Method ?? method)?.Name ?? "No operation provided";

        var parameters = (del?.Method ?? method)?
            .GetCustomAttributes<ApiParameterAttribute>()
            .Select(p => new Parameter(p.Name, p.Description)
            {
                In = "query", // Default to query, can be adjusted based on attribute
                Required = p.Required,
                Schema = new Schema() {Type = SchemaType(p.Type)}
            })
            .ToList();

        var responses = (del?.Method ?? method)?
            .GetCustomAttributes<ApiResponseAttribute>()
            .GroupBy(r => r.StatusCode)
            .ToDictionary(group => group.Key.ToString(), group => Describe(group.First(), schemas));

        var operation = new Operation(
            summary,
            description,
            operationId,
            parameters ?? [],
            responses ?? []
        );
        if ((del?.Method ?? method) is { } handler)
        {
            DescribeBody(operation, handler, schemas);
            security.Describe(operation, handler);
        }

        return operation;
    }


    /// <summary>The JSON object a handler reads through its <c>[NamedParameter(body: true)]</c> parameters.</summary>
    private static void DescribeBody(Operation operation, MethodInfo handler, SchemaRegistry schemas)
    {
        var properties = new Dictionary<string, Schema>();
        var required = new List<string>();
        foreach (var parameter in handler.GetParameters())
        {
            if (parameter.GetCustomAttribute<NamedParameterAttribute>() is not {Body: true} named)
            {
                continue;
            }

            properties.TryAdd(named.Name, schemas.For(parameter.ParameterType));
            if (named.Required)
            {
                required.Add(named.Name);
            }
        }

        if (properties.Count == 0)
        {
            return;
        }

        var schema = new Schema {Type = "object", Properties = properties, Required = required.Count > 0 ? required : null};
        operation.RequestBody = new RequestBody(
            new Dictionary<string, MediaType> {["application/json"] = new(schema)},
            required.Count > 0 ? true : null);
        operation.Responses ??= [];
        operation.Responses.TryAdd(HttpCodes.BAD_REQUEST.ToString(), new Models.Response("The body or one of its values is not valid"));
    }

    /// <summary>A documented response; its body is described only when the attribute names a type.</summary>
    private static Models.Response Describe(ApiResponseAttribute attribute, SchemaRegistry schemas)
    {
        var response = new Models.Response(attribute.Description);
        if (attribute.BodyType is { } type)
        {
            response.Content = new Dictionary<string, MediaType> {["application/json"] = new(schemas.For(type))};
        }

        return response;
    }

    /// <summary>The C# names people write for a parameter type, as OpenAPI calls them.</summary>
    private static string SchemaType(string type) => type switch
    {
        "int" or "long" => "integer",
        "bool" => "boolean",
        "float" or "double" or "decimal" => "number",
        _ => type
    };

    public static void BuildOpenApiYaml(Configuration configuration)
    {
        // "info" with a title and a version is mandatory in an OpenAPI document: never emit an invalid one.
        var info = configuration.OpenApi.Info ?? new Info("HSB API", "API served by HSB");
        if (string.IsNullOrWhiteSpace(info.Version))
        {
            info.Version = "1.0.0";
        }

        var schemas = new SchemaRegistry();
        CollectAllResponseModels(schemas);
        var security = new SecurityDescriber(configuration.Authentication);
        var paths = GetPaths(configuration.GetDetectedRoutes(), schemas, security);

        var api = new Models.OpenApi("3.2.0")
        {
            Info = info,
            Servers = [],
            Paths = paths,
            Components = new Models.Components(schemas.Components, securitySchemes: security.Schemes),
        };

        var json = System.Text.Json.JsonSerializer.Serialize(api,
            new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            });

        
        configuration.AddSharedObject("openapi.json", json);
    }
}
