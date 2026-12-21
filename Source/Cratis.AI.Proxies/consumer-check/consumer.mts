// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// Compiled under moduleResolution nodenext against the built package. An extensionless specifier in a
// published declaration leaves these named exports unresolvable (TS2305) and the namespace re-export
// resolving to `any`, which the expected error below turns into a failure.
import { Configuring, Effort } from '@cratis/ai';

export const effort: Effort = Effort.low;

// @ts-expect-error A resolved namespace is not a symbol; an unresolved one is `any` and would allow it.
export const namespace: symbol = Configuring;
