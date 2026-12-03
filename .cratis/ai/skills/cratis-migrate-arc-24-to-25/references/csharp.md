# Rewrite Swashbuckle filters for Swashbuckle 11

Prerequisite: the application has its own class implementing `IOperationFilter`, `ISchemaFilter`, `IDocumentFilter` or `IRequestBodyFilter`, and the packages are on Swashbuckle.AspNetCore 11 and Microsoft.OpenApi 3.

`OpenApiRequestBody.Content` and `OpenApiResponse.Content` are `IDictionary<string, IOpenApiMediaType>`, and `IOpenApiMediaType.Schema` is read-only. Replace the entry with a new `OpenApiMediaType` instead of assigning its schema:

```csharp
using Microsoft.OpenApi;

response.Content["application/json"] = new OpenApiMediaType { Schema = schema };
```

Observe: the filter compiles and the generated document shows the schema on that media type.

- A new media type drops the examples and extensions of the one it replaces. Copy what the filter must keep.
- A compile error that is not about media types: follow the Swashbuckle.AspNetCore guide "Migrating to Swashbuckle.AspNetCore v11" and the OpenAPI.NET "Upgrade guide to OpenAPI.NET 3.0".
- A filter that compiles but changes the document unexpectedly: diff the document as the skill's verify step describes, then check the same guides for the property involved.
