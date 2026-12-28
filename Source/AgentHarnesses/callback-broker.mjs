#!/usr/bin/env node
// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
//
// Holds the per-run callback token on behalf of the agent's own tools. The agent runs as the same
// user as everything else in the container, so a token in a file its MCP servers read is a token it
// can read - and that token also buys a push credential and reports the run's outcome. The tools talk
// to this process on the loopback interface instead, without a credential, and it adds the token to
// the few routes the agent is meant to use and refuses every other.
//
// Run with `--disable-sigusr1`: that signal otherwise opens Node's debugger on the loopback interface,
// and the agent may signal any process of its own user.
//
// Reads `{"token": "...", "routes": {"/name": "https://..."}}` from stdin, so nothing secret is in its
// arguments, environment or a file, and prints the port it listens on.

import { realpathSync } from 'node:fs';
import { createServer, request as httpRequest } from 'node:http';
import { request as httpsRequest } from 'node:https';
import { pipeline } from 'node:stream';
import { text } from 'node:stream/consumers';
import { pathToFileURL } from 'node:url';

// What the tools' own MCP transport and progress call send; nothing else of a request is passed on.
const requestHeaders = ['accept', 'content-type', 'content-length', 'mcp-session-id', 'mcp-protocol-version', 'last-event-id'];
const methods = { '/progress': ['POST'] };
const anyToolMethod = ['GET', 'POST', 'DELETE'];
const hopByHop = new Set(['connection', 'keep-alive', 'proxy-authenticate', 'proxy-authorization', 'te', 'trailer', 'transfer-encoding', 'upgrade']);
const endToEnd = headers => Object.fromEntries(Object.entries(headers).filter(([name]) => !hopByHop.has(name)));

/**
 * Creates the broker, not yet listening.
 * @param {{ token: string, routes: Record<string, string> }} configuration The token and the exact paths it may be used on.
 * @returns {import('node:http').Server}
 */
export function createBroker({ token, routes }) {
    const targets = new Map(Object.entries(routes).map(([path, url]) => [path, new URL(url)]));
    return createServer((incoming, outgoing) => {
        // Compared as written: nothing is decoded, normalized or appended to the target.
        const target = targets.get(incoming.url);
        if (!target) {
            incoming.resume();
            outgoing.writeHead(404).end();
            return;
        }

        if (!(methods[incoming.url] ?? anyToolMethod).includes(incoming.method)) {
            incoming.resume();
            outgoing.writeHead(405).end();
            return;
        }

        const headers = Object.fromEntries(requestHeaders.filter(name => name in incoming.headers).map(name => [name, incoming.headers[name]]));
        // Node writes the body of a GET or DELETE without saying how long it is unless told to, and on a
        // connection that is used again its rest would be read as a request of its own, token included.
        if (incoming.headers['transfer-encoding']) headers['transfer-encoding'] = 'chunked';
        const send = target.protocol === 'https:' ? httpsRequest : httpRequest;
        const upstream = send(target, { method: incoming.method, agent: false, headers: { ...headers, authorization: `Bearer ${token}` } }, response => {
            outgoing.writeHead(response.statusCode, endToEnd(response.headers));
            // An event stream may stay silent for a long time; its client must still see it open.
            outgoing.flushHeaders();
            pipeline(response, outgoing, () => {});
        });
        upstream.on('error', () => {
            if (outgoing.headersSent) outgoing.destroy();
            else outgoing.writeHead(502).end();
        });
        outgoing.on('close', () => upstream.destroy());
        incoming.pipe(upstream);
    });
}

// import.meta.url has symbolic links resolved and argv[1] does not, so compare the real paths.
if (process.argv[1] && import.meta.url === pathToFileURL(realpathSync(process.argv[1])).href) {
    const server = createBroker(JSON.parse(await text(process.stdin)));
    // A tool call and an open event stream may both outlast the defaults meant for public servers.
    server.requestTimeout = 0;
    server.listen(0, '127.0.0.1', () => process.stdout.write(`${server.address().port}\n`));
}
