# Rewrite Swashbuckle filters for Swashbuckle 11

Prerequisite: the application has its own class implementing `IOperationFilter`, `ISchemaFilter`, `IDocumentFilter` or `IRequestBodyFilter`, and the packages are on Swashbuckle.AspNetCore 11 and Microsoft.OpenApi 3.

`Content` of `OpenApiRequestBody` and `OpenApiResponse` is nullable and is an `IDictionary<string, IOpenApiMediaType>`, and `IOpenApiMediaType.Schema` is read-only. Test for the content, then replace the entry with a new `OpenApiMediaType` that carries over the old metadata, instead of assigning the schema:

```csharp
using System.Collections.Generic;
using Microsoft.OpenApi;

if (response.Content is not { } content || !content.TryGetValue("application/json", out var existing)) return;

content["application/json"] = new OpenApiMediaType
{
    Schema = schema,
    ItemSchema = existing.ItemSchema,
    Example = existing.Example,
    Examples = existing.Examples,
    Encoding = existing.Encoding,
    ItemEncoding = existing.ItemEncoding,
    PrefixEncoding = existing.PrefixEncoding,
    Extensions = existing.Extensions is null ? null : new Dictionary<string, IOpenApiExtension>(existing.Extensions)
};
```

Observe: the filter compiles and the generated document shows the schema on that media type with its examples, encoding and extensions unchanged.

- To add JSON content that is missing, add `new OpenApiMediaType { Schema = schema }` when `Content` is not null.
- A compile error that is not about media types: follow the Swashbuckle.AspNetCore guide "Migrating to Swashbuckle.AspNetCore v11" and the OpenAPI.NET "Upgrade guide to OpenAPI.NET 3.0".
- A filter that compiles but changes the document unexpectedly: diff the document as the skill's verify step describes, then check the same guides for the property involved.
