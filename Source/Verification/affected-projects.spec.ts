// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, existsSync, mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import test from 'node:test';

const scripts = resolve(import.meta.dirname, '../../.cratis/ai/hooks/scripts');
const specs = '<PackageReference Include="xunit.v3.mtp-off" />';

// Core <- Feature <- Feature.Specs and Containers.Specs; Other stands alone. Only the graph knows that Feature uses Core.
const files = {
    'Repo.slnx': '<Solution />',
    'Source/Core/Core.csproj': '<Project />',
    'Source/Core/Thing.cs': 'class Thing;',
    'Source/Feature/Feature.csproj': '<Project />',
    'Source/Feature.Specs/Feature.Specs.csproj': `<Project>${specs}<ProjectReference Include="..\\Feature\\Feature.csproj" /></Project>`,
    'Source/Containers.Specs/Containers.Specs.csproj': `<Project>${specs}<PackageReference Include="Testcontainers.MongoDb" /><ProjectReference Include="../Feature/Feature.csproj" /></Project>`,
    'Source/Other/Other.csproj': '<Project><Compile Include="../Shared/**/*.cs" /></Project>',
    'Source/Shared/Shared.cs': 'class Shared;',
};
const projects = Object.keys(files).filter(file => file.endsWith('.csproj'));

type Options = { committed?: Record<string, string>; graph?: boolean; unlisted?: Record<string, string[]>; buildArguments?: string[]; delivery?: boolean; arguments_?: string[] };

function run(script: 'build' | 'specs', changed: Record<string, string>, options: Options = {}) {
    const root = realpathSync(mkdtempSync(join(tmpdir(), 'affected-projects-')));
    const log = join(root, '.git', 'calls.jsonl');
    const write = (contents: Record<string, string>) => {
        for (const [name, content] of Object.entries(contents)) {
            mkdirSync(dirname(join(root, name)), { recursive: true });
            writeFileSync(join(root, name), content);
        }
    };
    const git = (...arguments_: string[]) => assert.equal(spawnSync('git', ['-c', 'user.name=Spec', '-c', 'user.email=spec@example.com', '-c', 'commit.gpgsign=false', ...arguments_], { cwd: root }).status, 0);
    try {
        write({ ...files, ...options.committed });
        git('init', '-q', '-b', 'main');
        git('add', '-A');
        git('commit', '-qm', 'start');
        write(changed);
        if (options.delivery) { git('add', '-A'); git('commit', '-qm', 'work'); }
        const absolute = (path: string) => join(root, path);
        const graph = { projects: Object.fromEntries(projects.map(project => [absolute(project), { restore: { frameworks: { 'net10.0': {
            projectReferences: project.endsWith('/Feature.csproj') ? { [absolute('Source/Core/Core.csproj')]: {} } : {},
        } } } }])) };
        for (const [project, used] of Object.entries(options.unlisted ?? {})) graph.projects[absolute(project)] = { restore: { frameworks: { 'net10.0': { projectReferences: Object.fromEntries(used.map(path => [absolute(path), {}])) } } } };
        const bin = join(root, '.git', 'bin');
        mkdirSync(bin);
        writeFileSync(join(bin, 'dotnet'), `#!${process.execPath}
const fs = require('node:fs'); const path = require('node:path'); const args = process.argv.slice(2);
const record = call => fs.appendFileSync(${JSON.stringify(log)}, JSON.stringify(call) + '\\n');
const output = args.find(arg => arg.startsWith('-p:RestoreGraphOutputPath='));
if (args[0] === 'sln') console.log(${JSON.stringify(projects.join('\n'))});
else if (output) { record({ graph: args.find(arg => arg.startsWith('-p:Configuration=')) }); if (${options.graph === false}) process.exit(1); fs.writeFileSync(output.split('=')[1], ${JSON.stringify(JSON.stringify(graph))}); }
else if (args[0] === 'msbuild') {
    const name = path.basename(args[1], '.csproj'); const test = name.endsWith('.Specs');
    console.log(JSON.stringify({ Properties: { IsTestProject: String(test), OutputType: test ? 'Exe' : 'Library', TargetFramework: 'net10.0', TargetPath: __filename + '.' + name + '.dll' }, Items: { PackageReference: test ? [{ Identity: 'xunit.v3.mtp-off' }] : [] } }));
}
else if (args[0] === 'build') { const filter = args[1].endsWith('.slnf') ? JSON.parse(fs.readFileSync(args[1], 'utf8')).solution : undefined;
    record({ build: filter?.projects ?? 'everything', solution: filter && path.resolve(path.dirname(args[1]), filter.path), arguments: args.slice(filter ? 2 : 1) }); }
else { record({ suite: path.basename(args[0]).replace(/^dotnet\\.|\\.dll$/g, '') }); fs.writeFileSync(args[args.indexOf('-trx') + 1], '<Counters total="1" passed="1" failed="0" />'); }
`);
        chmodSync(join(bin, 'dotnet'), 0o755);
        for (const project of projects.filter(name => name.endsWith('.Specs.csproj'))) writeFileSync(join(bin, `dotnet.${project.split('/').pop()!.replace('.csproj', '.dll')}`), '');
        const command = script === 'build'
            ? ['node', join(scripts, 'cratis-build-affected.mjs'), ...(options.buildArguments ?? ['--configuration', 'Release', '-p:Extra='])]
            : ['bash', join(scripts, 'cratis-run-specs.sh'), '--no-build', ...(options.arguments_ ?? [])];
        const env = { ...process.env, PATH: `${bin}:${process.env.PATH}`, CRATIS_GATE_DELIVERY_BASE: options.delivery ? 'HEAD~1' : '' };
        const result = spawnSync(command[0], command.slice(1), { cwd: root, encoding: 'utf8', env });
        const text = result.stdout + result.stderr;
        assert.equal(result.status, 0, text);
        const calls = existsSync(log) ? readFileSync(log, 'utf8').trim().split('\n').map(line => JSON.parse(line)) : [];
        const built = calls.find(call => call.build);
        return { root, text, built: built?.build, build: built, suites: calls.map(call => call.suite).filter(Boolean), graph: calls.find(call => call.graph)?.graph };
    } finally { rmSync(root, { recursive: true, force: true }); }
}

const shipped = projects.filter(project => !project.includes('Containers'));
const dependentsOfFeature = ['Source/Feature/Feature.csproj', 'Source/Feature.Specs/Feature.Specs.csproj'];

test('a build covers the changed project and everything that references it, with the arguments it was given', () => {
    const { build, root } = run('build', { 'Source/Core/Thing.cs': 'class Changed;' });
    assert.deepEqual(build, { build: ['Source/Core/Core.csproj', ...dependentsOfFeature], solution: join(root, 'Repo.slnx'), arguments: ['--configuration', 'Release', '-p:Extra='] });
});

test('committed work counts when a branch is verified for delivery', () =>
    assert.deepEqual(run('build', { 'Source/Feature/New.cs': 'class New;' }, { delivery: true }).built, dependentsOfFeature));

test('a file one project links from outside its folder affects that project', () =>
    assert.deepEqual(run('build', { 'Source/Shared/Shared.cs': 'class Changed;' }).built, ['Source/Other/Other.csproj']));

test('a build file reaches the projects below it and what references them', () =>
    assert.deepEqual(run('build', { 'Source/Feature/Directory.Build.props': '<Project />' }).built, dependentsOfFeature));

test('a project the solution does not list still passes the change on', () => {
    const between = 'Source/Between/Between.csproj';
    const { built } = run('build', { 'Source/Feature/New.cs': 'class New;' }, {
        committed: { [between]: '<Project />', 'Source/Other/Other.csproj': '<Project><ProjectReference Include="../Between/Between.csproj" /></Project>' },
        unlisted: { [between]: ['Source/Feature/Feature.csproj'] },
    });
    assert.ok(built.includes('Source/Other/Other.csproj'), String(built));
});

test('a file or project named through a property is recognized', () => {
    const linked = run('build', { 'Source/Feature/New.cs': 'class New;' }, { committed: { 'Source/Other/Other.csproj': '<Project><Compile Include="$(SolutionDir)Source/Feature/New.cs" /></Project>' } });
    assert.ok(linked.built.includes('Source/Other/Other.csproj'), String(linked.built));
    const referenced = run('build', { 'Source/Feature/New.cs': 'class New;' }, { committed: { 'Source/Other/Other.csproj': '<Project><ProjectReference Include="$(RepoRoot)Source\\Feature\\Feature.csproj" ReferenceOutputAssembly="false" /></Project>' } });
    assert.ok(referenced.built.includes('Source/Other/Other.csproj'), String(referenced.built));
});

test('what a Directory.Build file links or references counts for the projects below it', () => {
    const other = (props: string) => run('build', { 'Source/Feature/New.cs': 'class New;' }, { committed: { 'Source/Other/Directory.Build.props': `<Project>${props}</Project>` } }).built;
    const expected = [...dependentsOfFeature, 'Source/Other/Other.csproj'];
    assert.deepEqual(other('<ProjectReference Include="$(MSBuildThisFileDirectory)../Feature/Feature.csproj" />'), expected);
    assert.deepEqual(other('<Compile Include="$(MSBuildThisFileDirectory)../Feature/New.cs" />'), expected);
});

test('Markdown inside a project counts, and outside every project it does not', () => {
    assert.deepEqual(run('build', { 'Source/Other/Prompt.md': 'x', 'README.md': 'x' }).built, ['Source/Other/Other.csproj']);
});

for (const [arguments_, expected] of [[['-c', 'Release'], 'Release'], [['--configuration=Release'], 'Release'], [['-p:Configuration=Release'], 'Release'], [['-p:Extra=1'], 'Debug']] as const) {
    test(`the graph is read for the configuration of ${arguments_.join(' ')}`, () =>
        assert.equal(run('build', { 'Source/Core/Thing.cs': 'class Changed;' }, { buildArguments: [...arguments_] }).graph, `-p:Configuration=${expected}`));
}

const core = { 'Source/Core/Thing.cs': 'class Changed;' };
for (const [reason, changed, options] of [
    ['a build file another project may import', { 'Source/Core/Core.targets': '<Project />' }, {}],
    ['a file no project holds that may be part of a build', { ...core, 'stylecop.json': '{}' }, {}],
    ['a submodule or other path without a known kind', { ...core, 'Submodules/Fundamentals': 'x' }, {}],
    ['a file a shared build file links', core, { committed: { 'Source/Shared.props': '<Project><Compile Include="$(MSBuildThisFileDirectory)Core/Thing.cs" /></Project>' } }],
    ['a project a shared build file references', core, { committed: { 'Shared.props': '<Project><ProjectReference Include="$(MSBuildThisFileDirectory)Source/Core/Core.csproj" /></Project>' } }],
    ['a response file with arguments for the build', core, { committed: { 'Directory.Build.rsp': '-warnaserror' } }],
    ['a build file at the root', { 'Directory.Packages.props': '<Project />' }, {}],
    ['analyzer settings at the root', { ...core, '.globalconfig': 'is_global = true' }, {}],
    ['the solution', { 'Repo.slnx': '<Solution></Solution>' }, {}],
    ['source no project holds', { 'Source/Loose.cs': 'class Loose;' }, {}],
    ['a project graph that cannot be read', { 'Source/Core/Thing.cs': 'class Changed;' }, { graph: false }],
] as [string, Record<string, string>, Options][]) {
    test(`everything is built for ${reason}`, () => {
        const { built, text } = run('build', changed, options);
        assert.deepEqual(built === 'everything' ? shipped : built, shipped, text);
        assert.match(text, /cratis-build-affected: building /);
    });
}

test('specs run for the affected projects, and those that start containers are reported as left to CI', () => {
    const { suites, text } = run('specs', { 'Source/Core/Thing.cs': 'class Changed;' });
    assert.deepEqual(suites, ['Feature.Specs']);
    assert.match(text, /LEFT TO CI .*Containers\.Specs\.csproj/);
});

test('specs of projects the change cannot reach do not run', () => {
    const { suites, text } = run('specs', { 'Source/Other/New.cs': 'class New;' });
    assert.deepEqual(suites, []);
    assert.doesNotMatch(text, /LEFT TO CI/);
});

const feature = 'Source/Feature.Specs/Feature.Specs.csproj';
const containers = 'Source/Containers.Specs/Containers.Specs.csproj';
const referencing = (content: string) => `<Project>${specs}${content}<ProjectReference Include="../Feature/Feature.csproj" /></Project>`;
for (const [how, committed, expected] of [
    ['a project states it', { [feature]: referencing('<CratisContainerSpecs>true</CratisContainerSpecs>'), [containers]: referencing('<PackageReference Include="Testcontainers" /><CratisContainerSpecs>false</CratisContainerSpecs>') }, ['Containers.Specs']],
    ['a shared build file states it', { 'Source/Feature.Specs/Directory.Build.props': '<Project><CratisContainerSpecs>true</CratisContainerSpecs></Project>' }, []],
    ['a package is named after another product', { [feature]: referencing('<PackageReference Include="AzureKeyVaultEmulator.TestContainers" />') }, []],
    ['a shared build file brings the integration harness', { 'Source/Feature.Specs/Directory.Build.props': '<Project><ProjectReference Include="$(MSBuildThisFileDirectory)../XUnit.Integration.v3/XUnit.Integration.v3.csproj" /></Project>' }, []],
    ['a shared build file brings only the package', { 'Source/Directory.Build.props': '<Project><PackageReference Include="Testcontainers" /></Project>' }, ['Feature.Specs']],
] as [string, Record<string, string>, string[]][]) {
    test(`specs that start containers are recognized when ${how}`, () =>
        assert.deepEqual(run('specs', { 'Source/Core/Thing.cs': 'class Changed;' }, { committed }).suites, expected));
}

test('a change only in specs that start containers builds nothing, and says so', () => {
    const { built, text } = run('build', { 'Source/Containers.Specs/New.cs': 'class New;' });
    assert.equal(built, undefined);
    assert.match(text, /leaving to CI .*Containers\.Specs[^]*affects only projects left to CI/);
});

test('a shipped library that uses containers is built', () => {
    const { built } = run('build', { 'Source/Other/New.cs': 'class New;' }, { committed: { 'Source/Other/Other.csproj': '<Project><PackageReference Include="Testcontainers" /></Project>' } });
    assert.deepEqual(built, ['Source/Other/Other.csproj']);
});

test('a project that states it is always affected runs for an unrelated change, and the others are named', () => {
    const { suites, text } = run('specs', { 'Source/Other/New.cs': 'class New;' }, { committed: { [feature]: referencing('<CratisAlwaysAffected>true</CratisAlwaysAffected>') } });
    assert.deepEqual(suites, ['Feature.Specs']);
    assert.match(text, /NOT AFFECTED Source\/Core\/Core\.csproj, Source\/Feature\/Feature\.csproj, .*Containers\.Specs/);
});

test('naming a project runs its specs, containers included', () =>
    assert.deepEqual(run('specs', {}, { arguments_: ['--project', 'Source/Containers.Specs/Containers.Specs.csproj'] }).suites, ['Containers.Specs']));
