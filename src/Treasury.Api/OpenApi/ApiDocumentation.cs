using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Treasury.Api.Controllers;
using Treasury.Api.Errors;

namespace Treasury.Api.OpenApi;

/// <summary>Completa en el documento OpenAPI lo que no se deduce de los tipos.</summary>
internal static class ApiDocumentation
{
    // Los campos admiten null en C# para responder con nuestro código de error, pero en el contrato son obligatorios.
    private static readonly string[] RequiredFields = ["operationId", "sourceAccountId", "targetAccountId", "amount", "currency"];

    public static IServiceCollection AddApiDocumentation(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.AddSchemaTransformer(DescribeTransferRequest);
            options.AddSchemaTransformer(DescribeProperty);
            options.AddOperationTransformer(DescribeReplay);
        });

    private static Task DescribeReplay(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.Description is { HttpMethod: "POST", RelativePath: "transfers" }
            && operation.Responses?["200"] is OpenApiResponse replay)
        {
            replay.Headers = new Dictionary<string, IOpenApiHeader>
            {
                [TransfersController.ReplayedHeader] = new OpenApiHeader
                {
                    Description = "Always \"true\": this is the result of an earlier request.",
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                },
            };
        }

        return Task.CompletedTask;
    }

    private static Task DescribeProperty(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonPropertyInfo is not { } property)
        {
            return Task.CompletedTask;
        }

        if ((Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) == typeof(decimal))
        {
            // .NET los publica como "double": un cliente generado guardaría la plata en punto flotante binario.
            schema.Format = "decimal";

            // El serializador admite números escritos como texto al leer; al escribir siempre emite números.
            if (property.DeclaringType != typeof(TransferRequest))
            {
                schema.Type = JsonSchemaType.Number;
                schema.Pattern = null;
            }
        }

        // Es nulo en C# solo fuera de un pedido HTTP; en una respuesta de la API siempre viene.
        if (property.DeclaringType == typeof(ErrorBody) && property.Name == "traceId")
        {
            schema.Type &= ~JsonSchemaType.Null;
        }

        return Task.CompletedTask;
    }

    private static Task DescribeTransferRequest(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Type != typeof(TransferRequest) || context.JsonPropertyInfo is not null)
        {
            return Task.CompletedTask;
        }

        schema.Required = new HashSet<string>(RequiredFields);
        foreach (var field in RequiredFields)
        {
            if (schema.Properties?[field] is OpenApiSchema property)
            {
                property.Type &= ~JsonSchemaType.Null;
            }
        }

        schema.Examples =
        [
            new JsonObject
            {
                ["operationId"] = "a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10",
                ["sourceAccountId"] = "ACC-USD-1",
                ["targetAccountId"] = "ACC-ARS-1",
                ["amount"] = 100.00m,
                ["currency"] = "USD",
                ["fx"] = 1000,
            },
        ];

        return Task.CompletedTask;
    }
}
