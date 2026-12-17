// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { Configuring, Effort, type AgentConfigured } from '@cratis/ai';

export const effort: AgentConfigured['effort'] = Effort.high;

// @ts-expect-error An unresolved namespace would be any and allow this assignment.
export const configuring: symbol = Configuring;
