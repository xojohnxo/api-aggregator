using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ApiAggregator.Api.Infrastructure;

/// <summary>
/// Documentation-only hints for a query parameter: allowed values (shown as a dropdown in Swagger UI)
/// and a numeric range. Validation stays in the controller, so behavior does not change.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class SwaggerParameterAttribute : Attribute
{
    public string[] AllowedValues { get; init; } = [];
    public double Minimum { get; init; } = double.NaN;
    public double Maximum { get; init; } = double.NaN;
}

/// <summary>Copies <see cref="SwaggerParameterAttribute"/> hints into the OpenAPI parameter schema.</summary>
public sealed class SwaggerParameterFilter : IParameterFilter
{
    public void Apply(OpenApiParameter parameter, ParameterFilterContext context)
    {
        var hint = context.ParameterInfo?.GetCustomAttributes(typeof(SwaggerParameterAttribute), false)
            .OfType<SwaggerParameterAttribute>().FirstOrDefault();
        if (hint is null || parameter.Schema is null) return;

        if (hint.AllowedValues.Length > 0)
            parameter.Schema.Enum = hint.AllowedValues.Select(v => (IOpenApiAny)new OpenApiString(v)).ToList();
        if (!double.IsNaN(hint.Minimum)) parameter.Schema.Minimum = (decimal)hint.Minimum;
        if (!double.IsNaN(hint.Maximum)) parameter.Schema.Maximum = (decimal)hint.Maximum;
    }
}
