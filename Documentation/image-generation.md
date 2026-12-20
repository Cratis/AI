# Generate and edit images

Inject `IImageModel` to generate an image from a prompt or edit an existing image. Cratis.AI
routes each request by `LanguageModelPurpose` and returns encoded image bytes with a media type.
You do not need to call a vendor API directly.

## Configure a purpose and provider

Follow the [backend quick start](./backend-quick-start.md) to register `AddCratisAI` and seed an
agent. Use a purpose such as `Illustration` and assign the agent to an OpenAI, Azure OpenAI, or
OpenAI-compatible provider or pool. No separate image service registration is needed.

The provider's discovered model catalog must list an image model such as `gpt-image-1` or
`dall-e-2`. Model capabilities are inferred from catalog names, so name Azure deployments after
the underlying model. Image requests use the discovered catalog, not the agent's text model tier.
DALL·E 3 supports generation but not editing.

## Generate an image

Accept `IImageModel` as a dependency of your server-side service, then pass it the purpose you
configured. Use `TryGetResult` to read the images and `TryGetError` to handle a typed failure.

```csharp
using Cratis.AI.Images;
using Cratis.AI.LanguageModels;

var purpose = new LanguageModelPurpose("Illustration");
var result = await imageModel.Generate(
    "A watercolor illustration of a lighthouse on a rocky coast",
    ImageSize.Square,
    count: 1,
    purpose,
    cancellationToken);

if (result.TryGetResult(out var generated))
{
    var image = generated.Images[0];
    return Results.File(image.Data.ToArray(), image.MediaType);
}

if (result.TryGetError(out var failure) && failure.Kind == ImageModelFailureKind.NoImageProvider)
{
    return Results.Problem("No image provider is configured for this purpose.");
}

return Results.Problem("The image could not be generated.");
```

Branch on `ImageModelFailureKind` rather than parsing the reason. For example, a `Refused` result
means the provider rejected the prompt under its content policy. A missing or unsuitable catalog
can result in `NoImageProvider`.

## Edit an image

Pass the existing encoded bytes and media type as a `LanguageModelImage`. Edits accept one PNG,
JPEG, or WebP input and return the same result shape as generation.

```csharp
var edited = await imageModel.Edit(
    new LanguageModelImage(inputBytes, "image/png"),
    "Make the lighthouse lantern glow",
    ImageSize.Square,
    purpose,
    cancellationToken);
```

The package requests base64 image data, or uses the model's base64-only response format, and
returns raw bytes. It never downloads an image URL returned by a provider. Successful calls are
[recorded under their purpose](./usage.md#completions-with-images), including token counts when
reported by the provider.

An image request may run for `AIProviderOptions.ImageCompletionTimeout` (three minutes by default)
before it fails with `ImageModelFailureKind.TimedOut`. The host's HTTP client timeout (100 seconds
by default) also applies. A timed-out request is never retried and no other pool member is tried,
because the provider may still finish and bill it; raise the timeouts if generation regularly runs
longer.
