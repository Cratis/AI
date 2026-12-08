// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, it } from 'node:test';
import { repositoryRoot } from './screenplay-tool.ts';

const rules = join(repositoryRoot, '.cratis/ai/rules');

/** Claude Code always loads general.md and every rule applying to all paths. */
const alwaysLoaded = readdirSync(rules)
    .filter(name => name.endsWith('.md'))
    .map(name => readFileSync(join(rules, name), 'utf8'))
    .filter(text => /^applyTo:\s*"\*\*\/\*"/m.test(text) || text.startsWith('# Working with Cratis'))
    .join('\n');

describe('the always-loaded autonomy default', () => {
    for (const [name, phrase] of [
        ['acting end to end', /end to end/i],
        ['a request authorizing the effects it names', /authorizes the effects it names/i],
        ['deploy being an effect a request can authorize', /\bdeploy\b/i],
        ['not re-asking an authorized action', /not re-ask|never re-ask|don't re-ask/i]
    ] as [string, RegExp][]) {
        it(`states ${name}`, () => assert.match(alwaysLoaded, phrase));
    }

    it('qualifies every unconditional ask-before-deploy with the request not naming it', () => {
        const asks = alwaysLoaded.split(/(?<=[.;])\s|\n/).filter(sentence => /ask before[^.;]*\bdeploy/i.test(sentence));
        for (const sentence of asks) {
            assert.match(sentence, /request does not name|not named by the request/i, `Unqualified ask-before-deploy: ${sentence}`);
        }
    });
});
