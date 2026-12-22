// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { realpathSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

// OpenCode calls every export of this file as a plugin, and skips a plugin that fails to load. The guard is
// therefore imported when the shell tool runs, where a missing or broken corpus file stops the command instead.
const guard = () => join(dirname(realpathSync(fileURLToPath(import.meta.url))), '../hooks.mjs');

export const CratisShellGuards = async ({ client, directory }) => ({
    'tool.execute.before': async ({ tool, sessionID }, { args }) => {
        // OpenCode uses the id "bash" for its shell tool on every platform; on Windows the shell may be PowerShell,
        // which the guards cannot parse.
        if (tool !== 'bash' || process.platform === 'win32') return;
        const { opencodeGuard } = await import(pathToFileURL(guard()).href);
        const warnings = await opencodeGuard({ sessionID, args, directory });
        if (!warnings.length) return;
        // Logging a warning must neither delay nor fail an allowed command.
        void Promise.resolve()
            .then(() => client.app.log({ body: { service: 'cratis-ai', level: 'warn', message: warnings.join('\n') } }))
            .catch(() => {});
    },
});
