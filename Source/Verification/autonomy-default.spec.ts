// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, it } from 'node:test';
import { repositoryRoot } from './screenplay-tool.ts';

const rules = join(repositoryRoot, '.cratis/ai/rules');

/** General guidance and all-path rules apply during normal edits. */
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

    it('blocks only the effect with a missing answer and continues in scope', () => {
        assert.match(alwaysLoaded, /missing answers? blocks? only that effect; continue in scope/i);
    });

    it('recognizes the user as sufficient authority without a second approval', () => {
        assert.match(alwaysLoaded, /user authority suffices: no second approver, decision record or reconfirmation/i);
    });

    it('limits questions to the listed decisions and effects', () => {
        const askOnly = alwaysLoaded.match(/ask only [^.]+/i)?.[0] ?? '';
        for (const reason of [/credentials/, /money/, /majors/, /undecided product choices/, /unnamed effects/, /hard-to-reverse changes of unclear scope/, /requested checkpoints/]) {
            assert.match(askOnly, reason);
        }
        assert.match(alwaysLoaded, /otherwise decide and report/i);
    });

    it('requires delivery and fresh tier results before reporting done', () => {
        const done = alwaysLoaded.match(/^Done:[^\n]+/m)?.[0] ?? '';
        for (const criterion of [/delivered/, /fresh passing tier gates/, /warning-free builds/, /relevant specs run and passed/, /public docs updated/, /partial with gaps/, /skips/]) {
            assert.match(done, criterion);
        }
    });

    it('qualifies every unconditional ask-before-deploy with the request not naming it', () => {
        const asks = alwaysLoaded.split(/(?<=[.;])\s|\n/).filter(sentence => /ask before[^.;]*\bdeploy/i.test(sentence));
        for (const sentence of asks) {
            assert.match(sentence, /request does not name|not named by the request/i, `Unqualified ask-before-deploy: ${sentence}`);
        }
    });
});
