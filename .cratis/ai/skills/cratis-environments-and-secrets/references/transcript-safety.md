# Keep credentials out of the transcript

Treat stdout and stderr as recorded. Prevent disclosure before output, rather than filtering a dump already captured by a tool.

## Verify presence, storage and staged changes separately

1. Run `cratis config --requires <model> -e <name>` for presence and the model's expected kind. A `set` secret could still be stored in clear text or refer to an unavailable vault entry. The report does not print environment values, but failures can include parser diagnostics. If the inputs are unverified, capture and validate output locally before emitting any part of it, or have the operator check privately.
2. Using a trusted local YAML parser, read the exact working file directly into memory. Emit only known key names and their storage kinds (`Plain`, `Secure`, `Reference` or missing); suppress raw parser errors and unknown keys. Compare with the model and approved inventory of additional credentials, such as registry tokens. A secret must be `Secure` or `Reference` as appropriate for the provider. `Plain` does not prove contents safe: require private operator verification for plain entries not previously verified, or whose storage or value changed. If no approved metadata-only check is available, have the operator check privately and report only the result.
3. Use `git diff --cached --name-status -- .cratis/environments/ .cratis/local/` for staged paths and statuses, and `git ls-files -- .cratis/local/` for any tracked local files. Check the staged environment blob with the same metadata-only validator. To detect value changes, compare it in memory against the previous committed blob and emit only approved key names, old/new storage kinds and added/changed/removed status. Never render raw patches or blobs: even a patch that removes a plaintext credential can expose it. A deletion or replacement does not remove a credential from prior commits; stop and ask for rotation if it was exposed.

## Avoid common disclosure paths

| Do not run | Run instead |
| --- | --- |
| `cratis config get <KEY> --show-secret`, bulk `cratis config` or `config get` on unverified entries | Use the presence and storage checks above. Redaction only applies to entries already stored as secrets. |
| `env`, `printenv`, `export -p`, also piped | `printenv <ONE_NON_SECRET_NAME>`, or test presence: `[ -n "$NAME" ] && echo set` |
| `kubectl get <kind> -o yaml` or `-o json`, `kubectl describe` on pods, deployments, statefulsets, daemonsets, jobs, configmaps or secrets; `kubectl get secret` | `kubectl get <kind> -o name`, `-o jsonpath='{.spec.containers[*].image}'`, `-o custom-columns=...`, or a specific non-sensitive status field |
| `kubectl config view --raw` | `kubectl config current-context` |
| `docker inspect <container>` | `docker inspect --format '{{.State.Status}}' <container>` |
| `gh auth token`, `gh secret`, secrets API calls | Confirm access with a narrowly scoped non-secret resource lookup |
| `vault read`, `vault kv get`, cloud secret-manager reads | List keys or metadata only |
| Any `--show-secrets` flag of a deployment tool | The same command without the flag |
| Reading `.env*`, kubeconfig, private key or token files | Read `.env.example`, or the non-credential file by exact name |

- Reference a secret by name only, never by value. Redact handoffs, logs, captures and other artifacts before sharing or archiving. Do not bypass a guard refusal to obtain evidence.
- When the installed secrets guard blocks a command, run the narrower command named after `Use instead` in its message. Reading a literal non-credential file or a single non-secret field is the supported fix; rephrasing the same secret read is a bypass.
- The guard reads the text of the one command it is given, and it does inspect inline shell code in that text (`bash -c '...'`, `$(...)`, backticks, here-documents). It cannot see what only exists at run time: a script downloaded and piped into a shell (`curl ... | sh`), the body of a script file, alias or function the command runs, a variable set by an earlier command or the environment (`cat "$FILE"`), or the files a recursive search reaches when the command names none of them (`grep -r PASSWORD .`). The rules above still apply to those.
- Narrow read-only exemptions can clear an ambiguous baseline denial only when the guard understands the whole command and checks its operands against the baseline credential list. Unrecognized syntax or an exemption check failure keeps the denial.
- `CRATIS_HOOKS_ALLOW_SECRET_READS=1` lifts the guard. Only the person who authorized the read sets it, in the environment the assistant was started from; an agent never sets it, and an assignment inside a command is ignored.
- When a value appears in output anyway: stop, do not copy it onward, do not retry the command in another form. Report it as a security incident with the location and the kind of credential, and ask for rotation.
- A credential never goes into a log line, metric label, span attribute, event or other recorded fact, URL (a token in a query string, a signed or magic link) or exported file. This includes connection strings and webhook credentials. Record a non-secret identifier or a keyed hash.
- `cratis config set <KEY> --secret -e <name>` reads stdin or prompts without echo, and refuses the value as an argument. From CI or a deploy script, pipe it from the injected variable with command tracing off: `printf '%s' "$VALUE" | cratis config set <KEY> --secret -e <name>` (trailing line breaks are trimmed). Give the operator the explicit target and project directory. Use purpose-specific credentials; never reuse development credentials in production. When storage that served development is reused, replace or remove the development identities and secrets persisted in it before it serves production.
