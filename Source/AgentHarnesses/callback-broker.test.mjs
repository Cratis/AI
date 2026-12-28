// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createServer, request } from 'node:http';
import { createServer as createTcpServer } from 'node:net';
import { spawn } from 'node:child_process';
import { mkdtempSync, rmSync, symlinkSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { once } from 'node:events';
import { fileURLToPath } from 'node:url';

const token = 'fixture-callback-canary';

async function upstream(t, handler) {
    const server = createServer(handler);
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    t.after(() => { server.closeAllConnections(); server.close(); });
    return `http://127.0.0.1:${server.address().port}`;
}

async function broker(t, routes, script = fileURLToPath(new URL('./callback-broker.mjs', import.meta.url))) {
    // Started as entrypoint.sh starts it: that flag is part of what keeps the token inside.
    const child = spawn(process.execPath, ['--disable-sigusr1', script], { stdio: ['pipe', 'pipe', 'pipe'] });
    t.after(() => child.kill());
    child.stdin.end(JSON.stringify({ token, routes }));
    const [port] = await once(child.stdout, 'data');
    return Object.assign(new String(`http://127.0.0.1:${String(port).trim()}`), { child });
}

test('a listed route is forwarded with the token, and the caller neither sends nor sees one', async t => {
    const seen = [];
    const url = await upstream(t, async (request, response) => {
        let body = '';
        for await (const chunk of request) body += chunk;
        seen.push({ method: request.method, url: request.url, authorization: request.headers.authorization, session: request.headers['mcp-session-id'], body });
        response.writeHead(202, { 'mcp-session-id': 'session' }).end('accepted');
    });
    const address = await broker(t, { '/progress': `${url}/api/work/42/progress` });
    const response = await fetch(`${address}/progress`, { method: 'POST', body: '{"note":"x"}', headers: { Authorization: 'Bearer forged', 'mcp-session-id': 'session' } });
    assert.equal(response.status, 202);
    assert.equal(await response.text(), 'accepted');
    assert.equal(response.headers.get('mcp-session-id'), 'session');
    assert.ok(![...response.headers].flat().some(value => value.includes(token)));
    assert.deepEqual(seen, [{ method: 'POST', url: '/api/work/42/progress', authorization: `Bearer ${token}`, session: 'session', body: '{"note":"x"}' }]);
});

test('no other route is reachable, however it is written', async t => {
    let requests = 0;
    const url = await upstream(t, (_, response) => { requests++; response.end(); });
    const address = await broker(t, { '/progress': `${url}/api/work/42/progress` });
    for (const path of ['/', '/push-token', '/callback', '/progress/../push-token', '/progress/%2e%2e/push-token', '/progress?repository=x', '//progress', '/api/work/42/push-token']) {
        const { status } = await raw(address, path);
        assert.equal(status, 404, path);
    }
    assert.equal(requests, 0);
});

test('an event stream arrives as it is sent, and an unreachable product is a plain failure', async t => {
    const url = await upstream(t, (_, response) => { response.writeHead(200, { 'content-type': 'text/event-stream' }); response.write('data: first\n\n'); });
    const address = await broker(t, { '/direct-tools': `${url}/mcp`, '/progress': 'http://127.0.0.1:1/progress' });
    const response = await fetch(`${address}/direct-tools`);
    const { value } = await response.body.getReader().read();
    assert.equal(Buffer.from(value).toString(), 'data: first\n\n');
    assert.equal((await fetch(`${address}/progress`, { method: 'POST' })).status, 502);
});

test('a body cannot smuggle a second request behind the token', async t => {
    const connections = [];
    const server = createTcpServer(socket => {
        const index = connections.push('') - 1;
        socket.on('error', () => {});
        socket.on('data', data => {
            connections[index] += data;
            if (connections[index].includes('\r\n\r\n')) socket.write('HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: keep-alive\r\n\r\n');
        });
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    t.after(() => server.close());
    const url = `http://127.0.0.1:${server.address().port}`;
    const address = await broker(t, { '/progress': `${url}/progress`, '/direct-tools': `${url}/mcp` });
    const smuggled = 'POST /push-token HTTP/1.1\r\nX: ';
    for (const [method, path] of [['DELETE', '/direct-tools'], ['GET', '/direct-tools'], ['POST', '/progress']]) {
        await raw(address, path, { method, headers: { 'transfer-encoding': 'chunked' }, body: smuggled });
        await raw(address, '/progress', { method: 'POST' });
    }
    assert.equal(connections.length, 6);
    for (const connection of connections) {
        assert.equal(connection.match(/authorization: /gi).length, 1);
        // Whatever carries the body says so, so the product never reads it as a request of its own.
        if (connection.includes('push-token')) assert.match(connection, /transfer-encoding: chunked/i);
    }
});

test('only the methods and headers the tools use are forwarded', async t => {
    const seen = [];
    const url = await upstream(t, (request, response) => { seen.push(Object.keys(request.headers)); response.end(); });
    const address = await broker(t, { '/progress': url, '/direct-tools': url });
    for (const [method, path] of [['TRACE', '/direct-tools'], ['PUT', '/direct-tools'], ['GET', '/progress'], ['DELETE', '/progress']]) {
        assert.equal((await raw(address, path, { method })).status, 405, `${method} ${path}`);
    }
    assert.equal(seen.length, 0);
    await raw(address, '/progress', { method: 'POST', headers: { 'x-original-url': '/push-token', 'x-http-method-override': 'DELETE', 'content-type': 'application/json' } });
    assert.ok(!seen[0].some(name => name.startsWith('x-')) && seen[0].includes('content-type'));
});

test('a debugger cannot be opened in it with a signal', async t => {
    const url = await upstream(t, (_, response) => response.end());
    const address = await broker(t, { '/progress': url });
    let output = '';
    address.child.stderr.on('data', data => { output += data; });
    address.child.kill('SIGUSR1');
    await new Promise(resolve => setTimeout(resolve, 500));
    assert.doesNotMatch(output, /Debugger/);
    assert.equal((await raw(address, '/progress', { method: 'POST' })).status, 200);
});

// fetch normalizes a path before it sends it; a hostile caller does not.
async function raw(address, path, { method = 'GET', headers = {}, body } = {}) {
    const { hostname, port } = new URL(address);
    return await new Promise((resolve, reject) => {
        request({ hostname, port, path, method, headers, agent: false }, response => { response.resume(); resolve({ status: response.statusCode }); }).on('error', reject).end(body);
    });
}

test('the broker starts through a symbolic link', { timeout: 10_000 }, async t => {
    const folder = mkdtempSync(join(tmpdir(), 'broker-link-'));
    t.after(() => rmSync(folder, { recursive: true, force: true }));
    symlinkSync(import.meta.dirname, join(folder, 'link'));
    const address = await broker(t, { '/progress': 'http://127.0.0.1:1/progress' }, join(folder, 'link', 'callback-broker.mjs'));
    assert.equal((await fetch(`${address}/other`)).status, 404);
});
