// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { readFile, readdir } from 'node:fs/promises';
import { join } from 'node:path';
import type { AuthoringFinding } from './AuthoringFinding.ts';
import { skillBody } from './skill-structure.ts';

/**
 * Ceilings for the rule bytes each harness loads at session start, measured over every rule in the corpus.
 * A profile selection only removes profile-specific rules, so no selection loads more than these.
 * Exceeding one fails verification.
 * Raised by the 88-byte general.md routing row for discoverability.md (Claude Code and Pi count general.md twice).
 * Cratis/AI#859 browser.md + general.md routing row: +2425 bytes (claude-code, pi), +2454 (copilot), +97 (cursor, codex-opencode).
 * Cratis/AI#863 secrets.md + general.md routing row + local-work-artifacts.md scan bullet: +2525 bytes (claude-code, pi), +2541 (copilot), +116 (cursor, codex-opencode).
 * Cratis/AI#871 secrets.md hook-limits bullet: +321 bytes (claude-code, copilot, pi).
 * Cratis/AI#855 pull-requests.md hook-change release-note line: +197 bytes (claude-code, copilot, pi).
 * Cratis/AI#909 method pointers in pull-requests.md, issue-assignment.md, review-reports.md, profiles.md: +1087 bytes (claude-code, pi), +1002 (copilot).
 * fast-feedback.md general.md routing row: budgets raised by 150 bytes (copilot, pi) and 109 (cursor, codex-opencode).
 * Cratis/AI#969 secrets.md `cratis config get … --show-secret` in the guarded commands: +39 bytes (claude-code, copilot, pi); the Pi budget is raised by 50.
 * local-verification-and-delivery.md (engineering profile): budgets raised by 200 bytes (claude-code) and 450 (pi).
 * Cratis/AI#1328 operational-safety.md `.cratis-render/` staging wording: budgets raised by 60 bytes (copilot, pi).
 * Published-contracts rule: general.md routing row (merged into the Code Health row) and review-reports.md blocker sentence: +250 (claude-code), +100 (copilot, cursor, codex-opencode), +300 (pi).
 * Code Health rule: general.md routing row and DoD bullet, review-reports.md rounds note, codescene.md exclusion recipe: +210 bytes (copilot), up to +905 (claude-code, pi).
 * Cratis/AI#469 observability.md general.md routing row: +100 bytes (claude-code), +80 (pi), +60 (copilot, cursor, codex-opencode).
 * Cratis/AI#977/#983/#979 new-repository-intake.md, verification-discipline.md, github-actions.md authority wording: +100 bytes (claude-code), +520 (copilot, pi).
 * Cratis/AI#1225 guards-and-fuses.md gate rule, capability-is-not-authority.md necessity bullet, application-profile.md rule 7 pointer: +330 bytes (claude-code), +360 (copilot, pi).
 * Authentication-boundary rule: general.md routing row: +230 bytes (claude-code), +160 (copilot), +230 (pi), +160 (cursor, codex-opencode).
 * Cratis/AI#777 operational-safety.md plus secrets.md, capability-is-not-authority.md, browser.md and general.md routing promoted from skills: +5931 bytes (claude-code), +5789 (copilot), +5927 (pi), +244 (cursor), +251 (codex-opencode).
 * Worktree build-output reclaim: local-work-artifacts.md worktree cost sentence and git-commits.md cleanup-first pointer: +250 bytes (copilot).
 */
// File scoping and on-demand operation skills reduce Claude Code, Copilot and Pi; other caps stay unchanged.
export const alwaysOnHarnessBudgets: Record<string, number> = { 'claude-code': 82_600, copilot: 58_960, pi: 85_790, cursor: 23_970, 'codex-opencode': 23_680 };

const remedy = 'Displace or demote text to an on-demand skill, or raise the budget in Source/Verification/always-on-budget.ts in a reviewed change.';

export const universalGlobs = new Set(['**', '**/*', '*']);

export function scopes(header: string, key: string): string[] {
    const block = new RegExp(`^${key}:[ \\t]*([^\\n]*)((?:\\n[ \\t]+[^\\n]*)*)`, 'm').exec(header);
    if (!block) return [];
    return `${block[1]}\n${block[2]}`.split(/[\n,]/).map(part => part.replace(/^\s*-\s*/, '').trim().replace(/^["']|["']$/g, '')).filter(Boolean);
}

/** One instruction file, named relative to the repository root. */
export interface InstructionEntry {
    file: string;
    content: string;
}

/** What a harness loads besides the canonical rules: the generated Copilot adapters and the Cursor rule file. */
export interface LoadedHarnessArtifacts {
    copilotAdapters?: InstructionEntry[];
    cursorRule?: string;
}

function instructionHeader(content: string): string {
    return content.slice(0, content.length - skillBody(content).length);
}

function hasUniversalScope(header: string): boolean {
    return scopes(header, 'applyTo').some(glob => universalGlobs.has(glob));
}

function piLoadsRule(applyTo: string[], paths: string[]): boolean {
    if (applyTo.length === 0 && paths.length === 0) return true;
    return [...applyTo, ...paths].some(glob => universalGlobs.has(glob));
}

function countGeneralRule(totals: Record<string, number>, bytes: number, loaded: LoadedHarnessArtifacts): void {
    totals['claude-code'] += bytes;
    totals.pi += bytes;
    totals.cursor += bytes + Buffer.byteLength(loaded.cursorRule ?? '');
    totals['codex-opencode'] += bytes;
}

function countInstruction(totals: Record<string, number>, entry: InstructionEntry, loaded: LoadedHarnessArtifacts): void {
    const header = instructionHeader(entry.content);
    const bytes = Buffer.byteLength(entry.content);
    const applyTo = scopes(header, 'applyTo');
    const paths = scopes(header, 'paths');
    const general = entry.file.endsWith('/general.md');
    if (general) countGeneralRule(totals, bytes, loaded);
    if (paths.length === 0) totals['claude-code'] += bytes;
    if (general || (!loaded.copilotAdapters && hasUniversalScope(header))) totals.copilot += bytes;
    if (piLoadsRule(applyTo, paths)) totals.pi += bytes;
}

/**
 * Rule bytes loaded at session start per harness, counting the artifacts each one reads:
 * Claude Code reads CLAUDE.md (general.md) and every `.claude/rules` file without `paths`, so general.md arrives twice;
 * Copilot reads copilot-instructions.md (general.md) and the generated adapters whose `applyTo` covers every file;
 * Pi reads AGENTS.md (general.md) as a context file and puts every universal rule in the system prompt, so general.md is counted twice;
 * Cursor reads its always-apply rule file and the general.md it references; Codex and OpenCode read AGENTS.md (general.md).
 */
export function alwaysOnHarnessBytes(entries: InstructionEntry[], loaded: LoadedHarnessArtifacts = {}): Record<string, number> {
    const totals: Record<string, number> = { 'claude-code': 0, copilot: 0, pi: 0, cursor: 0, 'codex-opencode': 0 };
    for (const entry of entries) countInstruction(totals, entry, loaded);
    for (const { content } of loaded.copilotAdapters ?? []) {
        if (hasUniversalScope(instructionHeader(content))) totals.copilot += Buffer.byteLength(content);
    }
    return totals;
}

/** A budgeted harness that measured nothing fails too, so a moved or empty corpus cannot pass vacuously. */
export function alwaysOnBudgetFindings(totals: Record<string, number>, budgets = alwaysOnHarnessBudgets): AuthoringFinding[] {
    const finding = (matchedText: string): AuthoringFinding => ({ file: '.cratis/ai/rules', line: 1, rule: 'always-on-harness-bytes', matchedText });
    return Object.entries(budgets).flatMap(([harness, budget]) => {
        const total = totals[harness] ?? 0;
        if (total === 0) return [finding(`${harness} measured no always-on rule bytes; the measurement found nothing to check.`)];
        return total > budget ? [finding(`${harness} loads ${total} rule bytes at session start; budget ${budget}. ${remedy}`)] : [];
    });
}

/** Reads the canonical rules and the generated harness artifacts the measurement counts. */
export async function alwaysOnInputs(corpus: string): Promise<{ entries: InstructionEntry[]; loaded: LoadedHarnessArtifacts }> {
    const markdown = async (directory: string, prefix: string) => Promise.all((await readdir(directory)).filter(name => name.endsWith('.md')).sort()
        .map(async name => ({ file: `${prefix}${name}`, content: await readFile(join(directory, name), 'utf8') })));
    return {
        entries: await markdown(join(corpus, 'rules'), '.cratis/ai/rules/'),
        loaded: {
            copilotAdapters: await markdown(join(corpus, 'harnesses', 'copilot', 'instructions'), ''),
            cursorRule: await readFile(join(corpus, 'harnesses', 'cursor', 'rules', 'cratis.mdc'), 'utf8'),
        },
    };
}

export function alwaysOnSummary(totals: Record<string, number>, budgets = alwaysOnHarnessBudgets): string {
    return `Always-on rule bytes per harness: ${Object.entries(budgets).map(([harness, budget]) => `${harness} ${totals[harness] ?? 0}/${budget}`).join(', ')}.`;
}
