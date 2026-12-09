#!/usr/bin/env bash
# PreToolUse — deny explicit credential output, not possible runtime expansions.
set -euo pipefail

# shellcheck source=SCRIPTDIR/hook-lib.sh
. "$(dirname "${BASH_SOURCE[0]}")/hook-lib.sh"

[ "${CRATIS_HOOKS_ALLOW_SECRET_READS:-0}" = 1 ] && exit 0
input="$(hook_read_stdin)"
[ -n "$input" ] || exit 0
command_text="$(jq -ers 'if length == 1 then .[0].tool_input.command | strings else empty end' 2>/dev/null <<<"$input")" || exit 0
[ -n "$command_text" ] || exit 0

# Skip the lexer for obviously unrelated commands. Overmatching here has no effect on the verdict.
continuation=$'\\\n'
probe="${command_text//"$continuation"/}"
probe="${probe//\"/}"
probe="${probe//\'/}"
probe="${probe//\\/}"
case "$probe" in
    *cat*|*less*|*more*|*head*|*tail*|*bat*|*base64*|*xxd*|*od*|*strings*|*nl*|*tac*|*hexdump*|*fold*|*cp*|*grep*|*rg*|*awk*|*sed*|*env*|*set*|*export*|*docker*|*kubectl*|*op*|*az*|*gh*) ;;
    *) exit 0 ;;
esac

check_command() {
    node - "$command_text" <<'JS'
const { resolve } = require('node:path');
const text = process.argv[2];
const home = process.env.HOME;
const fail = () => { throw new Error('Unsupported shell syntax'); };
const basename = word => word.split('/').at(-1);
const credential = word => {
    const name = basename(word);
    if (name === '.env' || (/^\.env\..+$/.test(name) && !/\.(example|template|sample|dist)$/.test(name))) return true;
    if (/^(\.netrc|\.pgpass|\.git-credentials|secrets\.ya?ml)$/.test(name)) return true;
    if (/\.(pem|key|p12|pfx|jks|keystore)$/.test(name)) return true;
    if (/^\/proc\/[^/]+\/environ$/.test(word)) return true;
    const absolute = word.startsWith('~/') && home ? resolve(home, word.slice(2)) : resolve(word);
    if (!home || !absolute.startsWith(`${home}/`)) return false;
    const homePath = absolute.slice(home.length + 1);
    return (/^\.ssh\/id_[^/]+$/.test(homePath) && !name.endsWith('.pub')) ||
        ['.kube/config', '.docker/config.json'].includes(homePath);
};

// Read shell words without evaluating them. Quoting can form a literal path; an expansion or
// active glob cannot. Substitutions and heredoc bodies are opaque, not commands to classify.
let pos = 0;
const operator = /(?:[0-9]+(?=[<>]))?(?:<<<|<<-|<<|<>|<&|>&|&>>|&>|>>|>\||[<>])|&&|\|\||\|&|[;&|()\n]/y;
function quoted(quote, depth) {
    let value = '';
    let dynamic = false;
    while (pos < text.length) {
        const c = text[pos++];
        if (c === quote) return { value, dynamic };
        if (quote === '"' && c === '\\' && /["\\$`\n]/.test(text[pos] ?? '')) {
            if (text[pos] !== '\n') value += text[pos];
            pos++;
        } else if (quote === '"' && expansion(c, depth)) dynamic = true;
        else value += c;
    }
    fail();
}

function expansion(c, depth) {
    if (depth > 32) fail();
    if (c === '`') {
        while (pos < text.length) {
            const next = text[pos++];
            if (next === '`') return true;
            if (next === '\\') pos++;
        }
        fail();
    }
    if (c !== '$') return false;
    const next = text[pos];
    if ('({['.includes(next ?? '-')) {
        const close = { '(': ')', '{': '}', '[': ']' }[text[pos++]];
        let nesting = 1;
        while (pos < text.length) {
            const part = text[pos++];
            if (part === close && --nesting === 0) return true;
            if (part === next) nesting++;
            else if (part === '\\') pos++;
            else if (part === '"' || part === "'") quoted(part, depth + 1);
            else expansion(part, depth + 1);
        }
        fail();
    }
    return /[\w@*#?$!'-]/.test(next ?? '');
}

function word() {
    let value = '';
    let dynamic = false;
    let plain = true;
    while (pos < text.length && !/[ \t\n;&|<>()]/.test(text[pos])) {
        const c = text[pos++];
        if (c === '"' || c === "'") {
            const part = quoted(c, 0);
            value += part.value;
            dynamic ||= part.dynamic;
            plain = false;
        } else if (c === '\\') {
            if (pos === text.length) fail();
            if (text[pos] !== '\n') value += text[pos];
            pos++;
            plain = false;
        } else if (expansion(c, 0)) {
            dynamic = true;
            value += c;
        } else {
            dynamic ||= '*?[{'.includes(c);
            value += c;
        }
    }
    return { value, dynamic, plain };
}

function* tokens() {
    const heredocs = [];
    while (pos < text.length) {
        if (/[ \t]/.test(text[pos])) { pos++; continue; }
        if (text.startsWith('\\\n', pos)) { pos += 2; continue; }
        if (text[pos] === '#') { pos = text.indexOf('\n', pos); if (pos < 0) break; }
        operator.lastIndex = pos;
        const op = operator.exec(text)?.[0];
        if (!op) { yield word(); continue; }
        pos += op.length;
        yield op;
        if (/^\d*<<-?$/.test(op)) {
            while (/[ \t]/.test(text[pos] ?? '')) pos++;
            if (pos === text.length || /[\n;&|<>()#]/.test(text[pos])) fail();
            const delimiter = word();
            if (delimiter.dynamic) fail();
            heredocs.push({ delimiter: delimiter.value, tabs: op.endsWith('-') });
            yield delimiter;
        }
        if (op === '\n') {
            for (const { delimiter, tabs } of heredocs) {
                let found = false;
                while (pos < text.length) {
                    const end = text.indexOf('\n', pos);
                    const line = text.slice(pos, end < 0 ? text.length : end);
                    pos = end < 0 ? text.length : end + 1;
                    if ((tabs ? line.replace(/^\t+/, '') : line) === delimiter) { found = true; break; }
                }
                if (!found) fail();
            }
            heredocs.length = 0;
        }
    }
    if (heredocs.length) fail();
}

function pipelines() {
    const result = [];
    let pipe = [], words = [], redirect, stdout = true, stdin = true;
    for (const token of tokens()) {
        if (redirect) {
            if (typeof token === 'string') fail();
            if (/^1?>&$/.test(redirect)) stdout = !token.dynamic && token.value === '1' && stdout;
            else if (/^(1?>|&>)/.test(redirect)) stdout = !token.dynamic && ['/dev/stdout', '/dev/fd/1'].includes(token.value);
            if (/^0?</.test(redirect)) stdin = !token.dynamic && /^0?<&$/.test(redirect) && token.value === '0' && stdin;
            redirect = undefined;
        } else if (typeof token !== 'string') words.push(token);
        else if (/[<>]/.test(token)) redirect = token;
        else {
            if (token === '(' || token === ')') fail();
            if (token === '\n' && words.length === 0 && pipe.length) continue;
            pipe.push({ words, stdout, stdin });
            words = []; stdout = true; stdin = true;
            if (token !== '|' && token !== '|&') { result.push(pipe); pipe = []; }
        }
    }
    if (redirect) fail();
    return [...result, [...pipe, { words, stdout, stdin }]];
}

// Option arity is part of identifying operands: a search pattern, option value or script
// filename is not an input file. Unknown options leave the invocation unclassified.
function options(words, flags = '', values = '', longFlags = '', longValues = '') {
    const files = [], opts = new Map();
    let operandsOnly = false;
    const take = (name, value) => {
        if (!value) fail();
        opts.set(name, value.dynamic ? null : value.value);
    };
    for (let i = 0; i < words.length; i++) {
        const word = words[i];
        const arg = word.value;
        if (operandsOnly || arg === '-' || !arg.startsWith('-')) { files.push(word); continue; }
        if (arg === '--') { operandsOnly = true; continue; }
        if (arg.startsWith('--')) {
            const sep = arg.indexOf('=');
            const name = arg.slice(2, sep < 0 ? undefined : sep);
            if (longValues.split(' ').includes(name)) take(name, sep < 0 ? words[++i] : { ...word, value: arg.slice(sep + 1) });
            else if (sep < 0 && !word.dynamic && longFlags.split(' ').includes(name)) opts.set(name, true);
            else return;
        } else {
            for (let j = 1; j < arg.length; j++) {
                const flag = arg[j];
                if (values.includes(flag)) {
                    take(flag, j + 1 < arg.length ? { ...word, value: arg.slice(j + 1) } : words[++i]);
                    break;
                }
                if (!flags.includes(flag) || word.dynamic) return;
                opts.set(flag, true);
            }
        }
    }
    return { files, opts };
}

const search = {
    rg: ['abcHhiIlLnNoPqsSuvVwxz0.', 'efgjrtTAmBCEM', 'files hidden count count-matches files-with-matches files-without-match quiet no-filename line-number no-line-number with-filename ignore-case fixed-strings invert-match word-regexp no-ignore multiline no-heading heading', 'regexp file glob iglob type type-not threads replace max-count context after-context before-context color max-depth'],
    grep: ['abchilnqrsuvwxzEGFHILPRUVZ', 'defmABC', 'recursive dereference-recursive count files-with-matches files-without-match quiet silent no-filename line-number with-filename ignore-case fixed-strings extended-regexp invert-match word-regexp', 'regexp file include exclude exclude-dir exclude-from directories devices max-count context after-context before-context color'],
    'git grep': ['aEFGPivwHhlnLcoOqzI', 'efmABC', 'cached no-index untracked count files-with-matches files-without-match quiet line-number with-filename ignore-case fixed-strings invert-match', 'regexp file max-count context after-context before-context'],
    awk: ['', 'Ffv', '', 'field-separator file assign'],
    sed: ['Enru', 'ef', 'quiet silent regexp-extended unbuffered', 'expression file'],
};
const printers = {
    cat: ['AbBenstTuv', '', 'number number-nonblank squeeze-blank show-all show-ends show-nonprinting show-tabs'],
    tac: ['br', 's', 'before regex', 'separator'],
    hexdump: ['bCcdovx', 'efns', 'canonical no-squeezing', 'format format-file length skip'],
    fold: ['bs', 'w', 'bytes spaces', 'width'],
    less: ['EFGiIMNQRsSX', 'jpxP', 'chop-long-lines quit-if-one-screen RAW-CONTROL-CHARS'],
    more: ['cdflpsu0123456789'],
    head: ['qvz0123456789', 'cn', 'quiet silent verbose zero-terminated', 'bytes lines'],
    tail: ['Ffqrvz0123456789', 'cns', 'follow retry quiet silent verbose zero-terminated', 'bytes lines pid sleep-interval'],
    bat: ['AnpP', 'lr', 'number plain show-all', 'color style theme language line-range tabs paging pager file-name'],
    base64: ['dD', 'biow', 'decode ignore-garbage', 'input output wrap'],
    xxd: ['abCdeEhiEpru', 'cglos', 'autoskip bits plain revert'],
    od: ['abcdfhHilLosvwx', 'jNAt', 'output-duplicates', 'address-radix format read-bytes skip-bytes width endian'],
    strings: ['afotw', 'nTe', 'all print-file-name', 'bytes radix encoding target'],
    nl: ['p', 'bdfhilnsvw', 'no-renumber', 'body-numbering section-delimiter footer-numbering header-numbering line-increment join-blank-lines number-format number-separator starting-line-number number-width'],
    cp: ['fiv'],
};
const metadata = (verb, opts) => (verb !== 'rg' && opts.has('L')) ||
    ['c', 'l', 'q', 'count', 'count-matches', 'files', 'files-with-matches', 'files-without-match', 'quiet', 'silent'].some(flag => opts.has(flag));
function searchInput(verb, args) {
    const parsed = options(args, ...search[verb]);
    if (!parsed) return;
    const { files, opts } = parsed;
    const explicitProgram = ['e', 'f', 'file', 'regexp', 'expression'].some(flag => opts.has(flag));
    const program = explicitProgram ? (opts.get('e') ?? opts.get('expression')) : (!files[0]?.dynamic && files[0]?.value);
    return { opts, program, files: explicitProgram ? files : files.slice(1) };
}

function invocation({ words, stdout, stdin }) {
    let index = 0;
    while (words[index] && (/^[a-zA-Z_]\w*=/.test(words[index].value) ||
        (words[index].plain && /^(if|then|elif|else|while|until|do|!|\{)$/.test(words[index].value)))) index++;
    const command = words[index];
    let verb = command && !command.dynamic ? basename(command.value) : '';
    let args = words.slice(index + 1);
    if (verb === 'case' || verb === '[[') fail();
    if (verb === 'egrep' || verb === 'fgrep') verb = 'grep';
    if (verb === 'git') {
        while (args.length && /^(-C|-c)(?:.|$)/.test(args[0].value)) args = args.slice(args[0].value.length === 2 ? 2 : 1);
        if (args[0]?.value === 'grep') { verb = 'git grep'; args = args.slice(1); }
    }
    return { verb, args, stdout, stdin };
}

function readsCredential({ verb, args }) {
    if (Object.hasOwn(search, verb)) {
        const result = searchInput(verb, args);
        return result && (verb === 'awk' || verb === 'sed' || !metadata(verb, result.opts)) && result.files.some(file =>
            !file.dynamic && !(verb === 'git grep' && /[*?\[:]/.test(file.value)) && credential(file.value));
    }
    if (!Object.hasOwn(printers, verb)) return false;
    const parsed = options(args, ...printers[verb]);
    if (!parsed) return false;
    const { files, opts } = parsed;
    if (verb === 'cp' && !['/dev/stdout', '/dev/fd/1'].includes(files.pop()?.value)) return false;
    if (verb === 'xxd' && files.length > 1 && !['-', '/dev/stdout', '/dev/fd/1'].includes(files.pop().value)) return false;
    if (verb === 'base64') {
        const output = opts.get('o') ?? opts.get('output');
        if ((opts.has('o') || opts.has('output')) && !['-', '/dev/stdout', '/dev/fd/1'].includes(output)) return false;
        const input = opts.get('i') ?? opts.get('input');
        if (input && credential(input)) return true;
    }
    return files.some(file => !file.dynamic && credential(file.value));
}

function printsValues({ verb, args, stdout, stdin }) {
    if (!stdout || !stdin) return false;
    const usesStdin = files => files.length === 0 || files.some(file => !file.dynamic && file.value === '-');
    if (verb === 'grep' || verb === 'rg') {
        const result = searchInput(verb, args);
        return result && usesStdin(result.files) && !metadata(verb, result.opts);
    }
    if (verb === 'sed' || verb === 'awk') {
        const result = searchInput(verb, args);
        if (!result?.program || !usesStdin(result.files)) return false;
        const { opts, program } = result;
        if (verb === 'sed') {
            if (/^\s*(d|s\/=\.\*\/\/[gp]*)\s*$/.test(program)) return false;
            return !['n', 'quiet', 'silent'].some(flag => opts.has(flag)) || /p(?:[;}\s]|$)/.test(program);
        }
        const separator = opts.get('F') ?? opts.get('field-separator');
        if (/^\s*\{\s*\}\s*$/.test(program)) return false;
        return separator !== '=' || !/^\s*\{\s*print\s+\$1\s*;?\s*\}\s*$/.test(program);
    }
    const parsed = Object.hasOwn(printers, verb) && verb !== 'cp' && options(args, ...printers[verb]);
    return parsed && usesStdin(parsed.files);
}

const advice = {
    file: ['the command prints a protected credential file', 'read a template or request non-secret metadata'],
    env: ['the command prints the environment', 'request a single non-secret variable by name or print only the names'],
    docker: ['the command prints Docker configuration that can contain credentials', 'request a specific non-secret field'],
    kubectl: ['the command prints Kubernetes credentials', 'request a name or non-secret status field'],
    manager: ['the command prints a secret-manager value', 'request metadata without values'],
};
function finding({ verb, args }) {
    if (readsCredential({ verb, args })) return advice.file;
    if (args.some(arg => !arg.dynamic && arg.value === '--help')) return;
    const [first, second, third] = args.map(arg => arg.dynamic ? '' : arg.value);
    if (((verb === 'env' || verb === 'set') && args.length === 0) ||
        (verb === 'printenv' && args.every(arg => !arg.dynamic && ['--', '-0', '--null'].includes(arg.value))) ||
        (verb === 'export' && first === '-p' && args.length === 1)) return advice.env;
    if (verb === 'docker' && first === 'inspect') {
        const parsed = options(args.slice(1), 's', 'f', 'size', 'format type');
        if (!parsed) return;
        const format = parsed.opts.get('format') ?? parsed.opts.get('f');
        if ((!parsed.opts.has('format') && !parsed.opts.has('f')) || /{{[^}]*\.Config\.Env\b/.test(format ?? '')) return advice.docker;
    }
    if (verb === 'docker' && first === 'compose' && second === 'config' &&
        !args.slice(2).some(arg => /^(-q|--quiet|--services|--profiles|--images|--volumes|--networks|--hash)$/.test(arg.value))) return advice.docker;
    if (verb === 'kubectl' && first === 'get') {
        const parsed = options(args.slice(1), 'Aw', 'onl', 'all-namespaces watch ignore-not-found show-labels', 'output namespace selector field-selector context kubeconfig');
        const resource = parsed?.files[0];
        const format = parsed?.opts.get('output') ?? parsed?.opts.get('o')?.replace(/^=/, '');
        if (resource && !resource.dynamic && /(^|,)secrets?(?:[\/,]|$)/.test(resource.value) &&
            /^(yaml|json|jsonpath)(?:=|$)/.test(format ?? '')) return advice.kubectl;
    }
    if (verb === 'kubectl' && first === 'config' && second === 'view' &&
        args.slice(2).some(arg => !arg.dynamic && /^(--raw|--raw=true)$/.test(arg.value))) return advice.kubectl;
    if ((verb === 'op' && (first === 'read' || (first === 'item' && second === 'get' && args.some(arg => !arg.dynamic && arg.value === '--reveal')))) ||
        (verb === 'az' && first === 'keyvault' && second === 'secret' && third === 'show' &&
            !args.some((arg, index) => /^(--output=none|-onone)$/.test(arg.value) ||
                (['--output', '-o'].includes(arg.value) && args[index + 1]?.value === 'none'))) ||
        (verb === 'gh' && first === 'auth' && second === 'token')) return advice.manager;
}

for (const pipeline of pipelines().map(pipe => pipe.map(invocation))) {
    for (let index = 0; index < pipeline.length; index++) {
        const command = pipeline[index];
        if (!command.stdout || !pipeline.slice(index + 1).every(printsValues)) continue;
        const match = finding(command);
        if (match) { console.log(match.join('\t')); process.exit(0); }
    }
}
JS
}

findings="$(check_command 2>/dev/null)" || exit 0
[ -n "$findings" ] || exit 0
# Validate only a potential refusal. Syntax errors (including ones outside the lexer model) allow.
BASH_ENV='' ENV='' bash --noprofile --norc -n 2>/dev/null <<<"$command_text" || exit 0

{
    IFS=$'\t' read -r what alternative <<<"$findings"
    printf 'BLOCKED by cratis-guard-secrets: %s. Use instead: %s.\n' "$what" "$alternative"
    cat <<'EOF'

rules/general.md: a credential must never enter an agent transcript, and a transcript is saved, summarized and
shared. Ask for the field you need (a jsonpath, custom-columns, -o name, a status field) and say which one;
refer to a secret by name (secret/key, environment variable) in notes, briefs and messages, never by value.

If a value has already appeared in output: stop, do not copy it onward, report "SECURITY INCIDENT" with the
tool-call location and the credential kind, and ask for rotation.

For a false positive, a narrower command naming exact non-credential files is the supported route, not a
workaround: ls the directory first, then use literal file paths (e.g. Specs/given/an_application.cs or
rg -l PATTERN literal-file).

Do not retry the same read disguised behind a variable, glob, wrapper, script file or alias, or work around
the guard. A person who authorized the read sets CRATIS_HOOKS_ALLOW_SECRET_READS=1 in the environment the agent
harness was started from; setting it inside the command has no effect.
EOF
} >&2
exit 2
