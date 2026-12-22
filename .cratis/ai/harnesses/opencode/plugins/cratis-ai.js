// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { realpathSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

// Delay importing the guard until the tool call. A missing corpus file must stop that call,
// not cause OpenCode to skip loading the plugin altogether.
function loadGuard() {
    const guard = join(dirname(realpathSync(fileURLToPath(import.meta.url))), '../hooks.mjs');
    return import(pathToFileURL(guard).href);
}

function logWarnings(warnings, log) {
    if (!warnings.length) return;
    // Logging a warning must neither delay nor fail an allowed command.
    void Promise.resolve().then(() => log(warnings.join('\n'))).catch(() => {});
}

export default {
    id: 'cratis-ai',
    async setup(ctx) {
        await ctx.tool.hook('execute.before', async ({ tool, sessionID, input }) => {
            if (tool !== 'shell' || process.platform === 'win32') return;
            const { opencodeV2ShellGuard } = await loadGuard();
            const warnings = await opencodeV2ShellGuard({ sessionID, args: input, getSession: request => ctx.session.get(request) });
            logWarnings(warnings, message => console.warn(message));
        });
    },
    async server({ client, directory }) {
        return {
            'tool.execute.before': async ({ tool, sessionID }, { args }) => {
                if (tool !== 'bash' || process.platform === 'win32') return;
                const { opencodeGuard } = await loadGuard();
                const warnings = await opencodeGuard({ sessionID, args, directory });
                logWarnings(warnings, message => client.app.log({ body: { service: 'cratis-ai', level: 'warn', message } }));
            },
        };
    },
};
