#!/usr/bin/env node
// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// Proves that the quality gates passed for everything a branch would deliver, committed work included, and records a
// receipt for the exact Git tree. The delivery guard refuses to open a pull request without that proof.
//
// It runs almost nothing. The quality gate records a receipt each time a gate passes, keyed by the gate and the content
// it reads (`cratis-receipts.mjs`), so this lists the gates the branch needs, runs only those with no receipt for the
// content now in the working tree, cheapest first, and reuses the rest. A branch whose gates all passed while it was
// being worked on is verified in seconds.
//
// Usage: node .cratis/ai/hooks/scripts/cratis-verify-delivery.mjs [--base <ref>] [--directory <repository>]

import { resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { hasReceipt, repositoryRoot, requiredGit, treeOf, writeReceipt } from './cratis-delivery.mjs';
import { coverage, listed, mergeBase, planDelivery, Refusal, runQualityGate, uncommitted } from './cratis-delivery-plan.mjs';

function options() {
    const { values } = parseArgs({ options: { base: { type: 'string' }, directory: { type: 'string' } } });
    return values;
}

const where = ({ gate, directory }) => `${gate}${directory === '.' ? '' : ` (${directory})`}`;

function verify({ base: requested, directory }) {
    const root = repositoryRoot(resolve(directory ?? '.'));
    if (!root) throw new Refusal('Not in a Git repository.');
    if (uncommitted(root)) throw new Refusal('The working tree has uncommitted changes. Commit everything the pull request should contain first.');
    const base = mergeBase(root, requested);
    const commit = requiredGit(['rev-parse', 'HEAD'], root);
    const tree = treeOf(root, 'HEAD');
    if (tree === treeOf(root, base)) throw new Refusal('The branch changes nothing, so there is nothing to deliver.');
    if (hasReceipt(root, tree)) return `${commit.slice(0, 12)} is already verified; its content has not changed since.`;

    const session = tree.slice(0, 12);
    const planned = planDelivery(root, base, session);
    // Without receipts (no Node, or switched off) the plan is empty and every selected gate has to run.
    const unplanned = planned.gates.length > 0 && planned.plan.length === 0;
    if (planned.plan.length) {
        console.log(`cratis-verify-delivery: ${planned.plan.length} gate run(s) needed: ${planned.valid.length} already have a receipt for this content`
            + `${planned.valid.length ? ` (${planned.valid.map(where).join(', ')})` : ''}; ${planned.missing.length} to run`
            + `${planned.missing.length ? ` (${planned.missing.map(where).join(', ')})` : ''}.`);
    }
    let { results } = planned;
    if (planned.missing.length || unplanned) {
        ({ results } = runQualityGate(root, base, { plan: false, session }));
    }
    const gates = coverage(root, base, results);
    // What a gate left out belongs in the receipt: a list of gates alone reads as if everything ran.
    const unchecked = [...new Set(results.filter(result => result.status === 'PARTIAL').map(result => result.path))];
    if (requiredGit(['rev-parse', 'HEAD'], root) !== commit || uncommitted(root)) {
        throw new Refusal('The repository changed while the gates ran, for example regenerated files. Commit the changes and verify again.');
    }
    writeReceipt(root, { tree, commit, base, gates, unchecked, verifiedAt: new Date().toISOString() });
    if (planned.missing.length) console.log(`cratis-verify-delivery: ran ${listed(planned.missing.map(where))}.`);
    else if (planned.valid.length) console.log('cratis-verify-delivery: ran no gate; every receipt was current.');
    return gates.length
        ? `${commit.slice(0, 12)} passed ${gates.join(', ')}.${unchecked.length ? `\nNot checked here:\n  ${unchecked.join('\n  ')}` : ''}`
        : `${commit.slice(0, 12)} changes nothing that a quality gate checks; no build or specs ran.`;
}

try {
    console.log(`cratis-verify-delivery: ${verify(options())}`);
    console.log('If the request includes delivery and you are not a sub-agent, push the branch once and open its one pull request now. '
        + 'A sub-agent reports its verified commit to the orchestrator instead.');
} catch (error) {
    console.error(`cratis-verify-delivery: NOT VERIFIED. ${error.message}`);
    process.exitCode = error instanceof Refusal ? 2 : 1;
}
