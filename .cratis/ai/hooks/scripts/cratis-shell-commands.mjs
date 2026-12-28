// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

// A deliberately bounded shell-text guard, not a shell interpreter. Quotes and escaped spaces are
// preserved; separators are recognized only outside quotes. Variables, aliases and script files
// are outside this guard's scope. Dynamic values of guarded options fail closed.
//
// `live` repeats `words` with the substitution characters of single-quoted and escaped text masked, because the shell
// runs no substitution written there.
const mask = char => /[`$()]/.test(char) ? '\0' : char;

export function commands(text) {
    const result = [];
    let words = [], live = [], writes = [], word = '', liveWord = '', started = false, quote = '', redirect;
    const heredocs = [];
    const endWord = () => {
        if (started) {
            if (redirect?.heredoc) heredocs.push({ delimiter: word, tabs: redirect.tabs });
            else if (redirect?.write && !(redirect.duplicate && /^(?:\d+|-)$/.test(word))) writes.push(word);
            else if (!redirect) { words.push(word); live.push(liveWord); }
            redirect = undefined;
        }
        word = ''; liveWord = ''; started = false;
    };
    const endCommand = () => {
        endWord();
        if (words.length || writes.length) result.push({ words, live, writes });
        words = []; live = []; writes = [];
    };
    for (let index = 0; index < text.length; index++) {
        const char = text[index];
        if (char === '\\' && quote !== "'") {
            const next = text[++index];
            if (next && next !== '\n') { word += next; liveWord += mask(next); started = true; }
        } else if (quote) {
            if (char === quote) quote = ''; else { word += char; liveWord += quote === "'" ? mask(char) : char; }
        } else if (char === '#' && !started) {
            // Quotes inside comments have no shell meaning.
            while (index + 1 < text.length && text[index + 1] !== '\n') index++;
        } else if (char === '"' || char === "'") { quote = char; started = true;
        } else if (char === '<' || char === '>') {
            // A numeric word touching a redirect is a file descriptor, not an argument.
            if (started && /^\d+$/.test(word)) { word = ''; liveWord = ''; started = false; }
            endWord();
            const operator = /^(?:<<<|<<-|<<|>>|<>|>&|<&|>\||[<>])/.exec(text.slice(index))[0];
            redirect = { heredoc: operator === '<<' || operator === '<<-', tabs: operator === '<<-', duplicate: operator === '>&', write: operator.startsWith('>') || operator === '<>' };
            index += operator.length - 1;
        } else if (/[;&|\n]/.test(char)) {
            endCommand();
            if (char === '\n') {
                // Here-document payloads are data; do not tokenize their quotes or gh examples.
                for (const { delimiter, tabs } of heredocs.splice(0)) {
                    let found = false;
                    while (index + 1 < text.length) {
                        const start = index + 1;
                        const end = text.indexOf('\n', start);
                        const line = text.slice(start, end < 0 ? text.length : end);
                        index = end < 0 ? text.length - 1 : end;
                        if ((tabs ? line.replace(/^\t+/, '') : line) === delimiter) { found = true; break; }
                    }
                    if (!found) throw new Error('Unclosed heredoc in pull-request command; write the body file first in a separate command.');
                }
            }
        } else if (/\s/.test(char)) endWord();
        else { word += char; liveWord += char; started = true; }
    }
    if (quote) throw new Error('Unclosed quote in pull-request command; use a simple gh command with --body-file.');
    endCommand();
    return result;
}

export function executableWords(words) {
    const result = [...words];
    let environmentRepository = process.env.GH_REPO;
    while (result.length) {
        if (/^[A-Za-z_][A-Za-z_0-9]*=/.test(result[0])) {
            if (result[0].startsWith('GH_REPO=')) environmentRepository = result[0].slice('GH_REPO='.length);
            result.shift();
        } else if (['rtk', 'env', 'command', '--'].includes(result[0])) result.shift();
        else break;
    }
    return { words: result, environmentRepository };
}
