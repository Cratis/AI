// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.AI.Configuration.for_CratisAIServiceCollectionExtensions;

/// <summary>Isolates redirect specs that temporarily override the SDK's environment settings.</summary>
[CollectionDefinition(DisableParallelization = true)]
public static class VendorRedirectCollection;
