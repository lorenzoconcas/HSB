using System.Reflection;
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

    private static Dictionary<string, PathItem> GetPaths(List<Map> routes)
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
                    Get = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Get)),
                    Post = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Post)),
                    Put = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Put)),
                    Delete = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Delete)),
                    Patch = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Patch)),
                    Options = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Options)),
                    Head = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Head)),
                    Trace = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Trace)),
                    Query = GetOperation(methods.FirstOrDefault(r => r.HttpMethod == HttpMethod.Query))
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

    private static Dictionary<string, Schema> CollectAllResponseModels()
    {
        string[] excludeList = ["System", "Microsoft", "Internal", "HSB"];
        var assemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !excludeList.Any(e => a.FullName!.StartsWith(e)));

        var models = assemblies.SelectMany(assembly => assembly.GetTypes(), (assembly, type) => new {assembly, type})
            .Where(@t => @t.type.IsClass || @t.type.IsInterface)
            .Select(@t => @t.type)
            .Where(@t => @t.GetCustomAttribute<ApiResponseModelAttribute>() != null)
            .ToList();


        var components = new Dictionary<string, Schema>();

        foreach (var model in models)
        {
            //convert class/interface to schema
            /*
             *  ["IResponse"] = new Schema("IResponse", new Dictionary<string, Schema>()
                          {
                              ["message"] = new Schema("message", []) {Type = "string"}
                          })
             */

            var modelSchema = new Dictionary<string, Schema>();
            foreach (var prop in model.GetProperties())
            {
                var propSchema = new Schema()
                {
                    Type = TypeUtils.MapTypeToOpenApiType(prop.PropertyType)
                };
                modelSchema.Add(prop.Name, propSchema);
            }

            var suggestedName = model.GetCustomAttribute<ApiResponseModelAttribute>()?.Name ?? model.Name;

            components.Add(model.Name, new Schema(suggestedName, modelSchema));
        }


        return components;
    }

    private static Operation? GetOperation(RoutableMethod routableMethod)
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
                Schema = new Schema() {Type = p.Type}
            })
            .ToList();

        var responses = method?
            .GetCustomAttributes<ApiResponseAttribute>()
            .ToDictionary(r => r.StatusCode.ToString(), r => new HSB.OpenApi.Models.Response(r.Description)
            {
                Ref = $"#/components/schemas/{r.ResponseType}"
            });

        var operation = new Operation(
            summary,
            description,
            operationId,
            parameters ?? [],
            responses ?? []
        );
        return operation;
    }


    public static void BuildOpenApiYaml(Configuration configuration)
    {
        // "info" with a title and a version is mandatory in an OpenAPI document: never emit an invalid one.
        var info = configuration.OpenApi.Info ?? new Info("HSB API", "API served by HSB");
        if (string.IsNullOrWhiteSpace(info.Version))
        {
            info.Version = "1.0.0";
        }

        var api = new Models.OpenApi("3.2.0")
        {
            Info = info,
            Servers = [],
            Paths = GetPaths(configuration.GetDetectedRoutes()),
            Components = new Models.Components(CollectAllResponseModels()),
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
