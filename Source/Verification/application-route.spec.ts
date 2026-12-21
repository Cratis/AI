// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, extname, isAbsolute, join, relative } from 'node:path';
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
 * cl100k tokens (`gpt-tokenizer` 4.1.2) at the time of writing: card 2,746; route 7,936; five-to-six-slice set 37,353 (the route plus eight more SKILL.md files, build-application skipped).
 */
const cardCeilingBytes = 11_500;
const routeCeilingBytes = 36_300;
const sliceSetCeilingBytes = 170_800;
const fileCeilingChars = 20_000;
const referenceCeilingChars = 10_000;

/**
 * The C# and TypeScript references of the skills a C# + React slice reaches, listed explicitly so a new oversized file fails here.
 * Node-server, other-language and unrelated references are not listed. The route card itself is excluded: it is read whole
 * as the default path and is held to its own byte ceiling (`cardCeilingBytes`) and compiled above, so splitting it would
 * defeat its purpose.
 */
const routeReferences: Record<string, string[]> = {
    'cratis-arc-expose-query': ['csharp.md', 'csharp-declare.md', 'csharp-route-options.md', 'csharp-observable.md', 'csharp-live-guards.md', 'csharp-filters.md'],
    'cratis-arc-declare-command': ['csharp.md', 'csharp-handle.md', 'csharp-return.md', 'csharp-state.md', 'csharp-state-failures.md', 'csharp-pipeline.md', 'csharp-chronicle.md', 'csharp-chronicle-events.md', 'csharp-chronicle-streams.md', 'csharp-chronicle-record.md'],
    'cratis-platform-deliver-slice': ['csharp.md', 'csharp-structure.md', 'csharp-reactions.md', 'csharp-reactions-time.md', 'csharp-verify.md'],
    'cratis-chronicle-protect-decision': ['csharp.md', 'csharp-decision.md', 'csharp-decision-scope.md', 'csharp-decision-wiring.md', 'csharp-scopes.md', 'csharp-scopes-result.md', 'csharp-standalone.md', 'csharp-standalone-owner.md'],
    'cratis-chronicle-project-view': ['csharp.md', 'csharp-registration.md', 'csharp-storage.md', 'csharp-model-bound.md', 'csharp-model-bound-shapes.md', 'csharp-fluent.md', 'csharp-fluent-shapes.md', 'csharp-reading.md', 'csharp-reading-operate.md'],
    'cratis-platform-start-application': ['csharp.md', 'csharp-template.md', 'csharp-run.md', 'csharp-topology.md'],
    'cratis-arc-react-bind-slice': ['typescript.md', 'typescript-host.md', 'typescript-host-requests.md', 'typescript-host-context.md', 'typescript-commands.md', 'typescript-commands-scope.md', 'typescript-queries.md', 'typescript-queries-streams.md', 'typescript-identity.md', 'typescript-identity-proxy.md'],
    'cratis-components-submit-form': ['typescript.md', 'typescript-commandform.md', 'typescript-commandform-extend.md', 'typescript-fields.md', 'typescript-fields-custom.md', 'typescript-commanddialog.md', 'typescript-commanddialog-layout.md'],
    'cratis-components-display-list': ['typescript.md', 'typescript-query.md']
};

/** The complete files the card writes, each opened by a path comment; the set the card must carry, by extension's language. */
const expectedCardFiles: Record<string, string> = {
    'Workshops/WorkshopId.cs': 'csharp',
    'Workshops/Registration/RegisterWorkshop.cs': 'csharp',
    'Workshops/Booking/BookSeat.cs': 'csharp',
    'Workshops/Listing/Workshop.cs': 'csharp',
    'Specs/Specs.csproj': 'xml',
    'Specs/when_booking_a_seat_with_one_free.cs': 'csharp',
    'Specs/when_booking_a_seat_in_a_full_workshop.cs': 'csharp',
    'Workshops/Registration/RegisterWorkshopDialog.tsx': 'tsx',
    'Workshops/Workshops.tsx': 'tsx'
};
const languageOf: Record<string, string> = { '.cs': 'csharp', '.tsx': 'tsx', '.csproj': 'xml' };

/** The released versions the example compiles against: the compatibility rows, plus the two test-host packages they do not list. */
function pinned() {
        const compatibility = readFileSync(join(repositoryRoot, 'Documentation/compatibility.md'), 'utf8');
        const row = (name: string) => new RegExp(`^\\| ${name} \\| (\\d+\\.\\d+\\.\\d+) \\|`, 'm').exec(compatibility)?.[1] ?? assert.fail(`${name} row missing.`);
        const [arc, chronicle, components, fundamentals, specifications] = ['Arc', 'Chronicle', 'Components', 'Fundamentals', 'Specifications'].map(row);
        const xunit = /`xunit\.v3` (\d+\.\d+\.\d+)/.exec(compatibility)?.[1] ?? assert.fail('xunit.v3 pin missing.');
    const pins: Record<string, string> = {
            Cratis: arc, 'Cratis.Arc.MongoDB': arc, 'Cratis.Arc.Chronicle.Testing': arc, 'Cratis.Chronicle': chronicle, 'Cratis.Fundamentals': fundamentals,
            'Cratis.Specifications.XUnit.v3': specifications, 'xunit.v3': xunit, 'Microsoft.NET.Test.Sdk': '18.12.0', 'xunit.runner.visualstudio': '4.0.1'
    };
    return { arc, components, fundamentals, pins };
}

function cardFiles(): { path: string; source: string }[] {
    const matches = [...readFileSync(card, 'utf8').matchAll(/^```(csharp|tsx|xml)\n((?:\/\/|<!--) (\S+?)(?: -->)?\n[\s\S]*?)^```/gm)];
    return matches.map(([, language, source, path]) => {
        assert.ok(!isAbsolute(path) && !relative('app', join('app', path)).startsWith('..'), `Card path ${path} must stay inside the application.`);
        assert.equal(language, languageOf[extname(path)], `Card path ${path} has the wrong fence language.`);
        return { path, source };
    });
}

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

    it('keeps every C# reference of the route skills within 10,000 characters', () => {
        for (const [skill, names] of Object.entries(routeReferences)) {
            for (const name of names) {
                const path = join(skills, skill, 'references', name);
                assert.ok(existsSync(path), `${skill}/references/${name} is missing.`);
                const length = readFileSync(path, 'utf8').length;
                assert.ok(length <= referenceCeilingChars, `${skill}/references/${name} is ${length} characters; split it by task (ceiling ${referenceCeilingChars}).`);
            }
        }
    });

    it('is reached from the rules and from the skills that start a slice', () => {
        assert.match(readFileSync(join(rules, 'general.md'), 'utf8'), /`cratis-platform-deliver-slice`/);
        for (const skill of ['cratis-platform-deliver-slice', 'cratis-platform-build-application']) {
            assert.match(readFileSync(join(skills, skill, 'SKILL.md'), 'utf8'), /references\/csharp-application-route\.md/, `${skill} must point at the card.`);
        }
    });

    it('teaches the constructs of a first slice', () => {
        const text = readFileSync(card, 'utf8');
        for (const construct of [/\[Command\]/, /Handle\(/, /CommandValidator</, /\[Passive, ReadModel\]/, /\[EventType\]/, /\[Count</, /\.Observe\(\)/, /Slice<BookSeat>/, /ShouldBeRejected/, /ShouldHaveAppendedEventsInOrder/, /<DataPage</, /queryArguments=/, /<CommandDialog</, /validationResults/, /dotnet build/, /35000\/health/, /curl /]) {
            assert.match(text, construct, `The card must teach ${construct}.`);
        }
    });

    it('carries exactly the files of the slice, each once', () => {
        const paths = cardFiles().map(file => file.path);
        assert.deepEqual([...paths].sort(), Object.keys(expectedCardFiles).sort());
        for (const [path, language] of Object.entries(expectedCardFiles)) assert.equal(languageOf[extname(path)], language);
    });

    it('pins the example to the compatibility rows', () => {
        const { arc, components, fundamentals, pins } = pinned();
        let checked = 0;
        for (const [, name, version] of readFileSync(join(scaffold, 'CratisApp.csproj'), 'utf8').matchAll(/<PackageReference Include="([^"]+)" Version="([^"]+)"/g)) {
            if (name in pins) { assert.equal(version, pins[name], `${name} in CratisApp.csproj`); checked++; }
        }
        const specs = cardFiles().find(file => file.path === 'Specs/Specs.csproj')?.source ?? '';
        for (const [, name] of specs.matchAll(/<PackageReference Include="([^"]+)"/g)) assert.ok(name in pins, `Specs package ${name} has no pinned version.`);
        assert.ok(checked >= 4, 'The example must pin Arc, Chronicle, Fundamentals and Specifications packages.');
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
        const files = cardFiles();
        assert.equal(files.length, Object.keys(expectedCardFiles).length, 'The card must carry the complete slice.');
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
                writeFileSync(target, source.replace(/(<PackageReference Include=")([^"]+)(" Version=")\*"/g, (_, a, name, b) => `${a}${name}${b}${pinned().pins[name]}"`));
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
