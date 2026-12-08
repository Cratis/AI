// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { describe, it } from 'node:test';
import { repositoryRoot } from './screenplay-tool.ts';

const skills = join(repositoryRoot, '.cratis/ai/skills');
const rules = join(repositoryRoot, '.cratis/ai/rules');
const card = join(skills, 'cratis-platform-deliver-slice/references/csharp-application-route.md');
const examples = join(repositoryRoot, 'Evaluations/corpus-v2/examples');
const scaffold = join(examples, 'cratis-platform-deliver-slice');

const bytes = (path: string) => Buffer.byteLength(readFileSync(path, 'utf8'), 'utf8');

/** The first slice of a scaffolded application: the rules, the deliver-slice skill and the card. */
const routeFiles = [join(rules, 'general.md'), join(rules, 'verification-discipline.md'), join(skills, 'cratis-platform-deliver-slice/SKILL.md'), card];

/** Those plus the SKILL.md of the other skills a five- or six-slice session loads, as the issue counts it. */
const sliceSetSkills = ['cratis-platform-start-application', 'cratis-chronicle-protect-decision', 'cratis-arc-declare-command', 'cratis-chronicle-project-view', 'cratis-arc-expose-query', 'cratis-arc-react-bind-slice', 'cratis-components-display-list', 'cratis-components-submit-form']
    .map(name => join(skills, name, 'SKILL.md'));

/**
 * UTF-8 byte ceilings, the measured bytes rounded up to 100; raise one only with a measured reason.
 * cl100k tokens (`gpt-tokenizer` 4.1.2) at the time of writing: card 2,382; route 7,572; five-to-six-slice set 36,989 (the route plus eight more SKILL.md files, build-application skipped).
 */
const cardCeilingBytes = 10_100;
const routeCeilingBytes = 34_100;
const sliceSetCeilingBytes = 169_600;
const fileCeilingChars = 20_000;

describe('the C# + React application route', () => {
    it('keeps every route file readable and the route within its budget', () => {
        for (const file of routeFiles) {
            assert.ok(existsSync(file), `${file} is missing.`);
            assert.ok(readFileSync(file, 'utf8').length <= fileCeilingChars, `${file} exceeds ${fileCeilingChars} characters.`);
        }
        assert.ok(bytes(card) <= cardCeilingBytes, `The card is ${bytes(card)} bytes; the ceiling is ${cardCeilingBytes}.`);
        const route = routeFiles.reduce((total, file) => total + bytes(file), 0);
        assert.ok(route <= routeCeilingBytes, `The route is ${route} bytes; the ceiling is ${routeCeilingBytes}.`);
        const set = routeFiles.concat(sliceSetSkills).reduce((total, file) => total + bytes(file), 0);
        assert.ok(set <= sliceSetCeilingBytes, `The five-to-six-slice set is ${set} bytes; the ceiling is ${sliceSetCeilingBytes}.`);
    });

    it('is reached from the rules and from the skills that start a slice', () => {
        assert.match(readFileSync(join(rules, 'general.md'), 'utf8'), /`cratis-platform-deliver-slice`/);
        for (const skill of ['cratis-platform-deliver-slice', 'cratis-platform-build-application']) {
            assert.match(readFileSync(join(skills, skill, 'SKILL.md'), 'utf8'), /references\/csharp-application-route\.md/, `${skill} must point at the card.`);
        }
    });

    it('teaches the constructs of a first slice', () => {
        const text = readFileSync(card, 'utf8');
        for (const construct of [/\[Command\]/, /Handle\(/, /CommandValidator</, /\[Passive, ReadModel\]/, /\[EventType\]/, /\[Count</, /\.Observe\(\)/, /Slice<BookSeat>/, /ShouldBeRejected/, /ShouldHaveAppendedEventsInOrder/, /<DataPage</, /<CommandDialog</, /validationResults/, /dotnet build/, /35000\/health/, /curl /]) {
            assert.match(text, construct, `The card must teach ${construct}.`);
        }
    });

    it('pins the example to the compatibility rows', () => {
        const compatibility = readFileSync(join(repositoryRoot, 'Documentation/compatibility.md'), 'utf8');
        const row = (name: string) => new RegExp(`^\\| ${name} \\| (\\d+\\.\\d+\\.\\d+) \\|`, 'm').exec(compatibility)?.[1] ?? assert.fail(`${name} row missing.`);
        const [arc, chronicle, components, fundamentals, specifications] = ['Arc', 'Chronicle', 'Components', 'Fundamentals', 'Specifications'].map(row);
        const xunit = /`xunit\.v3` (\d+\.\d+\.\d+)/.exec(compatibility)?.[1] ?? assert.fail('xunit.v3 pin missing.');
        const pins: Record<string, string> = {
            Cratis: arc, 'Cratis.Arc.MongoDB': arc, 'Cratis.Arc.Chronicle.Testing': arc, 'Cratis.Chronicle': chronicle, 'Cratis.Fundamentals': fundamentals,
            'Cratis.Specifications.XUnit.v3': specifications, 'xunit.v3': xunit
        };
        let checked = 0;
        for (const file of ['CratisApp.csproj', 'ArcSpecs.props']) {
            for (const [, name, version] of readFileSync(join(scaffold, file), 'utf8').matchAll(/<PackageReference Include="([^"]+)" Version="([^"]+)"/g)) {
                if (name in pins) { assert.equal(version, pins[name], `${name} in ${file}`); checked++; }
            }
        }
        assert.ok(checked >= 7, 'The example must pin Arc, Chronicle, Fundamentals and Specifications packages.');
        const npm = JSON.parse(readFileSync(join(scaffold, 'package.json'), 'utf8')) as { dependencies: Record<string, string> };
        assert.deepEqual(
            [npm.dependencies['@cratis/arc'], npm.dependencies['@cratis/arc.react'], npm.dependencies['@cratis/components'], npm.dependencies['@cratis/fundamentals']],
            [arc, arc, components, fundamentals]);
    });

    it('builds the card, passes its specifications and type-checks its page', { timeout: 540_000 }, context => {
        if (!process.env.CI && process.env.CRATIS_REQUIRE_APPLICATION_EXAMPLE !== '1') {
            context.skip('Set CRATIS_REQUIRE_APPLICATION_EXAMPLE=1 to build the application example locally.');
            return;
        }
        const files = [...readFileSync(card, 'utf8').matchAll(/^```(?:csharp|tsx)\n\/\/ (\S+)\n([\s\S]*?)^```/gm)].map(([, path, body]) => ({ path, source: `// ${path}\n${body}` }));
        assert.ok(files.length >= 8, 'The card must carry the complete slice.');
        const scratch = join(repositoryRoot, '.ai-work');
        mkdirSync(scratch, { recursive: true });
        const directory = mkdtempSync(join(scratch, 'application-route-'));
        const app = join(directory, 'app');
        const run = (command: string, args: string[], cwd: string) => {
            const result = spawnSync(command, args, { cwd, encoding: 'utf8', timeout: 270_000, maxBuffer: 64 * 1024 * 1024 });
            assert.ifError(result.error);
            assert.equal(result.status, 0, `${command} ${args.join(' ')}\n${result.stdout}${result.stderr}`);
        };
        try {
            for (const name of ['.editorconfig', 'Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props']) cpSync(join(examples, name), join(directory, name));
            cpSync(scaffold, app, { recursive: true, filter: source => !/[\\/](?:node_modules|bin|obj)(?:[\\/]|$)/.test(source) });
            for (const { path, source } of files) {
                const target = join(app, path);
                mkdirSync(dirname(target), { recursive: true });
                writeFileSync(target, source);
            }
            run('dotnet', ['build', '-c', 'Release', '-warnaserror', 'CratisApp.csproj'], app);
            run('dotnet', ['run', '-c', 'Release', '--project', 'Specs/Specs.csproj'], app);
            run('npm', ['ci', '--no-audit', '--no-fund'], app);
            run(join(app, 'node_modules/.bin/tsc'), ['--noEmit'], app);
        } finally {
            rmSync(directory, { recursive: true, force: true });
        }
    });
});
