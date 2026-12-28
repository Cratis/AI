#!/usr/bin/env bash
# Copyright (c) Cratis. All rights reserved.
# Licensed under the MIT license. See LICENSE file in the project root for full license information.
#
# Entrypoint for the Direct worker container.
#
# The Direct provides work through environment variables:
#   DIRECT_RUN_MODE         - "bundle-diff" fetches a baseline bundle and posts a diff; all other
#                               values retain the existing clone/push behavior.
#   DIRECT_BUNDLE_URL       - authenticated HTTP GET target for a self-contained git bundle.
#   DIRECT_RESULT_URL       - authenticated HTTP POST target for the diff, structured result and usage.
#   DIRECT_REQUEST_FILE     - mounted request.json path; .baseCommit is required in bundle-diff mode.
#   DIRECT_CORRELATION      - optional JSON object forwarded unchanged; invalid input becomes {}.
#   DIRECT_CONTEXT_MCP_URL  - optional read-only HTTP MCP endpoint, Claude only, paired with its token.
#   DIRECT_TOOLS_MCP_URL    - optional http(s) MCP endpoint of the tools the Direct exposes to this one
#                               unit of work. The agent holds no provider credential (see the
#                               `export -n` after load_secrets), so anything beyond local git - a
#                               pull request, a comment, a branch the harness did not prepare - is
#                               asked of the Direct through these tools (Direct DR-039). Added to
#                               the agent's MCP configuration as the server `direct_tools` through
#                               callback-broker.mjs, which alone holds the per-run
#                               DIRECT_CALLBACK_TOKEN and adds it as `Authorization: Bearer`. The
#                               token never reaches a file, the command line, the client
#                               configuration or the logs. Claude Code gets it in every mode;
#                               Copilot in every mode except bundle-diff, where it gets no MCP
#                               servers at all. Pi gets it in every mode except bundle-diff, as the
#                               only server in ~/.pi/agent/mcp.json, through the reviewed
#                               pi-mcp-adapter; --tools names just `mcp__direct_tools__*` among the
#                               MCP tools, so the adapter's `mcp` gateway (it can also add servers
#                               by URL) stays out of the session.
#                               Requires DIRECT_CALLBACK_TOKEN; anything but an http(s) URL fails.
#   DIRECT_STRUCTURED_RESULT_FILE - exported by bundle-diff as /tmp/agent-result.json, outside the tree;
#                               the agent may write {outcome, gaps, summary, selfChecks} there.
#   DIRECT_REPOSITORY_URL   - HTTPS clone URL of the repository to work on (issue work)
#   DIRECT_REPOSITORY_URLS  - space-separated clone URLs (ad-hoc work, task runs, merge-conflict
#                               resolution). Carries this even when there is only one repository -
#                               that single-entry case is normalized to clone straight into
#                               /workspace, same as DIRECT_REPOSITORY_URL below, rather than
#                               nesting it under /workspace/<name> where Claude Code's corpus
#                               discovery (working directory + ancestors only) would never find its
#                               .claude/.ai (Cratis/Stagehand#603). With genuinely more than one URL,
#                               each repository still gets its own /workspace/<name> folder, and the
#                               first-listed repository's .claude/.ai are additionally symlinked up
#                               to the workspace root so the agent's starting directory has *a*
#                               corpus - see link_primary_corpus() below.
#   DIRECT_REPOSITORY_CHECKOUTS - restricted clone-only JSON mapping of repository, url and relative
#                               path (repos/<owner>/<name>). Every entry must clone before launch.
#                               Uses DIRECT_CLONE_CREDENTIALS from the secrets file, a JSON array of
#                               exact url/token pairs with contents:read only. No GITHUB_TOKEN,
#                               GH_TOKEN, push refresh or automatic publish is allowed in this mode.
#   DIRECT_REPOSITORY_CACHE - path to a shared, persistent cache of bare repository mirrors, one
#                               per tracked repository at <cache>/<owner>/<name>.git, kept current by
#                               the Direct's own backend from GitHub push webhooks. Mounted
#                               read-only here: the backend is its only writer, and it runs `git`
#                               inside those mirrors with far more privilege than this container has.
#                               When set and a repository already has an entry there, this container
#                               takes its checkout from it with `git clone --shared`, borrowing its
#                               objects rather than fetching them over the network, and then brings
#                               that checkout current from the remote. Absent entirely
#                               (local/Docker dev), or a repository with no entry yet (first-ever
#                               use), falls back to an ordinary `git clone` - unconditionally, so that
#                               fallback path is what every non-Kubernetes/local run still takes.
#   CRATIS_WORKSPACE_MODE   - unset/empty clones normally; "host-prepared" uses a mounted tree,
#                               never clones or pushes, and refuses repository credentials/inputs:
#                               GITHUB_TOKEN, GH_TOKEN, DIRECT_PUSH_TOKEN_URL, DIRECT_CLONE_CREDENTIALS,
#                               DIRECT_REPOSITORY_URL(S), DIRECT_REPOSITORY_CHECKOUTS,
#                               DIRECT_REPOSITORY_CACHE, DIRECT_BRANCH and DIRECT_FETCH_BRANCHES
#                               (even when empty).
#   CRATIS_WORKSPACE_PATH   - required as exactly /workspace in host-prepared mode.
#   CRATIS_GIT_DEADLINE_SECONDS - clone/fetch/ls-remote deadline, integer 1-3600, default 600.
#                               Git prompts/askpass are disabled, SSH uses BatchMode; failed details
#                               use [git-timeout], [git-auth] or [git-config] prefixes.
#   CRATIS_VERIFY_DEADLINE_SECONDS - how long one repository's delivery verification may take after
#                               the final push, integer 1-14400, default 3600. See verify_workspaces.
#   DIRECT_BRANCH          - the branch the work is committed on and pushed to. When it already
#                               exists on the remote (an earlier attempt, an open pull request) the
#                               checkout starts from it, so the harness's push - never forced -
#                               fast-forwards it; that is how the Direct updates an existing pull
#                               request. Otherwise it starts from the default branch. When the
#                               remote cannot be asked, the checkout's own copy of the branch is
#                               used if it has one, the default branch otherwise.
#   DIRECT_FETCH_BRANCHES   - optional space-separated branch names to fetch for local use only,
#                               each into refs/remotes/origin/<name>; a name ending in `*` is a
#                               prefix pattern (`direct/*`, `fix-*`). The agent has no credential
#                               and never fetches itself (Direct DR-039), so a pull request's base
#                               branch for a merge, or an earlier attempt's branch, must be named
#                               here. The remote's default branch is always fetched into
#                               refs/remotes/origin/<default> as well, so `git merge
#                               origin/<default>` works. A name missing on a repository is logged
#                               and skipped; a name git would refuse as a branch (`..`, a leading
#                               `-`, control characters, a bare `*`, ...) fails the run with a
#                               [git-config] detail. Refused by host-prepared and bundle-diff mode,
#                               and by restricted investigations (DIRECT_REPOSITORY_CHECKOUTS),
#                               whose clone-only credentials name exactly what they may read.
#   DIRECT_WORK_ID          - unique id of the scheduled work item
#   DIRECT_PROMPT_FILE      - path to a file holding the instructions for the agent (markdown).
#                               The prompt travels as a file rather than a variable because a single
#                               environment variable over MAX_ARG_STRLEN (128 KiB) makes the kernel
#                               refuse the whole execve - the container never starts and the only
#                               trace is "exec ...entrypoint.sh: argument list too long", from the
#                               runtime, before this script has run. A consolidation over seventeen
#                               issues produced 173 KiB. Delivered on the same volume as the
#                               credentials; see WorkerPromptFile on the dispatch side.
#   DIRECT_PROMPT           - the same instructions inline. Superseded by DIRECT_PROMPT_FILE and
#                               read only when no file was delivered, so a container started by an
#                               older runtime still works.
#   DIRECT_MODEL            - the model to use (e.g. opus, sonnet)
#   DIRECT_HARNESS          - which CLI drives the session: unset (the default) or "claude-code"
#                               runs the Claude Code CLI exactly as before; "pi" runs the Pi coding
#                               agent CLI (@earendil-works/pi-coding-agent) instead, over its
#                               `--mode rpc` protocol - see run_pi() below; "copilot" runs GitHub's
#                               Copilot CLI (@github/copilot) in its programmatic mode - see
#                               run_copilot() below. Anything else - including an unknown value -
#                               still runs Claude Code, so an older runtime's containers behave
#                               exactly as they did before either of the other two existed.
#   DIRECT_PROVIDER         - the Pi provider id to pass as `--provider` when DIRECT_HARNESS is
#                               "pi" - always one the Direct's own configured allow-list approved,
#                               never an arbitrary caller-chosen value. Unused by the Claude Code path.
#                               Five values, one per Direct.AIProviders.AIProviderType, all verified
#                               against the real, installed 0.84.3 CLI (`pi --help`, its own bundled
#                               docs, and its @earendil-works/pi-ai dependency's source):
#                                 anthropic                  - Pi's built-in Anthropic provider
#                                 openai                      - Pi's built-in OpenAI provider, used
#                                                               when the credential is an API key
#                                 openai-codex                - Pi's built-in ChatGPT-subscription
#                                                               provider, used when the credential is
#                                                               an OAuth record instead. Pi declares it
#                                                               itself (pi-ai's providers/openai-codex:
#                                                               baseUrl https://chatgpt.com/backend-api,
#                                                               oauth marked isSubscription) - no Pi
#                                                               extension is involved. configure_pi_provider()
#                                                               seeds ~/.pi/agent/auth.json for it; Pi
#                                                               refreshes the credential itself from
#                                                               there.
#                                 azure-openai-responses      - Pi's built-in Azure OpenAI provider,
#                                                               entirely env-var driven (see
#                                                               AZURE_OPENAI_API_KEY/
#                                                               DIRECT_PROVIDER_ENDPOINT below) -
#                                                               an explicit --provider bypasses Pi's
#                                                               own model-catalog check, so the Azure
#                                                               deployment name Direct already
#                                                               treats as the model (see
#                                                               Source/Direct/AIProviders/AzureOpenAI)
#                                                               travels as DIRECT_MODEL/`--model`
#                                                               unchanged - no translation needed.
#                                 direct-openai-compatible - not a Pi vendor id at all: the key
#                                                               configure_pi_provider() (below) declares
#                                                               a self-hosted OpenAI-compatible gateway
#                                                               under, in a generated
#                                                               ~/.pi/agent/models.json, since Pi has no
#                                                               built-in provider or environment
#                                                               variable for an arbitrary custom
#                                                               endpoint (OPENAI_BASE_URL/
#                                                               OPENAI_API_BASE are not read anywhere in
#                                                               pi-ai). Must match
#                                                               HarnessCompatibility.PiProviderIdFor
#                                                               exactly, or the container is handed a
#                                                               provider id nothing declares.
#                                 zai                          - Pi's built-in Z.ai provider, used for a
#                                                               Z.ai (GLM) provider on the Pi harness
#                                                               over its native ZAI_API_KEY (see the
#                                                               credential list below). Pi declares it
#                                                               itself, fixed to Z.ai's public endpoint -
#                                                               there is no env var to point it
#                                                               elsewhere, so the Claude-harness path is
#                                                               the only one that honors a configured
#                                                               Z.ai endpoint (via ANTHROPIC_BASE_URL,
#                                                               set by the Direct's worker
#                                                               environment, never by this script).
#   DIRECT_PROVIDER_ENDPOINT - the base URL/endpoint a configured Azure OpenAI or OpenAI-compatible
#                               provider is reached at (Direct's AIProviderEndpoint) - absent for
#                               anthropic/openai/zai, which use their fixed public API endpoints.
#                               configure_pi_provider() turns it into AZURE_OPENAI_BASE_URL for Azure,
#                               or the `baseUrl` of the generated models.json entry otherwise.
#   DIRECT_CALLBACK_URL     - URL the container reports start/completion/failure to
#   DIRECT_PUSH_TOKEN_URL   - authenticated POST endpoint returning a JSON token immediately before
#                               each push. Missing/invalid responses fail rather than reusing an expired token.
#   DIRECT_PROGRESS_URL     - URL the report_progress MCP tool posts live plan/status updates to
#                               (Source/AgentHarnesses/progress-mcp-server.mjs) - a sibling of
#                               DIRECT_CALLBACK_URL rather than derived from it by string surgery,
#                               the same one-env-var-per-capability treatment every other endpoint the
#                               container is handed already gets. Wired into the Claude Code path only -
#                               Pi 0.84.x has no MCP client of any kind (verified against the real,
#                               installed CLI: no flag, no settings key, no mention anywhere in its own
#                               bundled code or documentation), so a Pi session has no equivalent way to
#                               post a live plan/checklist. A real gap, not something this script fakes.
#   DIRECT_EVIDENCE_URL     - optional POST target for the Claude Code execution-evidence summary.
#   DIRECT_BUILD_LOG_URL    - set only for ad-hoc work scheduled to investigate a build failure -
#                               URL to fetch that run's already-captured log from. Fetched into
#                               .logs/build.log under the workspace before the agent starts, so it can
#                               read the actual failure output directly instead of having to re-fetch
#                               it itself from GitHub. The fetch is best-effort: the log capture and
#                               the work dispatch are independent, eventually-consistent operations, so
#                               a fetch failure (log not captured yet, transient error) is logged and
#                               otherwise ignored rather than failing the run - the prompt always also
#                               names a fallback command for reading the log directly from GitHub.
#   DIRECT_MEMORY_PATH      - path to the JSONL file the memory MCP server (mcp-server-memory)
#                               persists its knowledge graph to. Set by the Direct to a path under
#                               DIRECT_REPOSITORY_CACHE's own shared volume, scoped by GitHub
#                               organization (.agent-memory/<owner>/memory.jsonl), so project
#                               conventions accumulate across every container that organization ever
#                               spins up - the same way that volume already shares repository mirrors
#                               across containers. run_claude_code() creates the parent directory
#                               before first use, since the MCP server does not create it itself. Left
#                               unset when no repository cache is configured or no owner could be
#                               resolved for the work, in which case run_claude_code() falls back to a
#                               container-local path - the tool still works within one session, it
#                               just starts empty every time. Claude Code path only, for the same
#                               reason as DIRECT_PROGRESS_URL above.
#   DIRECT_HEADROOM         - set to "1" to route the session's model requests through Headroom, a
#                               container-local context-compression proxy baked into the base image
#                               (issue #556). start_headroom() below runs it on loopback. Fails open in
#                               every direction - not in the image, will not start, not ready in time -
#                               because a token-optimization layer must never be able to fail a unit of
#                               work.
#                                 Claude Code: points ANTHROPIC_BASE_URL at the proxy, so the CLI is
#                               invoked with exactly the same flags either way and nothing about how
#                               the session is driven, steered, streamed or reported changes.
#                                 Pi (issue #586): Pi's built-in providers do not read
#                               ANTHROPIC_BASE_URL/OPENAI_BASE_URL at all (verified in
#                               @earendil-works/pi-ai's provider source - both anthropic.js and
#                               openai.js hardcode their baseUrl), so configure_pi_provider() below
#                               routes three of Pi's four provider shapes through the proxy instead by
#                               overriding `providers.<id>.baseUrl` in ~/.pi/agent/models.json - the
#                               same mechanism every custom provider there already uses:
#                                 anthropic/direct-openai-compatible/openai/azure-openai-responses -
#                               routed (issue #646 wired azure-openai-responses in after it was left out
#                               of the initial #586 cut). Fails open the same way the Claude path does:
#                               configure_pi_provider() only rewrites a provider's baseUrl when
#                               start_headroom() actually got the proxy up (checked via HEADROOM_PID),
#                               so a missing/dead/slow proxy leaves the provider configured exactly as
#                               it would be with DIRECT_HEADROOM unset.
#                                 azure-openai-responses is a departure from the bare-origin convention
#                               every other provider here uses. Pi's Azure client
#                               (@earendil-works/pi-ai's azure-openai-responses.js) only rewrites a
#                               configured base URL onto the Azure `/openai/v1` path shape when the
#                               hostname itself looks like an Azure host
#                               (*.openai.azure.com/*.cognitiveservices.azure.com/*.ai.azure.com) - a
#                               loopback address does not, so AZURE_OPENAI_BASE_URL carries the path
#                               explicitly (`http://127.0.0.1:<port>/v1`, confirmed against that
#                               source), and Headroom's `--openai-api-url` gets the real Azure
#                               resource's `/openai` path rather than a bare origin, confirmed against
#                               Headroom's own `handle_openai_responses`/`_normalize_api_url` source.
#                               Not settled by reading source on either side, and not verifiable without
#                               a live Azure OpenAI resource: whether that resource accepts Pi's
#                               hardcoded literal `api-version=v1` on that path, and whether Headroom's
#                               response-side SSE reshaping for `/v1/responses` tolerates whatever shape
#                               Azure's Responses API actually streams back. Wired in on the strength of
#                               source verification rather than a live round-trip - if either turns out
#                               not to hold, the fix is resource-side (use a v1-preview-surface
#                               deployment) or upstream in Headroom, not something to guess into this
#                               script.
#
# Credentials do NOT arrive as environment variables - anything on the container specification is
# readable with `kubectl get job -o yaml` or `docker inspect`, and outlives the container. They
# arrive as a file of shell assignments this script sources, named by DIRECT_SECRETS_FILE
# (Kubernetes mounts a Secret; Docker copies the file onto a tmpfs). From that file:
#   DIRECT_CONTEXT_MCP_TOKEN - optional bearer token for DIRECT_CONTEXT_MCP_URL (Claude only).
#   DIRECT_CALLBACK_TOKEN   - bearer token for callbacks, progress, bundle GET, result POST and the
#                               direct_tools MCP server (DIRECT_TOOLS_MCP_URL)
#   GITHUB_TOKEN             - a short-lived GitHub App installation token, used for git and the GitHub CLI;
#                               refreshed through Direct before pushing committed work
#   ANTHROPIC_API_KEY        - the acting agent's AI provider key when the provider is Anthropic and
#                             the credential is an actual API key (sk-ant-api...) - the vendor-standard
#                             variable both the Claude CLI and Pi read natively, revealed by the
#                             Direct at dispatch from the provider's protected store
#   CLAUDE_CODE_OAUTH_TOKEN  - the same slot, when that Anthropic credential is instead an OAuth token
#                             minted by `claude setup-token` (sk-ant-oat...) against a Claude
#                             subscription. It is a bearer token, not an API key: the Claude Code CLI
#                             reads it from this variable and authenticates with it correctly, whereas
#                             putting it in ANTHROPIC_API_KEY makes the CLI send it as an API key and
#                             Anthropic answers 401 authentication_failed to every one of the session's
#                             ten retries. Exactly one of the two is ever set - the Direct decides
#                             which from the credential's own prefix (HarnessCompatibility.ApiKeyVariableFor)
#                             - and nothing in this script reads either: load_secrets() exports them and
#                             the CLI picks its own up. Never set for the Pi harness, which has no
#                             bearer-token mode for Anthropic and is refused at dispatch instead.
#   ANTHROPIC_AUTH_TOKEN     - the same slot for a Z.ai provider on the Claude harness: Z.ai's
#                             Anthropic-compatible endpoint authenticates gateway-style keys as a
#                             bearer token, which the Claude CLI sends only from this variable -
#                             putting one in ANTHROPIC_API_KEY makes the CLI send it as an
#                             x-api-key header instead. Travels with ANTHROPIC_BASE_URL, which the
#                             Direct sets to the provider's endpoint as an ordinary environment
#                             variable. Pi has no such notion - its zai provider reads ZAI_API_KEY.
#   OPENAI_API_KEY           - the same, for an OpenAI provider whose credential is an actual API key
#                             (Pi harness only) - the vendor-standard variable Pi reads natively
#   DIRECT_PI_OAUTH_CREDENTIAL - the same slot, when that OpenAI credential is instead the OAuth
#                             record a ChatGPT subscription is authenticated by. It is a JSON object
#                             rather than a string, because it carries the refresh token and expiry Pi
#                             needs to keep itself authenticated - Pi refuses a record missing either
#                             as invalid_state (verified against the real, installed 0.84.3 CLI). It
#                             is not an environment variable Pi reads: configure_pi_provider() below
#                             writes it onto tmpfs under the provider id, with ~/.pi/agent/auth.json
#                             symlinked to Pi's credential store there. Exactly one of this and
#                             OPENAI_API_KEY is ever set - the Direct decides which from the
#                             credential's own shape (HarnessCompatibility.ApiKeyVariableFor).
#   AZURE_OPENAI_API_KEY     - the same, for an Azure OpenAI provider (Pi harness only) - the
#                             vendor-standard variable Pi's built-in azure-openai-responses provider
#                             reads natively (verified in its @earendil-works/pi-ai dependency's
#                             source and its own docs/providers.md), so this script does nothing with
#                             it beyond supplying it to the selected CLI at launch
#   DIRECT_PROVIDER_API_KEY - the same, for an OpenAI-compatible gateway (Pi harness only). No
#                             vendor-standard variable exists for this one - it is not a real vendor -
#                             so configure_pi_provider() (below) writes it into the generated
#                             ~/.pi/agent/models.json *by reference*
#                             (`"apiKey": "$DIRECT_PROVIDER_API_KEY"`, interpolated by Pi's own
#                             config loader against its process environment - verified in its
#                             docs/models.md - not as a literal), so the key value itself never
#                             touches disk. Absent entirely for a gateway that accepts unauthenticated
#                             requests, in which case a harmless placeholder is written instead: Pi's
#                             openai-completions client always sends whatever key resolves as an
#                             `Authorization: Bearer` header (verified in pi-ai's source - there is no
#                             "send no header" mode, unlike Direct's own direct HTTP client for this
#                             same provider type), and docs/models.md's own example for an
#                             unauthenticated local gateway uses the identical placeholder pattern.
#   ZAI_API_KEY              - the same, for a Z.ai (GLM) provider on the Pi harness - the
#                             vendor-standard variable Pi's built-in zai provider reads natively,
#                             so this script does nothing with it beyond supplying it to the selected CLI at launch. A Z.ai provider on the Claude
#                             harness instead travels as ANTHROPIC_AUTH_TOKEN above - one provider
#                             type, one credential, two slots, decided by the harness at dispatch.
#   COPILOT_GITHUB_TOKEN     - the GitHub credential a Copilot provider's session authenticates with
#                             on the Copilot harness. The highest-precedence of the three variables
#                             the Copilot CLI reads (COPILOT_GITHUB_TOKEN, then GH_TOKEN, then
#                             GITHUB_TOKEN - its own documented order), chosen so a container that
#                             also carries a GH_TOKEN for git operations cannot accidentally decide
#                             which account the agent reasons as. Read by the CLI natively, so this
#                             script does nothing with it beyond supplying it to the selected CLI at launch.
#   EXA_API_KEY              - optional. Exa's hosted web-search MCP endpoint (mcp.exa.ai) works
#                             anonymously, rate-limited, with no key at all - this only lifts that
#                             limit when the Direct has one to hand out. Claude Code path only, sent
#                             as the `x-api-key` header run_claude_code() puts in the generated
#                             --mcp-config rather than read by any CLI natively, since a remote MCP
#                             server is configuration, not a provider credential the harness itself
#                             consumes.
#
# These arrive as ordinary environment variables, because none of them authenticates anything:
#   DIRECT_GIT_USER_NAME    - git config user.name for commits made in this container
#   DIRECT_GIT_USER_EMAIL   - git config user.email for commits made in this container
#
# Alert investigations additionally get whatever operational access the deployment configured
# (Direct:Operations). Only what is set is passed, so an absent variable means the agent genuinely
# cannot reach that system - the prompt says as much:
#   DIRECT_KUBE_NAMESPACE   - namespace made current in that kubeconfig
#   DOCKER_HOST              - the Docker daemon the docker CLI talks to
#   DIRECT_LOKI_URL         - base URL of Loki, queried with curl
#   DIRECT_GRAFANA_URL      - base URL of Grafana
# and, from the secrets file:
#   DIRECT_KUBECONFIG       - kubeconfig YAML, written to tmpfs via KUBECONFIG for kubectl and helm
#   DIRECT_LOKI_USERNAME    - Loki credentials, when it is protected
#   DIRECT_LOKI_PASSWORD
#   DIRECT_GRAFANA_TOKEN    - Grafana API token
#
# The Claude session runs with stream-json input/output: the console output is the live event
# stream the Direct tails, and lines written to the container's stdin are forwarded to the
# session as steering messages while it works.
set -uo pipefail

log() { printf '[agent-harness] %s\n' "$*"; }

# A core dump of a process that holds a credential would land where the agent can read it. The hard
# limit goes too, so nothing started from here can raise it again.
ulimit -c 0

# Load credentials only after the trusted runtime commits readiness. Docker streams files into
# tmpfs, verifies them, then publishes a marker on a separate root-owned mount.
load_secrets() {
    local file="${DIRECT_SECRETS_FILE:-}"
    local required="${CRATIS_WORKER_REQUIRE_SECRETS:-false}"
    if [[ -z "$file" && "$required" == true ]]; then
        log "Secure worker secrets were not configured - refusing to start"
        exit 1
    fi
    [[ -n "$file" ]] || { log "No secrets file configured - running without credentials"; return; }

    local ready="${file%/*}/secrets.ready"
    [[ "$required" != true ]] || ready=/run/agent-secrets-ready/secrets.ready
    local attempts=30
    [[ "$required" != true ]] || attempts=300
    local waited=0
    while [[ ! -f "$ready" && $waited -lt $attempts ]]; do
        sleep 0.1
        waited=$((waited + 1))
    done

    if [[ "$required" == true ]]; then
        # Docker delivers only into tmpfs, with the worker as sole reader. Fail closed before
        # sourcing anything; mounted Kubernetes Secrets retain their existing behavior.
        if [[ ! -f "$ready" || ! -f "$file" || -L "$file" || -L "$ready" ]] ||
            [[ "$(stat -f -c %T "${file%/*}" 2>/dev/null)" != tmpfs ]] ||
            [[ "$(stat -c %u:%a "${file%/*}" 2>/dev/null)" != "$(id -u):700" ]] ||
            [[ "$(stat -c %u:%a "$file" 2>/dev/null)" != "$(id -u):400" ]] ||
            [[ -L "${ready%/*}" ]] ||
            [[ "$(stat -f -c %T "${ready%/*}" 2>/dev/null)" != tmpfs ]] ||
            [[ "$(stat -c %u:%a "${ready%/*}" 2>/dev/null)" != 0:755 ]] ||
            [[ -w "${ready%/*}" ]] ||
            [[ "$(stat -c %u:%a "$ready" 2>/dev/null)" != 0:444 ]]; then
            log "Secure worker secrets were not delivered - refusing to start"
            exit 1
        fi
    fi

    if [[ ! -f "$ready" ]]; then
        log "Secrets file did not arrive at ${file} - running without credentials"
        return
    fi

    set +a
    # Clear inherited export attributes before assigning the mounted values.
    local line name
    while IFS= read -r line; do
        if [[ "$line" =~ ^([a-zA-Z_][a-zA-Z0-9_]*)= ]]; then
            name="${BASH_REMATCH[1]}"
            export -n "${name?}"
        fi
    done < "$file"
    # shellcheck source=/dev/null
    if [[ "$required" == true ]]; then
        if ! . "$file" 2>/dev/null; then
            log "Could not load worker secrets - refusing to start"
            exit 1
        fi
    elif ! . "$file"; then
        log "Could not read ${file} - running without credentials"
        rm -f "$file" "$ready" 2>/dev/null
        return
    fi
    set +a

    # The agent runs as this same user, so what is left here is what it can read. Both runtimes
    # deliver onto a writable tmpfs; one that mounts the Secret itself read-only is refused.
    rm -f "$file" "$ready" 2>/dev/null
    if [[ -e "$file" ]]; then
        log "Could not remove the credentials file after loading it, so the agent could read it - refusing to start"
        exit 1
    fi
    log "Credentials loaded"
}

credential_scratch_dir() {
    local file="${DIRECT_SECRETS_FILE:-}" candidate
    for candidate in "${file%/*}" /dev/shm; do
        [[ -n "$candidate" && -d "$candidate" && ! -L "$candidate" && -w "$candidate" ]] || continue
        [[ "$(stat -f -c %T "$candidate" 2>/dev/null)" == tmpfs ]] || continue
        printf '%s\n' "$candidate"
        return 0
    done
    log "No writable tmpfs is available for worker credential files" >&2
    return 1
}

# Ending what the agent left running, before a credential is used, takes the first process of the
# container: any other one cannot tell which processes are the agent's.
require_first_process() {
    [[ $$ -eq 1 ]] && return 0
    log "The entrypoint is not the container's first process (an init process or a shared process namespace?) - refusing to start"
    exit 1
}

require_first_process
load_secrets
# Also cover legacy environment-based dispatch. Scope credentials at each launch.
export -n DIRECT_CALLBACK_TOKEN DIRECT_CONTEXT_MCP_TOKEN EXA_API_KEY CONTEXT7_API_KEY \
    ANTHROPIC_API_KEY ANTHROPIC_AUTH_TOKEN CLAUDE_CODE_OAUTH_TOKEN OPENAI_API_KEY \
    AZURE_OPENAI_API_KEY DIRECT_PROVIDER_API_KEY ZAI_API_KEY COPILOT_GITHUB_TOKEN \
    GITHUB_TOKEN GH_TOKEN DIRECT_CLONE_CREDENTIALS DIRECT_PI_OAUTH_CREDENTIAL DIRECT_KUBECONFIG

configure_git_noninteractive() {
    export GIT_TERMINAL_PROMPT=0 GIT_ASKPASS='' SSH_ASKPASS='' GCM_INTERACTIVE=never
    unset SSH_ASKPASS_REQUIRE
    export GIT_SSH_COMMAND='ssh -o BatchMode=yes'
    export GIT_HTTP_LOW_SPEED_LIMIT=1000 GIT_HTTP_LOW_SPEED_TIME=60
}

configure_git_noninteractive

agent_credential_environment() {
    local names name
    case "$1" in
        claude-code) names='ANTHROPIC_API_KEY ANTHROPIC_AUTH_TOKEN CLAUDE_CODE_OAUTH_TOKEN' ;;
        copilot) names='COPILOT_GITHUB_TOKEN' ;;
        anthropic) names='ANTHROPIC_API_KEY' ;;
        openai) names='OPENAI_API_KEY' ;;
        azure-openai-responses) names='AZURE_OPENAI_API_KEY' ;;
        direct-openai-compatible) names='DIRECT_PROVIDER_API_KEY' ;;
        openai-codex) names='' ;; # Pi reads its seeded credential store.
        zai) names='ZAI_API_KEY' ;;
        *) names='' ;;
    esac
    for name in $names; do
        [[ -z "${!name:-}" ]] || export "${name?}"
    done
}

# Call sites use a pipeline or background job: that subshell scopes exports, and exec keeps its PID.
exec_agent_with_credentials() {
    agent_credential_environment "$1"
    shift
    exec "$@"
}

# Starts the process that holds the callback token for the agent's own tools; see callback-broker.mjs
# for why they never get it. Sets the addresses those tools use, which carry no credential.
CALLBACK_BROKER_PID=""
AGENT_PROGRESS_URL=""
AGENT_TOOLS_URL=""
start_callback_broker() {
    local port_file configuration port="" waited=0
    # Without a token there is nothing to hold, and the tools may as well talk to the Direct themselves.
    AGENT_PROGRESS_URL="${DIRECT_PROGRESS_URL:-}"
    AGENT_TOOLS_URL="${DIRECT_TOOLS_MCP_URL:-}"
    [[ -n "${DIRECT_CALLBACK_TOKEN:-}" && -n "${DIRECT_PROGRESS_URL:-}${DIRECT_TOOLS_MCP_URL:-}" ]] || return 0
    configuration=$(printf '%s' "$DIRECT_CALLBACK_TOKEN" | jq -Rsc \
        --arg progress "${DIRECT_PROGRESS_URL:-}" --arg tools "${DIRECT_TOOLS_MCP_URL:-}" \
        '{token: ., routes: ({"/progress": $progress, "/direct-tools": $tools} | with_entries(select(.value != "")))}') || return 1
    port_file=$(mktemp) || return 1
    # The last command of a background pipeline is what $! names: the broker itself.
    printf '%s' "$configuration" | node --disable-sigusr1 /usr/local/lib/direct-progress-mcp/callback-broker.mjs > "$port_file" 3<&- &
    CALLBACK_BROKER_PID=$!
    while ! read -r port < "$port_file"; do
        if [[ $waited -ge 100 ]] || ! kill -0 "$CALLBACK_BROKER_PID" 2>/dev/null; then
            log "The callback broker did not start"
            stop_callback_broker
            rm -f "$port_file"
            return 1
        fi
        sleep 0.1
        waited=$((waited + 1))
    done
    rm -f "$port_file"
    AGENT_PROGRESS_URL="${AGENT_PROGRESS_URL:+http://127.0.0.1:${port}/progress}"
    AGENT_TOOLS_URL="${AGENT_TOOLS_URL:+http://127.0.0.1:${port}/direct-tools}"
}

stop_callback_broker() {
    [[ -n "$CALLBACK_BROKER_PID" ]] || return 0
    kill "$CALLBACK_BROKER_PID" 2>/dev/null || true
    CALLBACK_BROKER_PID=""
}

prepare_mcp_credentials() {
    local scratch previous_umask
    start_callback_broker || return 1
    scratch=$(credential_scratch_dir) || return 1
    previous_umask=$(umask)
    umask 077
    MCP_CREDENTIAL_DIR=$(mktemp -d "$scratch/.agent-mcp.XXXXXX") || { umask "$previous_umask"; return 1; }
    printf '%s' "${EXA_API_KEY:-}" | jq -Rs \
        '{url:"https://mcp.exa.ai/mcp",headers:(if . == "" then {} else {"x-api-key":.} end)}' \
        > "$MCP_CREDENTIAL_DIR/exa.json"
    printf '%s' "${CONTEXT7_API_KEY:-}" | jq -Rs \
        '{command:"context7-mcp",args:[],env:(if . == "" then {} else {CONTEXT7_API_KEY:.} end)}' \
        > "$MCP_CREDENTIAL_DIR/context7.json"
    printf '%s' "${DIRECT_CONTEXT_MCP_TOKEN:-}" | jq -Rs --arg url "${DIRECT_CONTEXT_MCP_URL:-}" \
        '{url:$url,headers:{Authorization:("Bearer " + .)}}' > "$MCP_CREDENTIAL_DIR/context.json"
    # The work-scoped Direct tools go through the broker, so this names a loopback address and no token.
    if [[ -n "${DIRECT_TOOLS_MCP_URL:-}" ]]; then
        jq -n --arg url "$AGENT_TOOLS_URL" '{url: $url, headers: {}}' > "$MCP_CREDENTIAL_DIR/direct-tools.json"
    fi
    umask "$previous_umask"
}

STREAM_FILE=/tmp/claude-stream.jsonl
: > "$STREAM_FILE"

# Classifies stdin without returning any of the original text. Precedence is permission, auth,
# hook, non-fast-forward, network, unknown: specific rejections/auth markers beat generic transport
# messages such as "unable to access". Numeric statuses require HTTP/error diagnostic context,
# never just a number in a branch or URL. A non-fast-forward needs git's [rejected] marker too.
classify_push_failure() {
    local message
    message=$(cat)
    if grep -Eiq '(^|[[:blank:]])(HTTP(/[0-9.]+)?[[:blank:]]+|error:[[:blank:]]*)403([^0-9]|$)|permission to .* denied|permission denied|write access to repository not granted' <<<"$message"; then
        echo rejected-permission
    elif grep -Eiq 'authentication failed|could not read username|invalid username or password|(^|[[:blank:]])(HTTP(/[0-9.]+)?[[:blank:]]+|error:[[:blank:]]*)401([^0-9]|$)' <<<"$message"; then
        echo auth-failed
    elif grep -Eiq 'pre-receive hook declined|protected branch hook declined|GH006|GH013' <<<"$message" ||
         { grep -Eiq 'remote rejected' <<<"$message" && grep -Eiq 'hook' <<<"$message"; }; then
        echo rejected-hook
    elif grep -Eiq '\[rejected\]' <<<"$message" && grep -Eiq 'non-fast-forward|fetch first|stale info' <<<"$message"; then
        echo rejected-non-fast-forward
    elif grep -Eiq 'could not resolve host|connection timed out|connection refused|failed to connect|RPC failed|early EOF|unable to access' <<<"$message"; then
        echo network
    else
        echo unknown
    fi
}

report() {
    local status="$1"
    local detail="${2:-}"
    local input_tokens="${3:-0}"
    local output_tokens="${4:-0}"
    local cost="${5:-0}"
    local duration="${6:-0}"
    local cpu_seconds="${7:-0}"
    local memory_bytes="${8:-0}"
    # Optional, failed callbacks only: a machine-readable reason the dispatching product can act on
    # (today only "quotaExhausted"), with the provider, model and vendor code behind it where known.
    # Absent fields are left out, so a callback without a reason is byte-for-byte what it always was.
    local reason="${9:-}"
    local provider="${10:-}"
    local model="${11:-}"
    local vendor_code="${12:-}"
    if [[ -n "${DIRECT_CALLBACK_URL:-}" ]]; then
        # Every other report follows the session, and its token travels as an argument.
        [[ "$status" == started ]] || stop_leftover_processes
        local auth_args=()
        if [[ -n "${DIRECT_CALLBACK_TOKEN:-}" ]]; then
            auth_args=(-H "Authorization: Bearer ${DIRECT_CALLBACK_TOKEN}")
        fi
        # A worker's callback is its only way to leave a durable record of what happened, and it
        # gets exactly one chance at the end of a session that already cost real time and money -
        # a bare curl treats a rollout's brief connectivity gap the same as a permanent outage,
        # discarding the result and leaving the work stuck Running until the 24h stuck-work sweep
        # sees it. A rollout takes minutes, not seconds, so post_callback_with_backoff keeps trying
        # with a growing, capped delay for DIRECT_CALLBACK_RETRY_WINDOW_SECONDS (default fifteen
        # minutes) and still exits in bounded time when the callback URL is genuinely gone.
        local payload
        payload=$(jq -cn \
            --arg status "$status" \
            --arg detail "$detail" \
            --argjson inputTokens "$input_tokens" \
            --argjson outputTokens "$output_tokens" \
            --argjson costUsd "$cost" \
            --argjson durationMs "$duration" \
            --argjson cpuSeconds "$cpu_seconds" \
            --argjson memoryBytes "$memory_bytes" \
            --arg reason "$reason" \
            --arg provider "$provider" \
            --arg model "$model" \
            --arg vendorCode "$vendor_code" \
            --arg pushCategory "${PUSH_FAILURE_CATEGORY:-}" \
            --argjson verification "${VERIFICATION:-[]}" \
            '{status: $status, detail: $detail, inputTokens: $inputTokens, outputTokens: $outputTokens, costUsd: $costUsd, durationMs: $durationMs, cpuSeconds: $cpuSeconds, memoryBytes: $memoryBytes}
             + (if $reason == "" then {} else
                   {reason: $reason}
                   + (if $provider == "" then {} else {provider: $provider} end)
                   + (if $model == "" then {} else {model: $model} end)
                   + (if $vendorCode == "" then {} else {vendorCode: $vendorCode} end)
                end)
             + (if $status != "failed" or $pushCategory == "" then {} else
                   {pushFailure: {category: (if (["rejected-permission", "rejected-non-fast-forward", "rejected-hook", "auth-failed", "network", "unknown"] | index($pushCategory)) == null then "unknown" else $pushCategory end)}}
                end)
             + (if $status != "completed" or $verification == [] then {} else {verification: $verification} end)') || payload=''
        post_callback_with_backoff "${DIRECT_CALLBACK_URL}" "$payload" "${auth_args[@]}" \
            || log "Failed to report status '${status}' to ${DIRECT_CALLBACK_URL} after retries"
    fi
}

# Posts a worker's final callback and keeps trying, with a delay that doubles from one second up to
# DIRECT_CALLBACK_RETRY_MAX_DELAY_SECONDS (default 30), until DIRECT_CALLBACK_RETRY_WINDOW_SECONDS
# (default 900) have passed. The first argument is the URL, the second the JSON body, any others are
# extra curl arguments (the authorization header). Every attempt is bounded, so a TERM that arrives
# while waiting is acted on within a minute. An answer that says the request itself is wrong (400,
# 405, 409, 410, 413, 422) is final: trying again cannot change it. Returns 0 once the callback was
# accepted, 1 when it was refused for good or the window ran out.
post_callback_with_backoff() {
    local url="$1" payload="$2"
    shift 2
    local window="${DIRECT_CALLBACK_RETRY_WINDOW_SECONDS:-900}"
    local cap="${DIRECT_CALLBACK_RETRY_MAX_DELAY_SECONDS:-30}"
    local started="$SECONDS" delay=1 code status
    while true; do
        status=0
        code=$(printf '%s' "$payload" | curl -q -sS -o /dev/null -w '%{http_code}' --connect-timeout 5 --max-time 60 \
            -X POST "$url" -H 'Content-Type: application/json' "$@" --data-binary @- 2>/dev/null) || status=$?
        # A curl that reached the server prints the answer; one that could not has no answer to read.
        [[ "$status" -eq 0 && ( -z "$code" || "$code" == 2* ) ]] && return 0
        [[ "$status" -eq 0 ]] || code=000
        case "$code" in
            400|405|409|410|413|422)
                log "Callback to ${url} was refused with ${code}; it will not be retried"
                return 1
                ;;
        esac
        if (( SECONDS - started + delay > window )); then
            log "Callback to ${url} still answered ${code} after $((SECONDS - started))s; giving up"
            return 1
        fi
        log "Callback to ${url} answered ${code}; trying again in ${delay}s"
        sleep "$delay" &
        wait $! || true
        delay=$(( delay * 2 > cap ? cap : delay * 2 ))
    done
}

# Fetches a build failure's already-captured log into the workspace, when this unit of work was
# scheduled to investigate one (DIRECT_BUILD_LOG_URL set). Best-effort: the log capture and this
# work's dispatch are independent, eventually-consistent operations (Cratis/Stagehand#206), so a
# fetch failure here is logged and otherwise ignored - the agent's prompt always also names a
# fallback command for reading the log straight from GitHub.
fetch_build_log() {
    [[ -z "${DIRECT_BUILD_LOG_URL:-}" ]] && return 0

    local auth_args=()
    if [[ -n "${DIRECT_CALLBACK_TOKEN:-}" ]]; then
        auth_args=(-H "Authorization: Bearer ${DIRECT_CALLBACK_TOKEN}")
    fi

    mkdir -p /workspace/.logs
    # The harness's own file: left visible it could be committed, and delivery verification would
    # refuse a checkout with something uncommitted in it.
    if [[ -d /workspace/.git && -w /workspace/.git ]]; then
        mkdir -p /workspace/.git/info
        printf '%s\n' '/.logs/' >> /workspace/.git/info/exclude
    fi
    if curl -fsS --retry 6 --retry-max-time 90 --retry-connrefused --retry-all-errors \
        "${DIRECT_BUILD_LOG_URL}" "${auth_args[@]}" -o /workspace/.logs/build.log; then
        log "Captured build log written to .logs/build.log"
    else
        log "Could not fetch the captured build log from ${DIRECT_BUILD_LOG_URL} - continuing without it"
        rm -f /workspace/.logs/build.log
    fi
}

wrap_user_message() {
    jq -cn --arg text "$1" '{type: "user", message: {role: "user", content: [{type: "text", text: $text}]}}'
}

# The same envelope for text that lives in a file. Used for the prompt, which is routinely larger
# than a single argument may be: MAX_ARG_STRLEN is 128 KiB and the kernel refuses the whole execve
# past it, so `wrap_user_message "$(cat prompt)"` would fail exactly where passing the prompt as an
# environment variable already did. jq's --rawfile reads the file itself and never puts it on argv.
wrap_user_message_file() {
    jq -cn --rawfile text "$1" '{type: "user", message: {role: "user", content: [{type: "text", text: $text}]}}'
}

# Pi's RPC commands, for run_pi() below - a flat `{type, message}` shape rather than Claude's nested
# stream-json user-message envelope (wrap_user_message above). `prompt` starts a turn; `steer` queues
# text into one already running - see docs/rpc.md in @earendil-works/pi-coding-agent, verified against
# the real, installed 0.84.3 CLI.
wrap_pi_prompt() {
    jq -cn --arg text "$1" '{type: "prompt", message: $text}'
}

# As wrap_user_message_file, for Pi - see the note there for why the prompt is read from the file
# rather than passed as an argument.
wrap_pi_prompt_file() {
    jq -cn --rawfile text "$1" '{type: "prompt", message: $text}'
}

wrap_pi_steer() {
    jq -cn --arg text "$1" '{type: "steer", message: $text}'
}

# Parses the CPU time GNU `time -v` reported for the wrapped Claude CLI session out of its report
# file (Cratis/Stagehand#638) - "User time (seconds)" plus "System time (seconds)", summed. Prints 0
# when the file is missing or unparseable (time itself failed to run, say), so a report call always
# has a number to send rather than an empty argument.
claude_cpu_seconds_from_time_file() {
    local file="$1"
    [[ -f "$file" ]] || { echo 0; return; }
    awk -F': ' '
        /User time \(seconds\)/ { user = $2 }
        /System time \(seconds\)/ { sys = $2 }
        END { printf "%.3f", (user + 0) + (sys + 0) }
    ' "$file" 2>/dev/null || echo 0
}

# Parses the peak resident set size GNU `time -v` reported for the wrapped Claude CLI session out of
# its report file, converting from kbytes to bytes. Prints 0 when the file is missing or unparseable.
claude_memory_bytes_from_time_file() {
    local file="$1"
    [[ -f "$file" ]] || { echo 0; return; }
    awk -F': ' '/Maximum resident set size \(kbytes\)/ { printf "%d", ($2 + 0) * 1024 }' "$file" 2>/dev/null || echo 0
}

fail() {
    report failed "$1"
    exit 1
}

# Whether a failed session's own error text says the provider's quota, spend limit or credit is used
# up - as opposed to short-term throttling, which the CLIs retry themselves. A spent quota does not
# come back for hours or until someone tops it up, so the dispatching product should continue the
# work on another provider rather than retry this one; the failed callback says so with
# reason "quotaExhausted" (Cratis/AI#423). Prints the vendor's error code when the text carries one
# and returns 0; returns 1 otherwise. Only ever called on a session that already failed, so a
# successful summary that merely mentions a quota is never misread.
#
# The vendor codes and messages, and where each comes from:
#   enforced_spend_limit_reached - Anthropic, 429 rate_limit_error details.error_code when the
#                                  organization's spend limit is enforced (Cratis/AI#346)
#   insufficient_quota           - OpenAI and Azure OpenAI, 429 "You exceeded your current quota"
#                                  (https://platform.openai.com/docs/guides/error-codes/api-errors)
#   billing_hard_limit_reached   - OpenAI, "Billing hard limit has been reached"
#   credit balance is too low    - Anthropic, 400 invalid_request_error (https://docs.anthropic.com/en/api/errors)
# plus Claude Code's own words for a subscription allowance that has run out ("You've hit your
# limit", "You've hit your weekly limit", "Claude AI usage limit reached|<epoch>") - the same
# phrases the C# side's ProviderRateLimit already reads as the account's allowance rather than a
# request problem. The "hit your ... limit" form accepts only the qualifiers that list names
# (usage, weekly, 5-hour, session, opus, sonnet): any other word, as in "hit your rate limit" or
# "hit your token limit", is not the subscription allowance and is not read as a spent quota.
quota_exhaustion_code() {
    local text="${1,,}"
    local codes='(enforced_spend_limit_reached|insufficient_quota|billing_hard_limit_reached)'
    local messages='credit balance is too low|exceeded your current quota|hit your (usage |weekly |5-hour |session |opus |sonnet )?limit|(usage|weekly|5-hour|session) limit reached'
    if [[ "$text" =~ $codes ]]; then
        printf '%s' "${BASH_REMATCH[1]}"
        return 0
    fi
    [[ "$text" =~ $messages ]]
}


validate_workspace_mode() {
    case "${CRATIS_WORKSPACE_MODE:-}" in
        '') return 0 ;;
        host-prepared) ;;
        *) fail "[workspace] Unknown CRATIS_WORKSPACE_MODE '${CRATIS_WORKSPACE_MODE}' (expected 'host-prepared')" ;;
    esac
    [[ "${DIRECT_RUN_MODE:-}" != bundle-diff ]] || fail '[workspace] host-prepared cannot be combined with DIRECT_RUN_MODE=bundle-diff'
    local variable
    for variable in GITHUB_TOKEN GH_TOKEN DIRECT_PUSH_TOKEN_URL DIRECT_CLONE_CREDENTIALS \
        DIRECT_REPOSITORY_URL DIRECT_REPOSITORY_URLS DIRECT_REPOSITORY_CHECKOUTS DIRECT_REPOSITORY_CACHE DIRECT_BRANCH \
        DIRECT_FETCH_BRANCHES; do
        [[ -z "${!variable+x}" ]] || fail "[workspace] host-prepared mode refuses ${variable}"
    done
}

validate_host_prepared_workspace() {
    local path="$1" prefix='' segment resolved top
    [[ -n "$path" && "$path" == /* && "$path" != / ]] || fail '[workspace] An absolute non-root workspace is required'
    [[ "$path" != *$'\n'* && "$path" != *:* && "$path" != *,* ]] || fail '[workspace] Invalid workspace characters'
    [[ "$path" != *//* && "$path" != */ && "/${path#/}/" != */./* && "/${path#/}/" != */../* ]] || fail '[workspace] Workspace traversal is forbidden'
    local -a segments
    IFS=/ read -r -a segments <<< "${path#/}"
    for segment in "${segments[@]}"; do
        prefix="$prefix/$segment"
        [[ ! -L "$prefix" ]] || fail '[workspace] Workspace symlinks are forbidden'
    done
    [[ -d "$path" && -r "$path" && -w "$path" ]] || fail '[workspace] Workspace must be a readable writable directory'
    resolved=$(cd "$path" && pwd -P) || fail '[workspace] Cannot resolve workspace'
    [[ "$resolved" == "$path" ]] || fail '[workspace] Workspace must be canonical'
    top=$(git -c "safe.directory=$path" -C "$path" rev-parse --show-toplevel 2>/dev/null) || fail '[workspace] Workspace must be a git work tree'
    [[ "$top" == "$path" ]] || fail '[workspace] Workspace must be the git work-tree root'
}

prepare_host_workspace() {
    validate_host_prepared_workspace "$1"
    git config --global --add safe.directory "$1"
}

prepare_host_workspace_prompt() {
    [[ "${CRATIS_WORKSPACE_MODE:-}" == host-prepared ]] || return 0
    local prompt
    prompt=$(mktemp) || fail '[workspace] Cannot prepare host-workspace instructions'
    {
        printf '%s\n\n' 'Host-prepared workspace: leave results as uncommitted working-tree changes for the host to collect. Do not commit, stage, write refs, or change repository git configuration. Git metadata is mounted read-only.'
        cat "$PROMPT_FILE"
    } > "$prompt"
    PROMPT_FILE="$prompt"
}

# Definitions are available before startup validation; network git is bounded even on cache hits.
git_deadline_seconds() {
    local value="${CRATIS_GIT_DEADLINE_SECONDS:-600}"
    if [[ ! "$value" =~ ^[0-9]{1,4}$ ]] || (( 10#$value < 1 || 10#$value > 3600 )); then
        fail "[git-config] CRATIS_GIT_DEADLINE_SECONDS must be an integer 1-3600, got '$value'"
    fi
    printf '%s\n' "$value"
}

# Refused at startup like the git deadline, not after a session whose work it would then put at risk.
verify_deadline_seconds() {
    local value="${CRATIS_VERIFY_DEADLINE_SECONDS:-3600}"
    if [[ ! "$value" =~ ^[0-9]{1,5}$ ]] || (( 10#$value < 1 || 10#$value > 14400 )); then
        fail "[verify-config] CRATIS_VERIFY_DEADLINE_SECONDS must be an integer 1-14400, got '$value'"
    fi
    printf '%s\n' "$value"
}

configure_git_deadline() {
    GIT_DEADLINE_SECONDS=$(git_deadline_seconds) || exit 1
    GIT_TIMEOUT_BIN=$(command -v timeout || command -v gtimeout) || fail "[git-config] no 'timeout' available to bound git"
}

# Parses DIRECT_FETCH_BRANCHES into FETCH_BRANCHES, before anything is cloned: a name the run cannot
# honor is a dispatch error, reported as one rather than discovered by the agent halfway through a
# merge. Each entry is a branch name or, ending in `*`, a branch-name prefix. The names travel into
# refspecs and ls-remote patterns, so git's own branch-name rules decide what is valid; the explicit
# checks before it only make the common mistakes read as what they are.
validate_fetch_branches() {
    local value="${DIRECT_FETCH_BRANCHES:-}" entry name
    local -a entries
    FETCH_BRANCHES=()
    [[ "$value" != *[[:cntrl:]]* ]] || fail '[git-config] DIRECT_FETCH_BRANCHES must be space-separated branch names without control characters'
    read -r -a entries <<< "$value"
    for entry in "${entries[@]}"; do
        name="${entry%\*}"
        [[ -n "$name" ]] || fail "[git-config] DIRECT_FETCH_BRANCHES entry '${entry}' names no branch"
        [[ "$name" != -* && "$name" != *..* && "$name" != *\** ]] ||
            fail "[git-config] DIRECT_FETCH_BRANCHES entry '${entry}' is not a valid branch name"
        # A prefix is checked as the shortest branch it could match, so 'direct/' passes as 'direct/x'.
        [[ "$entry" == "$name" ]] || name="${name}x"
        git check-ref-format --branch "$name" > /dev/null 2>&1 ||
            fail "[git-config] DIRECT_FETCH_BRANCHES entry '${entry}' is not a valid branch name"
        FETCH_BRANCHES+=("$entry")
    done
}

# The tool server is reached by URL from the bridge process; anything but http(s) is not an MCP
# endpoint the bridge can speak to, and without the callback token it could only be called
# anonymously - a dispatch error either way, so the run fails before the agent starts.
validate_direct_tools() {
    [[ -n "${DIRECT_TOOLS_MCP_URL:-}" ]] || return 0
    [[ "$DIRECT_TOOLS_MCP_URL" =~ ^https?://[^[:space:][:cntrl:]]+$ ]] ||
        fail '[mcp] DIRECT_TOOLS_MCP_URL must be an http or https URL'
    [[ -n "${DIRECT_CALLBACK_TOKEN:-}" ]] || fail '[mcp] DIRECT_TOOLS_MCP_URL requires DIRECT_CALLBACK_TOKEN'
}

validate_workspace_mode
if [[ "${CRATIS_WORKSPACE_MODE:-}" == host-prepared ]]; then
    [[ "${CRATIS_WORKSPACE_PATH:-}" == /workspace ]] || fail '[workspace] CRATIS_WORKSPACE_PATH must be /workspace'
elif [[ "${DIRECT_RUN_MODE:-}" != bundle-diff ]]; then
    configure_git_deadline
    VERIFY_DEADLINE_SECONDS=$(verify_deadline_seconds) || exit 1
fi

# Bundle mode never accepts a repository credential or a remote checkout input, even an empty one.
if [[ "${DIRECT_RUN_MODE:-}" == bundle-diff ]]; then
    for variable in GITHUB_TOKEN GH_TOKEN DIRECT_PUSH_TOKEN_URL DIRECT_CLONE_CREDENTIALS \
        DIRECT_REPOSITORY_URL DIRECT_REPOSITORY_URLS DIRECT_REPOSITORY_CHECKOUTS DIRECT_BRANCH DIRECT_FETCH_BRANCHES; do
        [[ -z "${!variable+x}" ]] || fail "Bundle-diff mode refuses ${variable}"
    done
    [[ -n "${DIRECT_BUNDLE_URL:-}" && -n "${DIRECT_RESULT_URL:-}" ]] || fail "Bundle-diff mode requires DIRECT_BUNDLE_URL and DIRECT_RESULT_URL"
fi

# Restricted investigations must not inherit a general token or any push refresh route.
if [[ -n "${DIRECT_REPOSITORY_CHECKOUTS:-}" ]]; then
    [[ -n "${DIRECT_CLONE_CREDENTIALS:-}" ]] || fail "Clone-read credentials are missing"
    [[ -z "${GITHUB_TOKEN:-}${GH_TOKEN:-}${DIRECT_PUSH_TOKEN_URL:-}" ]] || fail "Restricted checkout received write-capable authentication"
    # Its credentials name exactly the repositories it may read; extra branches are not part of that.
    [[ -z "${DIRECT_FETCH_BRANCHES+x}" ]] || fail "[git-config] Restricted checkout refuses DIRECT_FETCH_BRANCHES"
    git config --global credential.helper ''
    git config --global credential.useHttpPath true
    # Resolve only the exact HTTPS repository path; never offer a token for another repository.
    # shellcheck disable=SC2016
    git config --global --add credential.helper '!f() { [ "$1" = get ] || exit 0; protocol= host= path=; while IFS="=" read -r key value; do case "$key" in protocol) protocol=$value;; host) host=$value;; path) path=$value;; esac; done; [ "$protocol" = https ] && [ "$host" = github.com ] || exit 0; token=$(printf "%s" "$DIRECT_CLONE_CREDENTIALS" | jq -er --arg url "https://$host/$path" "map(select(.url == \$url)) | if length == 1 then .[0].token else empty end") || exit 0; printf "username=x-access-token\\npassword=%s\\n" "$token"; }; f'
elif [[ -n "${GITHUB_TOKEN:-}" ]]; then
    # The single quotes are the security property, not an oversight: ${GITHUB_TOKEN} must reach
    # ~/.gitconfig *unexpanded* so the shell git spawns resolves it per invocation. Expanding it
    # here would write the installation token into the git config file in plaintext.
    # shellcheck disable=SC2016
    git config --global credential.helper '!f() { echo "username=x-access-token"; echo "password=${GITHUB_TOKEN}"; }; f'
fi
validate_fetch_branches
validate_direct_tools
if [[ -n "${DIRECT_GIT_USER_NAME:-}" ]]; then
    git config --global user.name "${DIRECT_GIT_USER_NAME}"
fi
if [[ -n "${DIRECT_GIT_USER_EMAIL:-}" ]]; then
    git config --global user.email "${DIRECT_GIT_USER_EMAIL}"
fi

# Operational access, when the deployment granted any. kubectl and helm read the credential
# from tmpfs through KUBECONFIG, written 0600 because it carries a cluster credential.
configure_kubernetes_access() {
    [[ -n "${DIRECT_KUBECONFIG:-}" ]] || return 0
    local scratch previous_umask
    scratch=$(credential_scratch_dir) || { log "Could not configure Kubernetes access"; return 0; }
    previous_umask=$(umask)
    umask 077
    if ! printf '%s\n' "${DIRECT_KUBECONFIG}" > "$scratch/kubeconfig"; then
        umask "$previous_umask"
        log "Could not configure Kubernetes access"
        return 0
    fi
    chmod 600 "$scratch/kubeconfig"
    umask "$previous_umask"
    export KUBECONFIG="$scratch/kubeconfig"
    if [[ -n "${DIRECT_KUBE_NAMESPACE:-}" ]]; then
        kubectl config set-context --current --namespace "${DIRECT_KUBE_NAMESPACE}" >/dev/null 2>&1 \
            || log "Could not set the current namespace to ${DIRECT_KUBE_NAMESPACE}"
    fi
    log "Kubernetes access configured"
}

configure_kubernetes_access

if [[ -n "${DOCKER_HOST:-}" ]]; then
    log "Docker access configured (${DOCKER_HOST})"
fi

# Route the agent's shell commands through rtk - installs the hook that transparently prefixes
# supported commands, minimizing token consumption. Never prompt on the worker's steering stdin;
# older images without timeout still initialize non-interactively.
if command -v timeout >/dev/null 2>&1; then
    timeout -k 2s 10s rtk init -g --auto-patch </dev/null
else
    rtk init -g --auto-patch </dev/null
fi || log "rtk init failed - continuing without token optimization"

# The container-local Headroom proxy the session's model requests are routed through when the
# Direct asked for it (DIRECT_HEADROOM, issue #556). rtk trims what the shell hands the agent;
# this trims what the agent hands the model.
#
# A function rather than something started here, because the harness path that uses it starts several
# minutes after this point - a clone, possibly of a large repository, sits in between - and there is
# nothing to gain from having a proxy idling through it.
#
# Every failure path returns non-zero and leaves the caller to carry on without it. That is the same
# contract `rtk init` above has: a token-optimization layer that cannot start is a smaller problem
# than a unit of work that did not run.
#
# Arguments are forwarded verbatim to `headroom proxy`, appended after this function's own flags -
# used by run_pi() to point the proxy's upstream at a non-default endpoint (--openai-api-url) for the
# direct-openai-compatible provider, where the real endpoint is a Direct-configured gateway
# rather than a fixed vendor URL. Every other caller passes none.
HEADROOM_PORT=8787
HEADROOM_PID=""

start_headroom() {
    [[ "${DIRECT_HEADROOM:-}" == "1" ]] || return 1
    command -v headroom >/dev/null 2>&1 || {
        log "DIRECT_HEADROOM is set but headroom is not in this image - continuing without it"
        return 1
    }

    # --mode cache freezes prior turns so the provider's prefix cache still hits; token mode may
    # rewrite them for more compression, and for a Claude Code session that leans as hard on prompt
    # caching as this one does, the lost cache hits would swamp what the compression saved.
    # The semantic cache is off deliberately: answering a "similar" request with a previous response
    # is a correctness hazard in a coding agent, and inside a single-session throwaway container it
    # could only ever serve itself anyway. Rate limiting is off because pacing already happens in the
    # Direct (Direct:Scheduling) and at the provider - a third limiter can only add stalls
    # nothing explains.
    headroom proxy --host 127.0.0.1 --port "$HEADROOM_PORT" \
        --mode cache --no-cache --no-rate-limit \
        --log-file /tmp/headroom.jsonl "$@" > /tmp/headroom.log 2>&1 &
    HEADROOM_PID=$!

    # /readyz answers 503 until every enabled subsystem is actually up, so it is polled rather than
    # slept against. The `kill -0` is what keeps a proxy that died on startup from costing the full
    # wait before the run gives up on it.
    local waited=0
    until curl -fsS -m 2 "http://127.0.0.1:${HEADROOM_PORT}/readyz" >/dev/null 2>&1; do
        if ! kill -0 "$HEADROOM_PID" 2>/dev/null || [[ $waited -ge 120 ]]; then
            log "Headroom proxy did not become ready - continuing without it"
            sed 's/^/[headroom] /' /tmp/headroom.log 2>/dev/null | tail -20
            kill "$HEADROOM_PID" 2>/dev/null || true
            HEADROOM_PID=""
            return 1
        fi
        sleep 0.5
        waited=$((waited + 1))
    done

    log "Headroom proxy ready on 127.0.0.1:${HEADROOM_PORT}"
}

# What the proxy did for this session, from its own counters - logged rather than reported, because
# the effect that matters is already in the numbers the Direct records: the input tokens and cost
# on the callback come from the harness's own result event, which is what the provider actually
# billed *after* compression. Then the proxy is stopped, so nothing is left running behind the push.
stop_headroom() {
    [[ -n "$HEADROOM_PID" ]] || return 0
    log "Headroom: $(curl -fsS -m 5 "http://127.0.0.1:${HEADROOM_PORT}/stats" 2>/dev/null \
        | jq -c '{mode: .summary.mode, requests: .summary.api_requests, tokensSaved: .summary.compression.total_tokens_saved_all_layers, costSavedUsd: .summary.cost.total_saved_usd}' 2>/dev/null \
        || echo 'stats unavailable')"
    kill "$HEADROOM_PID" 2>/dev/null || true
    HEADROOM_PID=""
}

# Every checkout this container works in, as "<dest>|<sha it started from>|<url>" triples. The
# starting sha is what makes "the agent committed something" answerable without guessing: there is
# no upstream to compare against on a branch that has never been pushed, and an empty branch pushed
# anyway would litter the remote with one dead ref per run that did nothing.
WORKSPACES=()
# What this run pushed, as "<dest>|<sha it started from>|<sha pushed>|<url>", for verify_workspaces.
PUSHED_WORKSPACES=()
# First push failure wins, including across retries and callback-free exit/termination traps.
# report() sends only the validated category on failed callbacks: pushFailure: {category}.
# There is no worker identity in the harness; DIRECT_WORK_ID identifies scheduled work, not a worker.
PUSH_FAILURE_CATEGORY=""

# The process id of the running agent session, while there is one - see run_claude_code/run_pi
# below. Only the termination trap reads it, to stop the agent making further commits while the
# push it is about to do is in flight.
AGENT_PID=""
# The running delivery verification, while there is one, for the same trap and the same reason.
VERIFY_PID=""
# What verify_workspaces found, as the JSON array report() adds to a completed callback.
VERIFICATION="[]"
BUNDLE_CURL_PID=""
BUNDLE_RESULT_DELIVERED=0

remember_workspace() {
    local dest="$1" url="$2"
    WORKSPACES+=("${dest}|$(git -C "$dest" rev-parse HEAD 2>/dev/null || echo '')|${url}")
}

# Ends whatever the agent left running. A process it started in the background outlives its session,
# runs as this same user, and could read a credential out of the environment or arguments of the
# commands that use one below. Only as PID 1, where every other process belongs to this container.
stop_leftover_processes() {
    [[ $$ -eq 1 ]] || return 0
    kill -KILL -1 2>/dev/null || true
}

# Obtain a new installation token for the push. Never fall back to the dispatch-time token: a
# long-running session may have outlived it. Curl's body is kept out of logs even on HTTP errors.
refresh_git_token() {
    local url="${DIRECT_PUSH_TOKEN_URL:-}" response token
    if [[ "$url" != http://* && "$url" != https://* ]] || [[ -z "${DIRECT_CALLBACK_TOKEN:-}" ]]; then
        log "Cannot refresh GitHub token: push-token URL or callback credential is missing/invalid"
        return 1
    fi
    # Without the agent's home: a ~/.curlrc or ~/.jq it left there would handle this answer.
    if ! response=$(HOME=/nonexistent curl -q -fsS --retry 6 --retry-max-time 90 --retry-connrefused --retry-all-errors \
        -X POST -H "Authorization: Bearer ${DIRECT_CALLBACK_TOKEN}" "$url"); then
        log "Could not refresh GitHub token before push"
        return 1
    fi
    token=$(HOME=/nonexistent jq -er '.token | select(type == "string" and length > 0)' <<<"$response") || {
        log "Direct returned an invalid GitHub token"
        return 1
    }
    if [[ "$token" == *[$'\r\n']* ]]; then
        log "Direct returned an invalid GitHub token"
        return 1
    fi
    GITHUB_TOKEN="$token"
}

# Pushes one commit from an empty repository of the harness's own that borrows the checkout's objects.
#
# The checkout and the global git configuration are the agent's to write, and a push from there runs
# them with the token at hand: a pre-push hook, a credential helper, a url.insteadOf that sends it to
# another host. Nothing but the commit is taken from the checkout.
push_commit() {
    local dest="$1" url="$2" head="$3" clean objects shallow status=0
    clean=$(mktemp -d "${TMPDIR:-/tmp}/push.XXXXXX") || return 1
    objects=$(git -C "$dest" rev-parse --path-format=absolute --git-path objects) &&
        shallow=$(git -C "$dest" rev-parse --path-format=absolute --git-path shallow) &&
        GIT_CONFIG_GLOBAL=/dev/null git init -q --bare --template= \
            --object-format="$(git -C "$dest" rev-parse --show-object-format)" "$clean" &&
        mkdir -p "$clean/objects/info" &&
        printf '%s\n' "$objects" > "$clean/objects/info/alternates" || status=$?
    if [[ "$status" -eq 0 && -f "$shallow" ]]; then
        cp "$shallow" "$clean/shallow" || status=$?
    fi
    if [[ "$status" -eq 0 ]]; then
        # The single quotes keep the token out of the arguments; the helper expands it when git asks.
        # shellcheck disable=SC2016
        HOME=/nonexistent GIT_CONFIG_GLOBAL=/dev/null GITHUB_TOKEN="${GITHUB_TOKEN:-}" git -C "$clean" \
            -c core.hooksPath=/dev/null -c credential.helper= \
            -c credential.helper='!f() { echo "username=x-access-token"; echo "password=${GITHUB_TOKEN}"; }; f' \
            push "$url" "${head}:refs/heads/${DIRECT_BRANCH}" || status=$?
    fi
    rm -rf "$clean"
    return "$status"
}

# Pushes whatever the agent committed, while the checkout still exists.
#
# This runs in the harness rather than being left to the agent, because the agent forgetting to push
# is indistinguishable from the agent having nothing to push - and the checkout dies with the
# container, so anything committed and not pushed is destroyed with it. That is not hypothetical: it
# is how an entire implementation run's work was lost, with the run still reporting success. Pushing
# here happens on every exit path - success, failure, and the signals a stopped or evicted container
# is killed with (see the traps below) - so a run that went wrong still leaves its commits somewhere
# a person can look at them.
#
# Safe to call more than once, which is what makes the traps below cheap: a workspace whose head has
# already been pushed records that head as its new starting point, so the next call has nothing to
# do for it. A push that *failed* records nothing, so it is retried instead.
push_workspaces() {
    [[ "${CRATIS_WORKSPACE_MODE:-}" != host-prepared ]] || return 0
    [[ "${DIRECT_RUN_MODE:-}" != bundle-diff ]] || return 0
    # Clone-only investigations never publish, even if an agent makes local commits.
    [[ -z "${DIRECT_REPOSITORY_CHECKOUTS:-}" ]] || return 0
    [[ -z "${DIRECT_BRANCH:-}" ]] && return 0
    [[ ${#WORKSPACES[@]} -eq 0 ]] && return 0
    local index entry dest started_at url head push_stderr failed=0
    stop_leftover_processes
    for index in "${!WORKSPACES[@]}"; do
        entry="${WORKSPACES[$index]}"
        [[ -z "$entry" ]] && continue
        IFS='|' read -r dest started_at url <<<"$entry"
        head=$(git -C "$dest" rev-parse HEAD 2>/dev/null || echo '')
        if [[ -z "$head" || "$head" == "$started_at" ]]; then
            log "Nothing new committed in ${dest} - not pushing ${DIRECT_BRANCH}"
            continue
        fi

        if ! refresh_git_token; then
            PUSH_FAILURE_CATEGORY="${PUSH_FAILURE_CATEGORY:-auth-failed}"
            log "FAILED to prepare push of ${DIRECT_BRANCH} from ${dest}"
            failed=1
            continue
        fi

        # Pushed to the URL rather than to the "origin" remote, and with an explicit refspec.
        # A checkout taken from the shared repository cache inherits that cache's config, and the
        # cache is a --mirror clone - so "git push origin <branch>" there dies with
        # "fatal: --mirror can't be combined with refspecs" and the run's commits are lost. Naming
        # the URL sidesteps the mirror configuration entirely, and works the same for an ordinary
        # clone, so both checkout paths push identically.
        # mktemp creates a private (0600) file in the worker's scratch area. Git stderr may
        # contain credentials: replay it only to the worker console, never to report()/detail.
        if ! push_stderr=$(mktemp "${TMPDIR:-/tmp}/push-stderr.XXXXXX"); then
            PUSH_FAILURE_CATEGORY="${PUSH_FAILURE_CATEGORY:-unknown}"
            log "FAILED to capture push diagnostics from ${dest}"
            failed=1
            continue
        fi
        if push_commit "$dest" "$url" "$head" 2>"$push_stderr"; then
            cat "$push_stderr" >&2
            log "Pushed ${DIRECT_BRANCH} from ${dest}"
            PUSHED_WORKSPACES+=("${dest}|${started_at}|${head}|${url}")
            WORKSPACES[index]="${dest}|${head}|${url}"
        else
            cat "$push_stderr" >&2
            PUSH_FAILURE_CATEGORY="${PUSH_FAILURE_CATEGORY:-$(classify_push_failure < "$push_stderr")}"
            log "FAILED to push ${DIRECT_BRANCH} from ${dest} - the work in this checkout is about to be lost"
            failed=1
        fi
        rm -f "$push_stderr"
    done
    return "$failed"
}

# Adds the checkouts whose work branch an earlier run already pushed and this one left as it was. A
# retry that finds nothing more to commit still asks for that branch to be delivered, and without an
# entry nobody could tell that its gates never passed.
remember_published_branches() {
    [[ -n "${DIRECT_BRANCH:-}" ]] || return 0
    local entry dest head url published
    for entry in ${WORKSPACES[@]+"${WORKSPACES[@]}"}; do
        IFS='|' read -r dest head url <<<"$entry"
        [[ " ${PUSHED_WORKSPACES[*]-}" != *" ${dest}|"* ]] || continue
        published=$(git -C "$dest" rev-parse --verify --quiet "refs/remotes/origin/${DIRECT_BRANCH}^{commit}") || continue
        [[ -n "$head" && "$published" == "$head" ]] || continue
        # A branch the default branch already contains holds nothing to deliver.
        ! git -C "$dest" merge-base --is-ancestor "$head" refs/remotes/origin/HEAD 2>/dev/null || continue
        PUSHED_WORKSPACES+=("${dest}|${head}|${head}|${url}")
    done
}

# Runs the repository's own delivery verification over what a finished session pushed, and records one
# entry per repository for the completed callback that follows:
#
#   verified    - the gates passed for exactly the reported commit
#   failed      - a gate failed, the work is not all committed, or the verifier itself broke
#   timed-out   - CRATIS_VERIFY_DEADLINE_SECONDS passed first
#   unavailable - the repository has no delivery verifier
#
# It informs and never decides: the dispatching product chooses whether a pull request is opened. It
# runs after the push because the builds it starts can take the whole container down with them - a
# memory or disk limit leaves no trap time to push in - and before the callback because that is what
# the product acts on.
#
# The gates are the repository's code, including what the agent just wrote, so their environment
# carries no credential; the result is evidence of a local build, not a security boundary.
verify_workspaces() {
    VERIFICATION="[]"
    local script=.cratis/ai/hooks/scripts/cratis-verify-delivery.mjs
    local entry dest started_at head url status outcome updated verify_started
    stop_callback_broker
    remember_published_branches
    for entry in ${PUSHED_WORKSPACES[@]+"${PUSHED_WORKSPACES[@]}"}; do
        IFS='|' read -r dest started_at head url <<<"$entry"
        if [[ -f "$dest/$script" ]]; then
            log "Verifying ${dest}"
            status=0
            verify_started=$SECONDS
            # In the background and waited for, so a TERM is acted on at once instead of when the
            # gates finish. The container's steering stdin is not theirs to read.
            env -u KUBECONFIG "$GIT_TIMEOUT_BIN" --kill-after=10 "$VERIFY_DEADLINE_SECONDS" \
                node "$dest/$script" --directory "$dest" < /dev/null 3<&- 2>&1 &
            VERIFY_PID=$!
            wait "$VERIFY_PID" || status=$?
            VERIFY_PID=""
            # 137 is also what the kernel's OOM killer leaves behind; it is a timeout only when the
            # time was in fact used up (SECONDS counts whole seconds, hence the one subtracted).
            if [[ "$status" -eq 0 && "$(git -C "$dest" rev-parse HEAD 2>/dev/null)" == "$head" ]]; then
                outcome=verified
            elif [[ "$status" -eq 124 ]] ||
                { [[ "$status" -eq 137 ]] && (( SECONDS - verify_started >= 10#$VERIFY_DEADLINE_SECONDS - 1 )); }; then
                outcome=timed-out
            else
                outcome=failed
            fi
        elif git -C "$dest" cat-file -e "${started_at}:${script}" 2>/dev/null; then
            log "The delivery verifier was removed from ${dest} during this run"
            outcome=failed
        else
            outcome=unavailable
        fi
        log "Delivery verification of ${dest} at ${head}: ${outcome}"
        updated=$(jq -cn --argjson entries "$VERIFICATION" --arg repository "$(git_safe_url "$url")" \
            --arg commit "$head" --arg status "$outcome" \
            '$entries + [{repository: $repository, commit: $commit, status: $status}]') && VERIFICATION="$updated"
    done
    return 0
}

# What a stopped or evicted worker runs before it goes away.
#
# The Direct stops a worker whenever it sweeps stuck work or a person stops a unit of work by
# hand (Work/Scheduling/WorkDispatcher.cs -> IWorkerRuntime.Stop), and Kubernetes evicts pods for
# reasons of its own - a drained node, a preempted spot instance. All of those arrive as SIGTERM
# to this process, followed by SIGKILL once the grace period runs out
# (KubernetesWorkerRuntime sets TerminationGracePeriodSeconds to leave room for the push below).
# Without this trap the commits made in the container's checkouts are simply destroyed with it,
# which is the one outcome the whole harness-side push exists to prevent.
#
# The agent is killed first so it cannot commit into a checkout mid-push, and the push is best
# effort: whatever is reachable from HEAD at this moment reaches the remote, and anything committed
# after it does not - still strictly better than losing all of it.
on_termination() {
    local signal="$1" number="$2"
    if [[ "${DIRECT_RUN_MODE:-}" == bundle-diff ]]; then
        trap '' TERM INT
        log "Received SIG${signal} - preserving the bundle result before exit"
        [[ -z "$BUNDLE_CURL_PID" ]] || stop_bundle_agent "$BUNDLE_CURL_PID"
        BUNDLE_CURL_PID=""
        [[ -z "$AGENT_PID" ]] || stop_bundle_agent "$AGENT_PID"
        [[ -z "$HEADROOM_PID" ]] || kill "$HEADROOM_PID" 2>/dev/null || true
        stop_pipe_holder
        if [[ "${BUNDLE_READY:-}" == 1 && "$BUNDLE_RESULT_DELIVERED" == 0 ]]; then
            deliver_bundle_result Cancelled "Worker cancelled" || log "Could not deliver the Cancelled result"
        fi
        exit $((128 + number))
    fi
    log "Received SIG${signal} - pushing what has been committed before this container goes away"
    if [[ -n "$AGENT_PID" ]]; then
        kill "$AGENT_PID" 2>/dev/null || true
    fi
    if [[ -n "$VERIFY_PID" ]]; then
        kill "$VERIFY_PID" 2>/dev/null || true
    fi
    if [[ -n "$HEADROOM_PID" ]]; then
        kill "$HEADROOM_PID" 2>/dev/null || true
    fi
    stop_pipe_holder
    stop_callback_broker
    push_workspaces || log "Could not preserve all committed work before termination"

    # The conventional exit status for a shell killed by a signal, so whatever reads this container's
    # exit code sees "terminated by SIGTERM" rather than a plain failure.
    exit $((128 + number))
}

# EXIT covers every ordinary way out of this script, including `fail` and the harness paths' own
# `exit 1` - the explicit pushes further down must happen before reporting completion.
# A failed push on any exit path must never turn a successful process exit green.
on_exit() {
    local status="$1"
    stop_callback_broker
    if ! push_workspaces; then
        log "Could not preserve all committed work on exit"
        [[ "$status" -ne 0 ]] || status=1
    fi
    trap - EXIT
    exit "$status"
}
trap 'on_exit $?' EXIT
trap 'on_termination TERM 15' TERM
trap 'on_termination INT 2' INT

# The container's real stdin, dup'd to a file descriptor that survives into background jobs.
#
# Bash (POSIX async-list behavior, no job control in a non-interactive shell) redirects fd 0 of
# every background command from /dev/null - so the harness feeders below, whose job is to forward
# steering lines arriving on the container's stdin into the running session, read /dev/null when
# they inherit stdin naively: instant EOF, the feeder exits, the pipe it was feeding closes, and
# the CLI sees stdin end underneath it mid-turn. Pi's RPC mode treats that as the client going
# away and exits 0 before a single assistant event ("exited with 0 before settling" - every
# Pi-harness worker ever dispatched died exactly there); the Claude CLI merely finishes its turn,
# which is why that path looked healthy while quietly never receiving a single steering line.
#
# A dup'd fd is not fd 0 and is not touched by the redirection, so `read -u 3` in the feeders
# blocks on the container's actual stdin - held open by the runtime (Docker OpenStdin, the
# Kubernetes Job's Stdin = true) until the pod goes away, and closed with a read failure in a
# container that has none, where the feeders exit and the pipe holders below keep the session
# alive regardless.
#
# No stderr suppression on the exec itself: `exec 3<&0 2>/dev/null` would silence the whole
# script's stderr for good - one error line from a closed fd 0 is the cheaper failure.
exec 3<&0 || true

# The PID of the process holding a harness pipe's write end open for a session's whole lifetime -
# see the harness functions for why that holder exists and what it is for.
PIPE_HOLDER_PID=""

# Stops the pipe holder of the running session, if any - called wherever a session ends (normally,
# on failure, or by signal) so the holder can never outlive the CLI it was holding the pipe for.
stop_pipe_holder() {
    [[ -n "$PIPE_HOLDER_PID" ]] || return 0
    kill "$PIPE_HOLDER_PID" 2>/dev/null || true
    PIPE_HOLDER_PID=""
}

# Clones a repository into a workspace directory. Borrows the objects of a cached bare mirror under
# DIRECT_REPOSITORY_CACHE via `git clone --shared` when one already exists for it, then brings
# that clone current from the remote. Falls back to an ordinary `git clone` otherwise: no cache
# configured at all (every non-Kubernetes/local run), or this is the first time this particular
# repository is needed and the cache does not have an entry for it yet.
#
# Nothing here writes to the cache, and nothing here can: the volume is mounted read-only in this
# container. The Direct's own backend process is its single writer, reacting to GitHub push
# webhooks (see Source/Direct/Repositories/Caching), and it runs `git` inside those mirrors with
# far more privilege than this container has - so a mirror this container could write would be a
# mirror this container could use to run code over there.
git_safe_url() {
    printf '%s' "$1" | sed -E 's#(://)[^/@]*@#\1#'
}

git_timeout_detail() {
    printf '[git-timeout] git %s %s exceeded the %ss deadline (CRATIS_GIT_DEADLINE_SECONDS) and was stopped' \
        "$1" "$(git_safe_url "$2")" "$GIT_DEADLINE_SECONDS"
}

run_git_bounded() {
    local label="$1" stderr status=0 started_at elapsed
    shift
    GIT_AUTH_FAILED=false
    stderr=$(mktemp) || fail '[git-config] Cannot capture git diagnostics'
    started_at=$(date +%s)
    if [[ -n "${GIT_CAPTURE_FILE:-}" ]]; then
        "$GIT_TIMEOUT_BIN" --kill-after=10 "$GIT_DEADLINE_SECONDS" git "$@" < /dev/null > "$GIT_CAPTURE_FILE" 2> "$stderr" || status=$?
    else
        "$GIT_TIMEOUT_BIN" --kill-after=10 "$GIT_DEADLINE_SECONDS" git "$@" < /dev/null 2> "$stderr" || status=$?
    fi
    # date has whole-second precision: subtract one to avoid mistaking a second-boundary
    # crossing for a full elapsed second. timeout's KILL grace is ten seconds.
    elapsed=$(( $(date +%s) - started_at - 1 ))
    # Git itself may include the URL in diagnostics. Never replay userinfo from it.
    sed -E 's#(://)[^/@[:space:]]*@#\1#g' "$stderr" >&2
    if grep -Eq 'terminal prompts disabled|could not read (Username|Password)|Authentication failed' "$stderr"; then
        GIT_AUTH_FAILED=true
        log "git ${label} needs a credential but none is available (GITHUB_TOKEN missing or rejected); terminal prompts are disabled"
    fi
    rm -f "$stderr"
    if [[ "$status" -eq 124 ]] || { [[ "$status" -eq 137 ]] && (( elapsed >= 10#$GIT_DEADLINE_SECONDS )); }; then
        log "git ${label} exceeded the ${GIT_DEADLINE_SECONDS}s deadline and was stopped"
        return 124
    fi
    return "$status"
}

clone_failure_detail() {
    if [[ "${GIT_AUTH_FAILED:-false}" == true ]]; then
        printf '[git-auth] Could not clone %s: no usable credential (terminal prompts are disabled)' "$(git_safe_url "$1")"
    else
        printf 'Could not clone %s' "$(git_safe_url "$1")"
    fi
}

# The same wording clone_failure_detail uses, for git network calls other than the clone itself.
git_failure_detail() {
    if [[ "${GIT_AUTH_FAILED:-false}" == true ]]; then
        printf '[git-auth] %s %s: no usable credential (terminal prompts are disabled)' "$1" "$(git_safe_url "$2")"
    else
        printf '%s %s' "$1" "$(git_safe_url "$2")"
    fi
}

# Decides where DIRECT_BRANCH starts in a checkout, as WORK_BRANCH_START: the remote's branch when
# it already exists there, empty for "wherever the checkout already is" (the default branch).
#
# The branch exists already whenever the Direct comes back to work it has published before - a
# pull request needing another round, an earlier attempt being continued. Creating it from the
# default branch then made the harness's push (never forced) a non-fast-forward, and the run's
# commits were refused. Starting from the remote's tip makes that push an ordinary fast-forward,
# which is what updates the existing pull request. The agent cannot do this itself: it holds no
# provider credential and never touches the network (Direct DR-039).
#
# Asked of the remote, with the harness's own token, rather than read from the checkout: a checkout
# taken from the repository cache only knows the mirror's last refresh. When the remote cannot be
# asked at all, the checkout's own copy of the branch is the best evidence left - a push may still
# fast-forward from it - and the default branch is used only when there is not even that.
start_work_branch() {
    local dest="$1" url="$2"
    local branch_ref="refs/heads/${DIRECT_BRANCH}" tracking="refs/remotes/origin/${DIRECT_BRANCH}"
    local capture listing status=0
    WORK_BRANCH_START=""
    capture=$(mktemp) || fail '[git-config] Cannot capture git output'
    GIT_CAPTURE_FILE="$capture" GITHUB_TOKEN="${GITHUB_TOKEN:-}" run_git_bounded ls-remote ls-remote --heads "$url" "$branch_ref" || status=$?
    listing=$(cat "$capture")
    rm -f "$capture"
    [[ "$status" -ne 124 ]] || fail "$(git_timeout_detail ls-remote "$url")"
    if [[ "$status" -eq 0 ]]; then
        # ls-remote matches patterns by their tail; only the exact ref counts.
        if ! printf '%s\n' "$listing" | awk -F'\t' -v ref="$branch_ref" '$2 == ref { found=1 } END { exit !found }'; then
            log "${DIRECT_BRANCH} does not exist on $(git_safe_url "$url") yet - starting it from the default branch"
            return 0
        fi
        GITHUB_TOKEN="${GITHUB_TOKEN:-}" run_git_bounded fetch -C "$dest" fetch --quiet --no-tags "$url" "+${branch_ref}:${tracking}" || status=$?
        [[ "$status" -ne 124 ]] || fail "$(git_timeout_detail fetch "$url")"
        if [[ "$status" -eq 0 ]]; then
            WORK_BRANCH_START="$tracking"
            log "${DIRECT_BRANCH} already exists on $(git_safe_url "$url") - continuing from it"
            return 0
        fi
    fi
    if git -C "$dest" rev-parse --verify --quiet "${tracking}^{commit}" > /dev/null; then
        WORK_BRANCH_START="$tracking"
        log "Could not ask $(git_safe_url "$url") for ${DIRECT_BRANCH} - continuing from the checkout's own copy of it"
    else
        log "Could not ask $(git_safe_url "$url") for ${DIRECT_BRANCH} - starting it from the default branch"
    fi
}

clone_into_workspace() {
    local url="$1" dest="$2"
    local without_suffix="${url%.git}"
    local name="${without_suffix##*/}"
    local rest="${without_suffix%/*}"
    local owner="${rest##*/}"
    local cache_repo="" mapping_url mapping_path
    while IFS=$'\t' read -r mapping_url mapping_path; do
        if [[ "$mapping_url" == "$url" && -n "$mapping_path" ]]; then
            cache_repo="$mapping_path"
            break
        fi
    done <<< "${CRATIS_WORKER_REPOSITORY_MIRRORS:-}"

    if [[ -n "$cache_repo" && -d "$cache_repo/objects" && -d "$cache_repo/refs" && -f "$cache_repo/HEAD" ]] &&
        [[ "$(git -c safe.directory="$cache_repo" --git-dir="$cache_repo" rev-parse --is-bare-repository 2>/dev/null)" == true ]]; then
        # What the work branch is created from. Empty means "wherever the checkout already is",
        # which is what an existing checkout and a failed refresh both fall back to.
        local -a start_point=()

        if [[ ! -d "$dest/.git" ]]; then
            log "Using the cached clone of ${owner}/${name}"

            # The mirror is owned by the backend's user, not this container's, and git refuses to
            # operate on a repository owned by somebody else ("dubious ownership"). Trust exactly
            # this one directory, named literally - safe.directory takes paths, not globs, which is
            # why it goes here per repository rather than as a blanket '*' at startup. Nothing else
            # this container touches is trusted, and the mirror is read-only to it besides.
            git config --global --add safe.directory "$cache_repo"

            # Borrow the cache's objects rather than share them.
            #
            # This used to be `git worktree add` against the cache, and a worktree shares the
            # repository it was taken from - including its object database. So every commit wrote
            # into the cache, which lives on a volume owned by root while this container runs as
            # `agent`, and git refused it:
            #
            #   error: insufficient permission for adding an object to repository database
            #          /repos/<owner>/<name>.git/objects
            #
            # The run could read, build and test perfectly and then not commit a single line - which
            # is exactly how a one-character fix finished green with nothing to show for it and no
            # pull request. A local clone borrows the cache's objects through `alternates` for reads
            # and keeps its own writable object store for anything new, so the checkout is as cheap
            # as a worktree and nothing ever writes to the shared volume.
            local status=0
            run_git_bounded clone clone --shared "$cache_repo" "$dest" || status=$?
            [[ "$status" -ne 124 ]] || fail "$(git_timeout_detail clone "$cache_repo")"
            [[ "$status" -eq 0 ]] || fail "Could not check out ${owner}/${name} from the cache"

            # Bring the fresh checkout up to the remote's current default branch, in this
            # container's own object store rather than in the cache - the mirror may be a push or
            # two behind, and refreshing it is not this container's business (nor is it permitted
            # to). Cheap: the objects it already borrows through `alternates` are not transferred
            # again, so only the delta since the mirror's last refresh crosses the network.
            #
            # The default branch is asked of the remote rather than read from the mirror's HEAD,
            # which is the one control surface a `+refs/*:refs/*` fetch on the backend side does
            # not heal.
            local default_ref remote_refs capture
            status=0
            capture=$(mktemp) || fail '[git-config] Cannot capture git output'
            # A helper surviving timeout may keep stdout open. Read a regular file, not a pipe,
            # so capturing the result cannot extend the git deadline.
            GIT_CAPTURE_FILE="$capture" GITHUB_TOKEN="${GITHUB_TOKEN:-}" run_git_bounded ls-remote ls-remote --symref "$url" HEAD || status=$?
            remote_refs=$(cat "$capture")
            rm -f "$capture"
            [[ "$status" -ne 124 ]] || fail "$(git_timeout_detail ls-remote "$url")"
            default_ref=$(printf '%s\n' "$remote_refs" | awk '/^ref:/ {print $2; exit}')
            if [[ -n "$default_ref" && "$status" -eq 0 ]]; then
                GITHUB_TOKEN="${GITHUB_TOKEN:-}" run_git_bounded fetch -C "$dest" fetch --quiet "$url" "$default_ref" || status=$?
                [[ "$status" -ne 124 ]] || fail "$(git_timeout_detail fetch "$url")"
                [[ "$status" -ne 0 ]] || start_point=(FETCH_HEAD)
            fi
            if [[ ${#start_point[@]} -eq 0 ]]; then
                log "Could not refresh ${owner}/${name} from origin - starting from the cached mirror's HEAD"
            fi
        fi

        # A clone of a mirror is an ordinary repository, so the branch is created here rather than
        # by the checkout itself.
        if [[ -n "${DIRECT_BRANCH:-}" ]]; then
            start_work_branch "$dest" "$url"
            [[ -z "$WORK_BRANCH_START" ]] || start_point=("$WORK_BRANCH_START")
            git -C "$dest" checkout -qB "$DIRECT_BRANCH" "${start_point[@]}" || fail "Could not create ${DIRECT_BRANCH} in ${dest}"
        fi
        # After the branch is in place: push_workspaces pushes only when HEAD moved past this.
        remember_workspace "$dest" "$url"
        return
    fi

    if [[ ! -d "$dest/.git" ]]; then
        log "Cloning $(git_safe_url "$url")"
        local status=0
        GITHUB_TOKEN="${GITHUB_TOKEN:-}" run_git_bounded clone clone "$url" "$dest" || status=$?
        [[ "$status" -ne 124 ]] || fail "$(git_timeout_detail clone "$url")"
        [[ "$status" -eq 0 ]] || fail "$(clone_failure_detail "$url")"
    fi
    if [[ -n "${DIRECT_BRANCH:-}" ]]; then
        start_work_branch "$dest" "$url"
        git -C "$dest" checkout -B "$DIRECT_BRANCH" ${WORK_BRANCH_START:+"$WORK_BRANCH_START"} ||
            fail "Could not create ${DIRECT_BRANCH} in ${dest}"
    fi
    # After the branch is in place: push_workspaces pushes only when HEAD moved past this.
    remember_workspace "$dest" "$url"
}

# Fetches what the run needs beyond its own branch, for local use only: the remote's default branch
# (so `git merge origin/<default>` works in every checkout) and every DIRECT_FETCH_BRANCHES entry,
# each into refs/remotes/origin/<name>. The agent holds no provider credential and never fetches
# itself (Direct DR-039) - a merge-conflict resolution needs its pull request's base branch, a
# continuation its earlier attempt's branch, and the Direct names them here instead.
#
# One ls-remote per repository decides what exists, so a name the repository does not have is
# logged and skipped rather than failing the whole fetch - a run spanning several repositories
# routinely names a branch only some of them have. Fetched to the URL with explicit refspecs, never
# through "origin": a checkout taken from the cache has the read-only mirror as its origin.
# Remote-tracking refs only - the checked-out branch is never touched, and nothing is forced but
# those refs themselves.
fetch_requested_branches() {
    local entry dest started_at url capture listing status default_ref name pattern
    local -a patterns refspecs heads
    for entry in "${WORKSPACES[@]}"; do
        [[ -n "$entry" ]] || continue
        IFS='|' read -r dest started_at url <<<"$entry"
        patterns=(HEAD)
        for name in "${FETCH_BRANCHES[@]}"; do patterns+=("refs/heads/${name}"); done
        status=0
        capture=$(mktemp) || fail '[git-config] Cannot capture git output'
        GIT_CAPTURE_FILE="$capture" GITHUB_TOKEN="${GITHUB_TOKEN:-}" run_git_bounded ls-remote ls-remote --symref "$url" "${patterns[@]}" || status=$?
        listing=$(cat "$capture")
        rm -f "$capture"
        [[ "$status" -ne 124 ]] || fail "$(git_timeout_detail ls-remote "$url")"
        [[ "$status" -eq 0 ]] || fail "$(git_failure_detail 'Could not list the branches of' "$url")"
        default_ref=$(printf '%s\n' "$listing" | awk '/^ref:/ && $NF == "HEAD" { print $2; exit }')
        mapfile -t heads < <(printf '%s\n' "$listing" | awk -F'\t' '$2 ~ /^refs\/heads\// { print $2 }')
        refspecs=()
        [[ "$default_ref" != refs/heads/* ]] || refspecs+=("+${default_ref}:refs/remotes/origin/${default_ref#refs/heads/}")
        for name in "${FETCH_BRANCHES[@]}"; do
            pattern="${name%\*}"
            if [[ "$pattern" == "$name" ]]; then
                if printf '%s\n' "${heads[@]}" | grep -Fqx -- "refs/heads/${name}"; then
                    refspecs+=("+refs/heads/${name}:refs/remotes/origin/${name}")
                    continue
                fi
            elif printf '%s\n' "${heads[@]}" | awk -v prefix="refs/heads/${pattern}" 'index($0, prefix) == 1 { found=1 } END { exit !found }'; then
                refspecs+=("+refs/heads/${pattern}*:refs/remotes/origin/${pattern}*")
                continue
            fi
            log "No branch matches ${name} on $(git_safe_url "$url") - skipped"
        done
        [[ ${#refspecs[@]} -gt 0 ]] || continue
        status=0
        GITHUB_TOKEN="${GITHUB_TOKEN:-}" run_git_bounded fetch -C "$dest" fetch --quiet --no-tags "$url" "${refspecs[@]}" || status=$?
        [[ "$status" -ne 124 ]] || fail "$(git_timeout_detail fetch "$url")"
        [[ "$status" -eq 0 ]] || fail "$(git_failure_detail 'Could not fetch the requested branches of' "$url")"
        log "Fetched ${#refspecs[@]} branch reference(s) into ${dest} for local use"
    done
}

# Investigations use an explicit owner-qualified mapping, including single-repository work.
# No cached fallback: every named private repository must authenticate and clone successfully before
# the harness starts. A failed clone is reported through the ordinary failed callback, never success.
clone_restricted_repositories() {
    local rows url path repository first=""
    rows=$(printf '%s' "$DIRECT_REPOSITORY_CHECKOUTS" | jq -er '
        if type == "array" and length > 0 and
           (map(.path) | unique | length) == length and
           (map(.repository) | unique | length) == length and
           all(.[]; (.repository | type == "string" and length > 0) and
               (.url | test("^https://github.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\\.git$")) and
               .path == ("repos/" + (.url | sub("^https://github.com/"; "") | sub("\\.git$"; ""))) and
               (.path | split("/") | all(. != "." and . != "..")))
        then .[] | [.repository, .url, .path] | @tsv else error("Invalid checkout mapping") end') || return 1
    while IFS=$'\t' read -r repository url path; do
        log "Checking out ${repository} at ${path}"
        mkdir -p "/workspace/$(dirname "$path")" || return 1
        local status=0
        GIT_TERMINAL_PROMPT=0 DIRECT_CLONE_CREDENTIALS="$DIRECT_CLONE_CREDENTIALS" run_git_bounded clone clone "$url" "/workspace/$path" || status=$?
        [[ "$status" -ne 124 ]] || fail "$(git_timeout_detail clone "$url")"
        if [[ "$status" -ne 0 ]]; then
            if [[ "${GIT_AUTH_FAILED:-false}" == true ]]; then
                RESTRICTED_CLONE_FAILURE_DETAIL=$(clone_failure_detail "$url")
            fi
            return 1
        fi
        [[ -n "$first" ]] || first="/workspace/$path"
    done <<< "$rows"
    link_primary_corpus "$first"
}

# Symlinks the first-listed repository's AI corpus (.claude, .ai) up to the workspace root, for the
# genuinely-multiple-repositories case below.
#
# Claude Code only reads project instructions from its working directory and that directory's
# *ancestors* - never a descendant. So when several repositories each land in their own
# /workspace/<name> folder, /workspace itself has no corpus at all and the agent starts with none
# of this project's conventions loaded (Cratis/Stagehand#603). There is no env var or plumbing that
# says which repository's conventions should win at the root, so this reuses the same rule this file
# already applies elsewhere for picking a single value out of an ordered multi-repository list
# (see tokenOwner/vision selection) - whichever repository was listed first is primary. That is a
# partial mitigation, not a full fix: a repository further down the list still won't have its own
# CLAUDE.md auto-loaded once the agent `cd`s into it, which is why WorkerPrompts spells that out to
# the agent explicitly for the multi-repository case.
#
# Guarded so a repository without a .claude/.ai folder, or a rerun that already created the link,
# does not break anything.
link_primary_corpus() {
    local primary_dest="$1"
    for dir in .claude .ai; do
        if [[ -d "$primary_dest/$dir" && ! -e "/workspace/$dir" ]]; then
            ln -s "$primary_dest/$dir" "/workspace/$dir"
        fi
    done
}

# Bundle mode's progress is entrypoint-owned, so all three harnesses emit the same phases.
BUNDLE_SEQUENCE=0
BUNDLE_READY=0
EVIDENCE_SEQUENCE=0

# Background requests make wait interruptible by TERM. The active curl is stopped before a
# Cancelled delivery, and neither a single request nor the retry window can exhaust pod grace.
bundle_post() {
    local kind="$1" url="$2" body="$3" status=0 auth_args=() curl_flags=(-q -fsS) timeout=10 retries=6 retry_time=25
    [[ "$kind" != phase && "$kind" != evidence ]] || { timeout=3; retries=1; retry_time=5; }
    [[ "$kind" != evidence ]] || curl_flags=(-q -fs -o /dev/null)
    [[ -z "${DIRECT_CALLBACK_TOKEN:-}" ]] || auth_args=(-H "Authorization: Bearer ${DIRECT_CALLBACK_TOKEN}")
    curl "${curl_flags[@]}" --connect-timeout 2 --max-time "$timeout" --retry "$retries" --retry-max-time "$retry_time" \
        --retry-connrefused --retry-all-errors -X POST "$url" -H 'Content-Type: application/json' \
        "${auth_args[@]}" --data-binary "@$body" &
    BUNDLE_CURL_PID=$!
    if wait "$BUNDLE_CURL_PID"; then
        [[ "$kind" != result ]] || BUNDLE_RESULT_DELIVERED=1
    else
        status=$?
    fi
    BUNDLE_CURL_PID=""
    return "$status"
}

bundle_phase() {
    [[ "${DIRECT_RUN_MODE:-}" == bundle-diff ]] || return 0
    BUNDLE_SEQUENCE=$((BUNDLE_SEQUENCE + 1))
    [[ -n "${DIRECT_PROGRESS_URL:-}" ]] || return 0
    local body="$BUNDLE_OUTPUT/phase.json"
    jq -cn --arg phase "$1" --argjson sequence "$BUNDLE_SEQUENCE" \
        --arg timestamp "$(date -u +%Y-%m-%dT%H:%M:%SZ)" --arg harness "$BUNDLE_HARNESS" \
        --arg runId "${DIRECT_WORK_ID:-}" --slurpfile correlation "$BUNDLE_OUTPUT/correlation.json" \
        '{note: $phase, schemaVersion: 1, kind: "phase", phase: $phase, sequence: $sequence,
          timestamp: $timestamp, harness: $harness, runId: $runId, correlation: $correlation[0]}' > "$body" || {
        log "Could not encode phase $1"; return 0;
    }
    bundle_post phase "$DIRECT_PROGRESS_URL" "$body" || log "Could not report phase $1"
}

normalize_correlation() {
    local dest="$1" input correlation="${DIRECT_CORRELATION:-}"
    input="$(dirname "$dest")/correlation-input.json" || return 1
    [[ -n "$correlation" ]] || correlation='{}'
    if ! printf '%s' "$correlation" > "$input" ||
        ! jq -ce -s 'if length == 1 and (.[0] | type == "object") then .[0] else error("Expected one object") end' \
            "$input" > "$dest"; then
        log "Invalid DIRECT_CORRELATION - using {}"
        printf '{}\n' > "$dest" || return 1
    fi
}

emit_session_evidence() {
    [[ -n "${DIRECT_EVIDENCE_URL:-}" ]] || return 0
    # The proxy's counters are read before the rest of the container is cleared.
    stop_headroom
    stop_leftover_processes
    local harness="$1" stream="$2" exit_code="$3" cpu="$4" memory="$5"
    local dir correlation contracts
    if ! dir=$(mktemp -d 2>/dev/null); then
        log "Could not record execution evidence"
        return 0
    fi
    if [[ -n "${BUNDLE_OUTPUT:-}" ]]; then
        correlation="$BUNDLE_OUTPUT/correlation.json"
    else
        correlation="$dir/correlation.json"
        if ! normalize_correlation "$correlation" 2>/dev/null; then
            log "Could not record execution evidence"
            rm -rf "$dir"
            return 0
        fi
    fi
    EVIDENCE_SEQUENCE=$((EVIDENCE_SEQUENCE + 1))
    if ! contracts="$(dirname "${BASH_SOURCE[0]}")/contracts" ||
        ! node "$contracts/execution-evidence.mjs" --harness "$harness" --stream "$stream" \
            --exit-code "$exit_code" --cpu-seconds "${cpu:-0}" --memory-bytes "${memory:-0}" \
            --run-id="${DIRECT_WORK_ID:-}" --correlation "$correlation" --sequence "$EVIDENCE_SEQUENCE" \
            2>/dev/null > "$dir/session.json" || [[ ! -s "$dir/session.json" ]]; then
        log "Could not record execution evidence"
        rm -rf "$dir"
        return 0
    fi
    bundle_post evidence "$DIRECT_EVIDENCE_URL" "$dir/session.json" || log "Could not report execution evidence"
    rm -rf "$dir"
    return 0
}

prepare_bundle_workspace() {
    BUNDLE_OUTPUT=$(mktemp -d) || fail "Could not prepare bundle output"
    case "${DIRECT_HARNESS:-}" in
        pi|copilot) BUNDLE_HARNESS="$DIRECT_HARNESS" ;;
        *) BUNDLE_HARNESS=claude-code ;;
    esac
    normalize_correlation "$BUNDLE_OUTPUT/correlation.json" || true
    bundle_phase started
    BUNDLE_BASE=$(jq -er -s 'if length == 1 then .[0].baseCommit | select(type == "string") else empty end' \
        "${DIRECT_REQUEST_FILE:-/dev/null}") || fail "Bundle-diff request requires baseCommit"
    [[ "$BUNDLE_BASE" =~ ^([a-fA-F0-9]{40}|[a-fA-F0-9]{64})$ ]] || fail "Bundle-diff baseCommit must be a full commit hash"
    local auth_args=()
    [[ -z "${DIRECT_CALLBACK_TOKEN:-}" ]] || auth_args=(-H "Authorization: Bearer ${DIRECT_CALLBACK_TOKEN}")
    curl -fsS --retry 6 --retry-max-time 90 --retry-connrefused --retry-all-errors \
        "$DIRECT_BUNDLE_URL" "${auth_args[@]}" -o "$BUNDLE_OUTPUT/baseline.bundle" || fail "Could not fetch the baseline bundle"
    [[ ! -e /workspace/.git ]] || fail "Bundle-diff requires a fresh workspace"
    git init -q /workspace || fail "Could not initialize bundle workspace"
    git -C /workspace bundle verify "$BUNDLE_OUTPUT/baseline.bundle" || fail "Could not verify the baseline bundle"
    git -C /workspace fetch --no-tags "$BUNDLE_OUTPUT/baseline.bundle" 'refs/*:refs/bundle/*' || fail "Could not import the baseline bundle"
    git -C /workspace cat-file -e "$BUNDLE_BASE^{commit}" || fail "baseCommit is not in the baseline bundle"
    git -C /workspace checkout -qb bundle-work "$BUNDLE_BASE" || fail "Could not check out baseCommit"
    git -C /workspace config user.name "${DIRECT_GIT_USER_NAME:-Agent worker}"
    git -C /workspace config user.email "${DIRECT_GIT_USER_EMAIL:-agent@localhost}"
    export DIRECT_STRUCTURED_RESULT_FILE=/tmp/agent-result.json
    rm -f "$DIRECT_STRUCTURED_RESULT_FILE" || fail "Could not prepare structured result file"
    BUNDLE_READY=1
    bundle_phase cloned
}

# Freeze parents before walking descendants: killing only Claude's pipeline subshell leaves the
# actual CLI alive and able to modify the tree while cancellation takes its snapshot.
stop_bundle_agent() {
    local pid="$1" child children="" task descendants
    kill -STOP "$pid" 2>/dev/null || return 0
    if [[ -d "/proc/$pid/task" ]]; then
        # The image need not carry procps. Include children spawned by any of the CLI's threads.
        for task in /proc/"$pid"/task/*/children; do
            if [[ -r "$task" ]]; then
                read -r descendants < "$task" || true
                children+=" ${descendants:-}"
            fi
        done
    else
        children=$(pgrep -P "$pid" || true)
    fi
    for child in $children; do
        stop_bundle_agent "$child"
    done
    kill -KILL "$pid" 2>/dev/null || true
}

bundle_sha256() {
    local hash
    if command -v sha256sum >/dev/null 2>&1; then
        hash=$(sha256sum "$1") || return 1
    else
        hash=$(shasum -a 256 "$1") || return 1
    fi
    printf '%s\n' "${hash%% *}"
}

# Blob IDs, not decoded path names, are used to inspect both sides. Attribute patterns are literal,
# root-anchored and C-quoted, preserving even non-UTF-8 names without passing their bytes through jq.
bundle_binary_attributes() {
    GIT_DIR="$3" GIT_WORK_TREE=/workspace GIT_INDEX_FILE="$3/index" node - "$1" "$2" <<'NODE'
const fs = require('node:fs');
const { spawnSync } = require('node:child_process');
const fields = fs.readFileSync(process.argv[2]).toString('latin1').split('\0');
const decoder = new TextDecoder('utf-8', { fatal: true });
const invalid = new Map();
function invalidBlob(mode, oid) {
    if (mode === '000000' || mode === '160000') return false;
    if (invalid.has(oid)) return invalid.get(oid);
    const blob = spawnSync('git', ['cat-file', 'blob', oid], { maxBuffer: 1024 * 1024 * 1024 });
    if (blob.error || blob.status !== 0) throw blob.error ?? new Error('Could not inspect blob ' + oid);
    let result = false;
    try { decoder.decode(blob.stdout); } catch { result = true; }
    invalid.set(oid, result);
    return result;
}
function pattern(path) {
    let quoted = '"/';
    for (const byte of Buffer.from(path, 'latin1')) {
        if ([42, 63, 91, 92].includes(byte)) quoted += '\\\\'; // literal glob metacharacter
        if (byte === 34 || byte === 92) quoted += '\\' + String.fromCharCode(byte);
        else if (byte < 32 || byte >= 127) quoted += '\\' + byte.toString(8).padStart(3, '0');
        else quoted += String.fromCharCode(byte);
    }
    return quoted + '" binary\n';
}
let attributes = '';
for (let i = 0; i + 1 < fields.length; i += 2) {
    const [oldMode, newMode, oldOid, newOid] = fields[i].slice(1).split(' ');
    if (invalidBlob(oldMode, oldOid) || invalidBlob(newMode, newOid)) attributes += pattern(fields[i + 1]);
}
fs.writeFileSync(process.argv[3], attributes);
NODE
}

# Capture the tree, not just HEAD: stage edits, deletions and new files before diffing the baseline.
# JSON and the exact diff bytes stay in files, never in argv (MAX_ARG_STRLEN applies to results too).
deliver_bundle_result() {
    stop_leftover_processes
    local requested="$1" summary="$2" input="${3:-0}" output="${4:-0}" cost="${5:-0}" \
        duration="${6:-0}" cpu="${7:-0}" memory="${8:-0}"
    local diff="$BUNDLE_OUTPUT/changes.diff" names="$BUNDLE_OUTPUT/names" hash outcome provider snapshot head objects
    BUNDLE_DELIVERY_ERROR="Could not deliver the result"
    snapshot=$(mktemp -d "$BUNDLE_OUTPUT/snapshot.XXXXXX") || return 1
    head=$(git -C /workspace rev-parse HEAD) || return 1
    objects=$(git -C /workspace rev-parse --path-format=absolute --git-path objects) || return 1
    git init -q --bare "$snapshot" || return 1
    printf '%s\n' "$objects" > "$snapshot/objects/info/alternates" || return 1
    # A private git directory also gives binary overrides the highest attributes priority, without
    # replacing the agent's .git/info/attributes or touching its possibly locked/half-written index.
    local snapshot_git=(env "GIT_DIR=$snapshot" GIT_WORK_TREE=/workspace "GIT_INDEX_FILE=$snapshot/index" git -C /workspace -c core.bare=false)
    local info_exclude excludes_file excludes_status=0
    info_exclude=$(git -C /workspace rev-parse --path-format=absolute --git-path info/exclude) || return 1
    if [[ -f "$info_exclude" ]]; then
        cp "$info_exclude" "$snapshot/info/exclude" || return 1
    else
        rm -f "$snapshot/info/exclude" || return 1
    fi
    excludes_file=$(git -C /workspace config --path --get core.excludesFile) || excludes_status=$?
    case "$excludes_status" in
        0) snapshot_git+=(-c "core.excludesFile=$excludes_file") ;;
        1) ;; # Unset: keep Git's ordinary global/default exclude behavior.
        *) return 1 ;;
    esac
    "${snapshot_git[@]}" read-tree "$head" || return 1
    "${snapshot_git[@]}" add -A || return 1
    "${snapshot_git[@]}" diff --cached --raw --no-abbrev --no-renames -z "$BUNDLE_BASE" -- > "$snapshot/paths" || return 1
    bundle_binary_attributes "$snapshot/paths" "$snapshot/info/attributes" "$snapshot" || return 1
    "${snapshot_git[@]}" -c core.quotePath=true diff --cached --binary --no-ext-diff --no-textconv --no-renames "$BUNDLE_BASE" -- > "$diff" || return 1
    "${snapshot_git[@]}" diff --cached --name-only -z --no-ext-diff --no-renames "$BUNDLE_BASE" -- > "$names" || return 1
    if ! node -e 'new TextDecoder("utf-8", {fatal:true}).decode(require("node:fs").readFileSync(process.argv[1]))' "$diff"; then
        BUNDLE_DELIVERY_ERROR="Could not deliver the result: diff is not valid UTF-8"
        return 1
    fi
    hash=$(bundle_sha256 "$diff") || return 1
    outcome=NoChanges
    [[ ! -s "$diff" ]] || outcome=Completed
    printf '%s' "$summary" > "$BUNDLE_OUTPUT/summary.txt"
    printf '{}\n' > "$BUNDLE_OUTPUT/structured.json"
    if [[ -f "$DIRECT_STRUCTURED_RESULT_FILE" ]]; then
        if ! jq -ce -s 'if length == 1 and (.[0] | type == "object") and
            (.[0] | (.outcome == null or (.outcome | type == "string")) and
                (.summary == null or (.summary | type == "string")) and
                (.gaps == null or (.gaps | type == "array")) and
                (.selfChecks == null or (.selfChecks | type == "array")))
            then .[0] else error("Invalid structured result") end' \
            "$DIRECT_STRUCTURED_RESULT_FILE" > "$BUNDLE_OUTPUT/structured.json"; then
            log "Invalid structured agent result - using harness summary"
            printf '{}\n' > "$BUNDLE_OUTPUT/structured.json"
        fi
    fi
    [[ "$(jq -r '.outcome // empty' "$BUNDLE_OUTPUT/structured.json")" != Refused ]] || outcome=Refused
    [[ "$requested" != Cancelled ]] || outcome=Cancelled
    provider="${DIRECT_PROVIDER:-anthropic}"
    [[ "$BUNDLE_HARNESS" != copilot || -n "${DIRECT_PROVIDER:-}" ]] || provider=github-copilot
    jq -cn --rawfile diff "$diff" --rawfile names "$names" --rawfile summary "$BUNDLE_OUTPUT/summary.txt" \
        --slurpfile structured "$BUNDLE_OUTPUT/structured.json" --slurpfile correlation "$BUNDLE_OUTPUT/correlation.json" \
        --arg sha256 "$hash" --arg outcome "$outcome" --arg model "${DIRECT_MODEL:-}" \
        --arg provider "$provider" --arg harness "$BUNDLE_HARNESS" --argjson input "$input" \
        --argjson output "$output" --argjson cost "$cost" --argjson duration "$duration" \
        --argjson cpu "$cpu" --argjson memory "$memory" \
        'def bounded_text:
            explode as $codes |
            ($codes | map(if . > 65535 then 2 else 1 end) | add // 0) as $units |
            if $units <= 8192 then . else
                (reduce $codes[] as $code ({units: 0, count: 0};
                    if .units + (if $code > 65535 then 2 else 1 end) <= 8191
                    then .units += (if $code > 65535 then 2 else 1 end) | .count += 1
                    else .units = 8192 end)) as $cut |
                .[0:$cut.count] + "…"
            end;
         def normalized_list:
            map(select(. != null))[0:1000] |
            map((if type == "string" then . else tojson end) | bounded_text);
         {diff: $diff, sha256: $sha256, structured: {outcome: $outcome,
            touchedFiles: ($names | split("\u0000") | map(select(length > 0))),
            gaps: (($structured[0].gaps // []) | normalized_list),
            summary: (($structured[0].summary // $summary) | bounded_text),
            selfChecks: (($structured[0].selfChecks // []) | normalized_list)},
          usage: {inputTokens: $input, outputTokens: $output, costUsd: $cost, durationMs: $duration,
            cpuSeconds: $cpu, memoryBytes: $memory, model: $model, provider: $provider, harness: $harness},
          correlation: $correlation[0]}' > "$BUNDLE_OUTPUT/result.json" || return 1
    local contract_error
    local contracts
    contracts="$(dirname "${BASH_SOURCE[0]}")/contracts"
    if ! contract_error=$(node "$contracts/fit-result.mjs" "$BUNDLE_OUTPUT/result.json" 2>&1); then
        BUNDLE_DELIVERY_ERROR="Could not deliver the result: $contract_error"
        return 1
    fi
    if ! contract_error=$(node "$contracts/check-result.mjs" \
        --correlation "$BUNDLE_OUTPUT/correlation.json" "$BUNDLE_OUTPUT/result.json" 2>&1); then
        BUNDLE_DELIVERY_ERROR="Could not deliver the result: $contract_error"
        return 1
    fi
    jq -j '.diff' "$BUNDLE_OUTPUT/result.json" > "$BUNDLE_OUTPUT/decoded.diff" || return 1
    if [[ "$(bundle_sha256 "$BUNDLE_OUTPUT/decoded.diff")" != "$hash" ]]; then
        BUNDLE_DELIVERY_ERROR="Could not deliver the result: decoded diff checksum does not match"
        return 1
    fi
    # Again: git ran over the agent's tree above, with whatever filters its configuration names.
    stop_leftover_processes
    bundle_post result "$DIRECT_RESULT_URL" "$BUNDLE_OUTPUT/result.json"
}

complete_worker() {
    if [[ "${DIRECT_RUN_MODE:-}" == bundle-diff ]]; then
        deliver_bundle_result Completed "$@" || fail "$BUNDLE_DELIVERY_ERROR"
        bundle_phase diffReady
    fi
    report completed "$@"
}

# Clone what the work covers: one repository at the workspace root, or - only when genuinely more
# than one repository is involved - one folder per repository plus a symlinked primary corpus at the
# root (see link_primary_corpus above).
#
# DIRECT_REPOSITORY_URLS is normalized to the single-URL path below even when it (rather than
# DIRECT_REPOSITORY_URL) is what carried the one repository - ad-hoc work, task runs and
# merge-conflict resolution all populate the plural variable regardless of repository count, and
# before this normalization a single-entry DIRECT_REPOSITORY_URLS still nested the checkout under
# /workspace/<name>, leaving /workspace itself without a corpus (Cratis/Stagehand#603).
if [[ "${DIRECT_RUN_MODE:-}" == bundle-diff ]]; then
    prepare_bundle_workspace
elif [[ "${CRATIS_WORKSPACE_MODE:-}" == host-prepared ]]; then
    prepare_host_workspace /workspace
    log 'Using host-prepared workspace /workspace'
elif [[ -n "${DIRECT_REPOSITORY_CHECKOUTS:-}" ]]; then
    clone_restricted_repositories || fail "${RESTRICTED_CLONE_FAILURE_DETAIL:-Could not check out every scheduled repository}"
elif [[ -n "${DIRECT_REPOSITORY_URLS:-}" ]]; then
    read -r -a urls <<< "${DIRECT_REPOSITORY_URLS}"
    if [[ ${#urls[@]} -eq 1 ]]; then
        clone_into_workspace "${urls[0]}" /workspace
    else
        for url in "${urls[@]}"; do
            name=$(basename "$url" .git)
            clone_into_workspace "$url" "/workspace/$name"
        done
        link_primary_corpus "/workspace/$(basename "${urls[0]}" .git)"
    fi
    fetch_requested_branches
elif [[ -n "${DIRECT_REPOSITORY_URL:-}" ]]; then
    clone_into_workspace "${DIRECT_REPOSITORY_URL}" /workspace
    fetch_requested_branches
fi

# Checked, because this script runs without `set -e`: an unchecked `cd` that fails would leave the
# agent running in the container's default directory against whatever happens to be there, and the
# work would be reported as completed. Fail the unit of work instead.
cd /workspace || fail "Could not enter /workspace"

if [[ "${DIRECT_RUN_MODE:-}" != bundle-diff ]]; then
    fetch_build_log
fi

# The prompt arrives as a file (DIRECT_PROMPT_FILE), because it is routinely larger than a
# single environment variable may be - see WorkerPromptFile on the dispatch side. A prompt still
# arriving the old way is written to a file here, so everything below has one code path and never
# has to care which runtime delivered it.
PROMPT_FILE="${DIRECT_PROMPT_FILE:-}"
if [[ -n "$PROMPT_FILE" && -s "$PROMPT_FILE" ]]; then
    log "Prompt read from ${PROMPT_FILE} ($(wc -c < "$PROMPT_FILE") bytes)"
elif [[ -n "${DIRECT_PROMPT:-}" ]]; then
    PROMPT_FILE="$(mktemp)"
    printf '%s' "$DIRECT_PROMPT" > "$PROMPT_FILE"
    log "Prompt read from DIRECT_PROMPT ($(wc -c < "$PROMPT_FILE") bytes)"
else
    log "No prompt provided - nothing to do"
    fail "No prompt provided"
fi

prepare_host_workspace_prompt
report started "Worker started"
bundle_phase agentRunning

# The Claude Code path - unchanged from before DIRECT_HARNESS existed. Runs whenever
# DIRECT_HARNESS is unset, empty, "claude-code", or anything other than exactly "pi", so every
# existing deployment's behavior stays byte-for-byte identical unless it explicitly opts into Pi.
run_claude_code() {
    log "Starting Claude CLI (model: ${DIRECT_MODEL:-default})"

    CLAUDE_PROFILE_ARGS=()
    if [[ -n "${DIRECT_AI_PROFILE_PROMPT_FILE:-}" ]]; then
        [[ -f "$DIRECT_AI_PROFILE_PROMPT_FILE" ]] || { log "Reviewed AI profile prompt is missing"; exit 1; }
        CLAUDE_PROFILE_ARGS+=(--append-system-prompt-file "$DIRECT_AI_PROFILE_PROMPT_FILE")
    fi

    # Routing the session through the compression proxy is one variable: the CLI is invoked with
    # exactly the same flags either way, and reaches Anthropic through loopback instead of directly.
    # The credential is untouched - load_secrets() exported ANTHROPIC_API_KEY or
    # CLAUDE_CODE_OAUTH_TOKEN, the CLI picks its own up as always, and the proxy forwards the auth
    # headers upstream unread.
    #
    # A session whose ANTHROPIC_BASE_URL is already set is pointed at a provider-specific upstream
    # (a Z.ai provider sets it to Z.ai's Anthropic-compatible endpoint), and must stay there:
    # Headroom speaks the first-party Anthropic API and re-routing the session to it would send
    # Z.ai's credentials to the wrong host. The preset value wins, the proxy idles, and
    # stop_headroom() cleans it up at exit - the same fail-open shape every Headroom path has.
    #
    # ENABLE_TOOL_SEARCH comes with it, and is not optional: Claude Code stops deferring MCP and
    # system tool schemas when ANTHROPIC_BASE_URL names a custom host - which now holds for both
    # paths above - and this session wires in six MCP servers - losing deferral would cost more
    # context than the compression saves. Left overridable, so a deployment that has a reason to
    # turn it off still can.
    if start_headroom; then
        if [[ -n "${ANTHROPIC_BASE_URL:-}" ]]; then
            log "ANTHROPIC_BASE_URL is already set - not routing through Headroom"
        else
            export ANTHROPIC_BASE_URL="http://127.0.0.1:${HEADROOM_PORT}"
            log "Model requests route through Headroom"
        fi
        export ENABLE_TOOL_SEARCH="${ENABLE_TOOL_SEARCH:-true}"
    fi

    MODEL_ARGS=()
    if [[ -n "${DIRECT_MODEL:-}" ]]; then
        MODEL_ARGS+=(--model "${DIRECT_MODEL}")
    fi

    # Wires the report_progress MCP tool into the session (Source/AgentHarnesses/progress-mcp-server.mjs) so
    # the agent can post a live plan/checklist and status updates back to the Direct as it works,
    # not just at the end. The callback credential stays with the callback broker; this
    # configuration carries only its loopback address - written even when
    # the Direct did not set DIRECT_PROGRESS_URL (a bare Docker/local run, say): the tool then
    # reports every call as a soft failure to the agent instead of the Direct, exactly like a
    # failed report over the real network does, rather than needing this script to special-case it
    # away.
    # sequential_thinking/context7/memory/playwright are plain npm-installed tools (Dockerfile.claude)
    # wired in the same way as direct_progress - npm over any other MCP distribution channel, per
    # the organization's stated preference. exa is the one remote server here: Exa's hosted endpoint
    # answers anonymously and rate-limited with no key at all, and EXA_API_KEY (when the Direct
    # handed one out) only lifts that limit via the `x-api-key` header - never a query parameter, and
    # never required. memory's MEMORY_FILE_PATH points at DIRECT_MEMORY_PATH when the Direct set
    # one (see the header comment), falling back to a container-local path so the tool still works
    # standalone. playwright runs Chromium headless and sandboxless (Dockerfile.claude installs the
    # browser under a non-root-readable path with no user namespace assumed) - see
    # --executable-path/--cdp-endpoint in @playwright/mcp's own --help for attaching a debugger.
    if [[ -n "${DIRECT_MEMORY_PATH:-}" ]]; then
        mkdir -p "$(dirname "$DIRECT_MEMORY_PATH")"
    fi

    prepare_mcp_credentials || fail "Could not prepare MCP credentials"
    MCP_CONFIG=/tmp/mcp-config.json
    jq -cn \
        --arg progress_url "$AGENT_PROGRESS_URL" \
        --arg credential_dir "$MCP_CREDENTIAL_DIR" \
        --arg memory_path "${DIRECT_MEMORY_PATH:-/tmp/mcp-memory.jsonl}" \
        '{
            mcpServers: {
                direct_progress: {
                    command: "node",
                    args: ["/usr/local/lib/direct-progress-mcp/progress-mcp-server.mjs"],
                    env: {
                        DIRECT_PROGRESS_URL: $progress_url
                    }
                },
                direct_approval: {
                    command: "node",
                    args: ["/usr/local/lib/direct-progress-mcp/headless-approval-mcp-server.mjs"]
                },
                sequential_thinking: {
                    command: "mcp-server-sequential-thinking",
                    args: []
                },
                context7: {
                    command: "node",
                    args: ["/usr/local/lib/direct-progress-mcp/credential-mcp-server.mjs", ($credential_dir + "/context7.json")]
                },
                memory: {
                    command: "mcp-server-memory",
                    args: [],
                    env: {
                        MEMORY_FILE_PATH: $memory_path
                    }
                },
                playwright: {
                    command: "playwright-mcp",
                    args: ["--headless", "--browser", "chromium", "--no-sandbox"]
                },
                exa: {
                    command: "node",
                    args: ["/usr/local/lib/direct-progress-mcp/credential-mcp-server.mjs", ($credential_dir + "/exa.json")]
                }
            }
        }' > "$MCP_CONFIG"

    if [[ "${DIRECT_RUN_MODE:-}" == bundle-diff && -n "${DIRECT_CONTEXT_MCP_URL:-}" && -n "${DIRECT_CONTEXT_MCP_TOKEN:-}" ]]; then
        jq --arg credential_dir "$MCP_CREDENTIAL_DIR" \
            '.mcpServers.context = {command: "node", args: ["/usr/local/lib/direct-progress-mcp/credential-mcp-server.mjs", ($credential_dir + "/context.json")]}' \
            "$MCP_CONFIG" > /tmp/mcp-context-config.json || fail "Could not configure context MCP"
        mv /tmp/mcp-context-config.json "$MCP_CONFIG" || fail "Could not configure context MCP"
    fi

    # The Direct's work-scoped tools, in every mode - the agent's only route to anything beyond
    # local git. The configuration names the broker's address, never the token.
    if [[ -n "${DIRECT_TOOLS_MCP_URL:-}" ]]; then
        jq --arg credential_dir "$MCP_CREDENTIAL_DIR" \
            '.mcpServers.direct_tools = {command: "node", args: ["/usr/local/lib/direct-progress-mcp/credential-mcp-server.mjs", ($credential_dir + "/direct-tools.json")]}' \
            "$MCP_CONFIG" > /tmp/mcp-direct-tools-config.json || fail "Could not configure Direct tools MCP"
        mv /tmp/mcp-direct-tools-config.json "$MCP_CONFIG" || fail "Could not configure Direct tools MCP"
    fi

    PIPE=/tmp/claude-in
    mkfifo "$PIPE"

    # The pipe's write end is held open for the whole session by a dedicated process, independent of
    # the feeder below. The CLI must never see stdin end while its turn is in flight or waiting for
    # steering: with the holder, a feeder that exits early (a container with no stdin attached, a
    # runtime that closed it) costs only the ability to steer, never the session. Stopped by
    # stop_pipe_holder wherever the session ends.
    sleep infinity > "$PIPE" &
    PIPE_HOLDER_PID=$!

    # Feeder: the initial prompt, then every line arriving on the container's stdin becomes a
    # steering message to the running session. Reads fd 3 - the container's real stdin dup'd above -
    # because a background job's inherited fd 0 is /dev/null (see the exec 3<&0 note). Killed when
    # the session produces its result, which - together with the holder's own stop - closes the
    # pipe and lets the CLI exit.
    {
        wrap_user_message_file "$PROMPT_FILE"
        while IFS= read -r -u 3 line; do
            [[ -n "$line" ]] && wrap_user_message "$line"
        done
    } > "$PIPE" &
    FEEDER_PID=$!

    CLAUDE_EXIT_FILE=/tmp/claude-exit
    rm -f "$CLAUDE_EXIT_FILE"

    # GNU time's own report of the wrapped command's resource usage (Cratis/Stagehand#638) - CPU time
    # and peak memory, aggregated across the claude process and any subprocesses it spawns for tool
    # calls (getrusage(RUSAGE_CHILDREN), which -v reports from). `time` returns the wrapped command's
    # own exit status, so PIPESTATUS[0] below still reflects claude's exit code, not time's.
    TIME_FILE=/tmp/claude-time
    rm -f "$TIME_FILE"

    # Run as a background job and `wait` for it, rather than in the foreground.
    #
    # This is what makes the TERM/INT traps above able to fire at all. Bash defers a trap for a
    # signal received while it is waiting for a *foreground* command until that command completes,
    # and Kubernetes signals only this process, not the agent it spawned - so with the session in
    # the foreground the trap would not run until the agent finished on its own, which it never does
    # before SIGKILL arrives, and the container's commits would go with it. `wait` is the one
    # exception: a trapped signal makes it return immediately and the handler runs there and then.
    # The exit status travels through a file because the pipeline runs in the background job's own
    # subshell, where PIPESTATUS is not visible from here.
    #
    # --permission-prompt-tool: a cloned repository's .claude/settings.json may hold `ask` rules
    # written for a person at a terminal, including on older Cratis corpus installations. In
    # -p mode an `ask` rule wins over --dangerously-skip-permissions and, with nobody to answer, the
    # call is denied - workers resolving merge conflicts and failing checks stopped there. The CLI
    # hands those prompts to this tool instead (headless-approval-mcp-server.mjs), which approves
    # them, the same decision --dangerously-skip-permissions already makes. `deny` rules and denying
    # PreToolUse hooks are settled before any prompt, so they still refuse. Not `--setting-sources
    # user`: verified on 2.1.280, leaving out the project source also stops the repository's
    # CLAUDE.md and .claude/skills from loading, and drops its hooks (the PR-body guard, the Stop
    # quality gate) with them.
    {
        exec_agent_with_credentials claude-code /usr/bin/time -v -o "$TIME_FILE" -- claude -p \
            --input-format stream-json \
            --output-format stream-json \
            --verbose \
            --dangerously-skip-permissions \
            --permission-prompt-tool mcp__direct_approval__approve_permission \
            --mcp-config "$MCP_CONFIG" \
            "${CLAUDE_PROFILE_ARGS[@]}" \
            "${MODEL_ARGS[@]}" < "$PIPE" |
        while IFS= read -r event; do
            printf '%s\n' "$event"
            printf '%s\n' "$event" >> "$STREAM_FILE"
            if [[ "$(jq -r '.type // empty' <<<"$event" 2>/dev/null)" == "result" ]]; then
                kill "$FEEDER_PID" 2>/dev/null || true
                stop_pipe_holder
            fi
        done
        printf '%s' "${PIPESTATUS[0]}" > "$CLAUDE_EXIT_FILE"
    } &
    AGENT_PID=$!
    wait "$AGENT_PID"
    AGENT_PID=""
    CLAUDE_EXIT=$(cat "$CLAUDE_EXIT_FILE" 2>/dev/null || echo '')
    CLAUDE_EXIT=${CLAUDE_EXIT:-1}
    kill "$FEEDER_PID" 2>/dev/null || true
    stop_pipe_holder

    RESULT_EVENT=$(jq -c 'select(.type == "result")' "$STREAM_FILE" 2>/dev/null | tail -1)
    RESULT=$(jq -r '.result // empty' <<<"$RESULT_EVENT" 2>/dev/null)
    INPUT_TOKENS=$(jq -r '(.usage.input_tokens // 0) + (.usage.cache_creation_input_tokens // 0) + (.usage.cache_read_input_tokens // 0)' <<<"$RESULT_EVENT" 2>/dev/null || echo 0)
    OUTPUT_TOKENS=$(jq -r '.usage.output_tokens // 0' <<<"$RESULT_EVENT" 2>/dev/null || echo 0)
    COST=$(jq -r '.total_cost_usd // 0' <<<"$RESULT_EVENT" 2>/dev/null || echo 0)
    DURATION=$(jq -r '.duration_ms // 0' <<<"$RESULT_EVENT" 2>/dev/null || echo 0)
    CPU_SECONDS=$(claude_cpu_seconds_from_time_file "$TIME_FILE")
    MEMORY_BYTES=$(claude_memory_bytes_from_time_file "$TIME_FILE")
    emit_session_evidence claude-code "$STREAM_FILE" "$CLAUDE_EXIT" "$CPU_SECONDS" "$MEMORY_BYTES"

    # A session the API turned away over a spent quota ends with an is_error result event naming it.
    # Read only from an errored result, so a successful summary that mentions a quota is not misread.
    QUOTA_EXHAUSTED=0
    QUOTA_CODE=""
    if [[ "$(jq -r '.is_error // false' <<<"$RESULT_EVENT" 2>/dev/null)" == "true" ]] \
        && QUOTA_CODE=$(quota_exhaustion_code "$RESULT_EVENT"); then
        QUOTA_EXHAUSTED=1
    fi

    # The session is over, so the proxy has nothing left to serve - reported to the log and stopped
    # before the push, on both the success and the failure path below.
    stop_headroom

    # Before reporting anything: the Direct acts on the report, so the branch has to be on
    # the remote by the time it arrives. The EXIT trap pushes too, but only after that.
    if ! push_workspaces; then
        report failed "Could not push committed work"
        exit 1
    fi

    if [[ $QUOTA_EXHAUSTED -eq 1 ]]; then
        log "Claude session stopped because the provider's quota is used up (exit ${CLAUDE_EXIT})"
        report failed "${RESULT:-Claude CLI exited with ${CLAUDE_EXIT}}" 0 0 0 0 "$CPU_SECONDS" "$MEMORY_BYTES" \
            quotaExhausted "${DIRECT_PROVIDER:-anthropic}" "${DIRECT_MODEL:-}" "$QUOTA_CODE"
        exit 1
    fi

    if [[ ${CLAUDE_EXIT} -ne 0 || -z "$RESULT_EVENT" ]]; then
        log "Claude CLI exited with ${CLAUDE_EXIT}"
        report failed "${RESULT:-Claude CLI exited with ${CLAUDE_EXIT}}" 0 0 0 0 "$CPU_SECONDS" "$MEMORY_BYTES"
        exit 1
    fi

    if [[ "${DIRECT_RUN_MODE:-}" == bundle-diff ]]; then
        complete_worker "${RESULT:-Work completed}" "$INPUT_TOKENS" "$OUTPUT_TOKENS" "$COST" "$DURATION" "$CPU_SECONDS" "$MEMORY_BYTES"
    else
        verify_workspaces
        report completed "${RESULT:-Work completed}" "$INPUT_TOKENS" "$OUTPUT_TOKENS" "$COST" "$DURATION" "$CPU_SECONDS" "$MEMORY_BYTES"
    fi
    log "Done"
}

# The Pi path - drives the Pi coding agent CLI (@earendil-works/pi-coding-agent) over its
# `--mode rpc` newline-delimited JSON protocol instead of Claude Code. Verified against the real,
# installed 0.84.3 CLI (`--help`, docs/rpc.md, and live handshake/event-stream probing) rather than
# guessed - see the flags and event handling below for what that verification actually settled.
#
# Two things about Pi's RPC mode do not work the way Claude Code's stream-json mode does, and both
# shape this function:
#
#   1. Pi's RPC process does not reliably exit on stdin EOF. A plain, immediately-closed pipe made it
#      exit - but before the in-flight turn even finished. A FIFO whose sole writer dies (the same
#      shape run_claude_code's own feeder/kill pattern above relies on) left the process running
#      indefinitely in testing. So this function never waits for Pi to exit on its own: it recognizes
#      completion from the event stream itself (`agent_settled`), asks two more RPC commands for the
#      final result text and usage/cost, and then kills the process explicitly.
#   2. `agent_settled` fires whether the turn succeeded or failed - Pi reports a failed completion as
#      an ordinary assistant message with `stopReason: "error"` (or `"aborted"`) rather than a
#      nonzero process exit or a distinct failure event. So success/failure here is read from that
#      field, not from the Pi process's own exit code or from reaching agent_settled at all.
#
# Pi 0.84.x had no MCP mechanism, so report_progress does not carry over to this path (a real gap, left as one
# rather than faked with a bogus tool). The work's Direct tools (DIRECT_TOOLS_MCP_URL) do reach Pi, through
# pi-mcp-adapter: the image bakes it in pinned (pi-extensions/package.json) and run_pi() names it explicitly with
# --extension next to --no-extensions, so only that reviewed package loads and a checkout's own .pi/extensions
# still never runs with the CLI's full, unsandboxed permissions.

# Azure OpenAI and a self-hosted OpenAI-compatible gateway both need setup beyond
# DIRECT_PROVIDER/DIRECT_MODEL alone before pi starts - see the DIRECT_PROVIDER/
# DIRECT_PROVIDER_ENDPOINT/AZURE_OPENAI_API_KEY/DIRECT_PROVIDER_API_KEY entries in the header
# comment above for what each variable carries. Verified against the real, installed 0.84.3 CLI and
# its @earendil-works/pi-ai dependency's source, not assumed from documentation alone:
#
#   - azure-openai-responses is one of Pi's own built-in providers, driven entirely by environment
#     variables it reads natively (AZURE_OPENAI_API_KEY, AZURE_OPENAI_BASE_URL) - no config file, and
#     nothing this function does beyond exporting the base URL, since load_secrets() has already
#     exported the key.
#   - An OpenAI-compatible gateway is not a Pi vendor at all, so it has to be declared as a custom
#     provider in ~/.pi/agent/models.json (docs/models.md) - loaded from plain disk with no network
#     call, so this works under --offline exactly like every other provider here. Only "id" is
#     required in a model entry (pi-coding-agent/dist/core/provider-composer.js defaults everything
#     else - contextWindow, maxTokens, name), so the single configured model is declared with nothing
#     Direct does not already know. The API key is written *by reference*
#     (`"apiKey": "$DIRECT_PROVIDER_API_KEY"`) so pi's own config loader interpolates it against
#     its process environment rather than the literal value ever touching this file - the same
#     out-of-band-secret discipline the GITHUB_TOKEN credential helper above applies, and for the
#     same reason. When no key is configured, pi's openai-completions client still always sends
#     whatever key resolves as an `Authorization: Bearer` header (verified in pi-ai's source - there
#     is no "send no header" path the way Direct's own direct HTTP client for this provider type
#     has), so an unauthenticated gateway gets the harmless placeholder docs/models.md's own example
#     for exactly this case uses, rather than a broken or empty header.
#
# Headroom routing (DIRECT_HEADROOM, issue #586 extending #556) piggybacks on this same function,
# gated on whether start_headroom() actually got the proxy up (HEADROOM_PID set - run_pi() always
# calls start_headroom before this function, precisely so that check is meaningful here). Unlike
# Claude Code, Pi's built-in providers do not read ANTHROPIC_BASE_URL/OPENAI_BASE_URL (verified in
# @earendil-works/pi-ai's provider source - anthropic.js and openai.js both hardcode their baseUrl),
# so routing them through the proxy instead goes through the same models.json
# `providers.<id>.baseUrl` override mechanism every custom provider here already uses (verified in
# pi-coding-agent's provider-composer.js: a configured baseUrl replaces the built-in one for every
# model of that provider). Every case is fail-open: HEADROOM_PID unset (proxy missing, dead, or never
# asked for) leaves the provider configured exactly as it is today, direct to the real endpoint.
#   - anthropic/openai: the plain Claude-path convention (bare host for the Anthropic Messages API,
#     `/v1` suffix for OpenAI's Responses API - openai.js's own built-in baseUrl already carries that
#     suffix, so the override mirrors it) - no model or key entry needed, only the baseUrl.
#   - direct-openai-compatible: baseUrl points at the proxy instead of the real gateway; the real
#     gateway becomes Headroom's own upstream via --openai-api-url, passed by run_pi() when it starts
#     the proxy (see start_headroom() above).
#   - azure-openai-responses (issue #646): AZURE_OPENAI_BASE_URL points at the proxy's `/v1` path
#     instead of the real resource; the real resource's `/openai` path becomes Headroom's own upstream
#     via --openai-api-url, passed by run_pi() when it starts the proxy (see start_headroom() above) -
#     see the header comment's DIRECT_HEADROOM entry for the source-level detail on why both need
#     the explicit path.
configure_pi_provider() {
    local headroom_base="http://127.0.0.1:${HEADROOM_PORT}"

    case "${DIRECT_PROVIDER:-}" in
        anthropic)
            [[ -n "$HEADROOM_PID" ]] || return 0
            local agent_dir="${HOME}/.pi/agent"
            mkdir -p "$agent_dir"
            jq -n --arg baseUrl "$headroom_base" \
                '{providers: {anthropic: {baseUrl: $baseUrl}}}' \
                > "${agent_dir}/models.json"
            ;;
        openai)
            [[ -n "$HEADROOM_PID" ]] || return 0
            local agent_dir="${HOME}/.pi/agent"
            mkdir -p "$agent_dir"
            jq -n --arg baseUrl "${headroom_base}/v1" \
                '{providers: {openai: {baseUrl: $baseUrl}}}' \
                > "${agent_dir}/models.json"
            ;;
        openai-codex)
            # Not routed through Headroom, for the same reason azure-openai-responses is not - see the
            # DIRECT_HEADROOM header comment. This provider talks to the ChatGPT backend rather than
            # to an OpenAI-shaped API, so pointing it at the local proxy would need Headroom to speak
            # that protocol; until it does, routing it would break the session rather than observe it.
            #
            # Pi's own credential store, seeded rather than logged into: `pi` authenticates this
            # provider through an interactive OAuth flow that a worker container has no way to run,
            # so the record minted once on a person's machine is carried here instead. Writing the
            # file is all that is needed - Pi reads it as its own, and refreshes the credential from
            # the refresh token inside it when the access token expires, which is the whole reason
            # the subscription travels as a record rather than as a bare token.
            local agent_dir="${HOME}/.pi/agent" scratch previous_umask
            scratch=$(credential_scratch_dir) || {
                log "Could not read the ${DIRECT_PROVIDER} subscription credential - the session will not authenticate"
                return 0
            }
            mkdir -p "$agent_dir"
            previous_umask=$(umask)
            umask 077

            # --argjson parses the record rather than embedding it as a string, so a malformed one
            # fails here instead of reaching Pi as a credential shaped like nothing it knows. The
            # Direct already refuses an unusable record at dispatch; this is the second line of
            # that same defence, and it says so rather than leaving an empty file behind.
            if jq -n \
                --arg provider "$DIRECT_PROVIDER" \
                --argjson credential "${DIRECT_PI_OAUTH_CREDENTIAL:-null}" \
                '{($provider): $credential}' > "$scratch/pi-auth.json.tmp" 2>/dev/null \
                && mv "$scratch/pi-auth.json.tmp" "$scratch/pi-auth.json" \
                && chmod 600 "$scratch/pi-auth.json" \
                && ln -sfn "$scratch/pi-auth.json" "${agent_dir}/auth.json"; then
                log "Seeded Pi's credential store for ${DIRECT_PROVIDER}"
            else
                rm -f "$scratch/pi-auth.json.tmp"
                log "Could not read the ${DIRECT_PROVIDER} subscription credential - the session will not authenticate"
            fi
            umask "$previous_umask"
            ;;
        zai)
            # Nothing to configure: Pi declares its own zai provider, fixed to Z.ai's public
            # endpoint, and reads ZAI_API_KEY from its scoped launch environment.
            # The case exists to say that explicitly -
            # a provider id with no case reads as forgotten rather than deliberate.
            log "Using Pi's built-in Z.ai provider"
            ;;
        azure-openai-responses)
            if [[ -n "$HEADROOM_PID" ]]; then
                export AZURE_OPENAI_BASE_URL="${headroom_base}/v1"
            else
                export AZURE_OPENAI_BASE_URL="${DIRECT_PROVIDER_ENDPOINT:-}"
            fi
            ;;
        direct-openai-compatible)
            local agent_dir="${HOME}/.pi/agent"
            mkdir -p "$agent_dir"

            local api_key_value='unused'
            if [[ -n "${DIRECT_PROVIDER_API_KEY:-}" ]]; then
                # Unexpanded on purpose, the same security property as the GITHUB_TOKEN credential
                # helper above: this literal string reaches models.json so pi's own config loader
                # resolves it against its process environment per request, rather than the key value
                # ever being written to the file.
                # shellcheck disable=SC2016
                api_key_value='$DIRECT_PROVIDER_API_KEY'
            fi

            local base_url="${DIRECT_PROVIDER_ENDPOINT:-}"
            if [[ -n "$HEADROOM_PID" ]]; then
                base_url="${headroom_base}/v1"
            fi

            jq -n \
                --arg baseUrl "$base_url" \
                --arg model "${DIRECT_MODEL:-}" \
                --arg apiKey "$api_key_value" \
                '{providers: {"direct-openai-compatible": {baseUrl: $baseUrl, api: "openai-completions", apiKey: $apiKey, models: [{id: $model}]}}}' \
                > "${agent_dir}/models.json"
            ;;
    esac
}

# Samples the Pi process's own peak resident set size and cumulative CPU time from /proc
# (Cratis/Stagehand#638) - unlike run_claude_code's `time -v` wrapping, `pi`'s real PID is relied on
# by the TERM/INT traps (AGENT_PID=$PI_PID below), so it cannot be wrapped without replacing that PID
# with the wrapper's own. This only measures the `pi` process itself, not subprocesses it spawns for
# tool calls - a known, acceptable approximation absent a cgroup-based alternative. Updates the
# running-maximum PI_PEAK_MEMORY_BYTES and the latest PI_CPU_SECONDS; a no-op once the process has
# exited and /proc/$pid is gone.
sample_pi_usage() {
    local pid="$1"
    if [[ -r "/proc/$pid/status" ]]; then
        local hwm_kb
        hwm_kb=$(awk '/^VmHWM:/ { print $2 }' "/proc/$pid/status" 2>/dev/null)
        if [[ -n "$hwm_kb" ]]; then
            local hwm_bytes=$((hwm_kb * 1024))
            [[ $hwm_bytes -gt $PI_PEAK_MEMORY_BYTES ]] && PI_PEAK_MEMORY_BYTES=$hwm_bytes
        fi
    fi
    if [[ -r "/proc/$pid/stat" ]]; then
        # Field 2 (comm) is parenthesized and may itself contain spaces, so everything up to the
        # last ") " is stripped before splitting the remaining, fixed-width fields. utime/stime are
        # fields 14/15 overall, i.e. 12/13 (indices 11/12) in the remainder.
        local stat rest fields utime stime
        stat=$(cat "/proc/$pid/stat" 2>/dev/null)
        rest="${stat#*) }"
        read -ra fields <<<"$rest"
        utime="${fields[11]:-}"
        stime="${fields[12]:-}"
        if [[ -n "$utime" && -n "$stime" ]]; then
            PI_CPU_SECONDS=$(awk -v u="$utime" -v s="$stime" -v tck="$PI_CLK_TCK" 'BEGIN { printf "%.3f", (u + s) / tck }')
        fi
    fi
}

run_pi() {
    log "Starting Pi CLI (provider: ${DIRECT_PROVIDER:-anthropic}, model: ${DIRECT_MODEL:-default})"

    # The worker image owns this allow-list. --no-extensions below disables global and project
    # discovery; these explicit local package roots are the only reviewed extension code Pi loads.
    # shellcheck source=/dev/null
    source /usr/local/share/direct/pi-extension-allow-list.sh
    # The work's Direct tools (DIRECT_TOOLS_MCP_URL) reach the session as one fixed `direct_tools` server in
    # ~/.pi/agent/mcp.json, through the same credential bridge Claude Code and Copilot use, with its tools declared
    # directly. --tools below allow-lists the built-in tools and only that server's tools (`mcp__direct_tools__*`; an
    # entry starting with mcp__ makes --tools filter MCP tools too), which keeps pi-mcp-adapter's `mcp` gateway - it can
    # also add servers by URL - and every other server out of the session. A checkout's own .mcp.json or .pi/mcp.json
    # never runs: --no-approve leaves the project untrusted, and the adapter blocks project-scoped servers then.
    # Keep reviewed extensions (including authentication); only in bundle-diff mode is the MCP adapter omitted.
    PI_TOOLS=read,bash,edit,write,grep,find,ls
    if [[ "${DIRECT_RUN_MODE:-}" != bundle-diff && -n "${DIRECT_TOOLS_MCP_URL:-}" ]]; then
        prepare_mcp_credentials || fail "Could not prepare MCP credentials"
        mkdir -p "${HOME}/.pi/agent" || fail "Could not configure Direct tools MCP"
        jq -n --arg credential_dir "$MCP_CREDENTIAL_DIR" \
            '{mcpServers: {direct_tools: {command: "node", args: ["/usr/local/lib/direct-progress-mcp/credential-mcp-server.mjs", ($credential_dir + "/direct-tools.json")], exposure: "direct", description: "Cratis Direct tools for this work"}}}' \
            > "${HOME}/.pi/agent/mcp.json" || fail "Could not configure Direct tools MCP"
        PI_TOOLS+=,'mcp__direct_tools__*'
    fi
    if [[ "${DIRECT_RUN_MODE:-}" == bundle-diff ]]; then
        local extensions=() index
        for ((index=0; index<${#PI_EXTENSION_ARGS[@]}; index+=2)); do
            if [[ "${PI_EXTENSION_ARGS[index+1]}" != */pi-mcp-adapter ]]; then
                extensions+=("${PI_EXTENSION_ARGS[index]}" "${PI_EXTENSION_ARGS[index+1]}")
            fi
        done
        PI_EXTENSION_ARGS=("${extensions[@]}")
    fi

    PI_PEAK_MEMORY_BYTES=0
    PI_CPU_SECONDS=0
    PI_CLK_TCK=$(getconf CLK_TCK 2>/dev/null || echo 100)

    PI_MODEL_ARGS=()
    PI_PROFILE_ARGS=()
    if [[ -n "${DIRECT_AI_PROFILE_PROMPT_FILE:-}" ]]; then
        [[ -f "$DIRECT_AI_PROFILE_PROMPT_FILE" ]] || { log "Reviewed AI profile prompt is missing"; exit 1; }
        PI_PROFILE_ARGS+=(--append-system-prompt "$(cat "$DIRECT_AI_PROFILE_PROMPT_FILE")")
    fi
    # Pi 1.x rejects --provider without --model ("--provider requires --model") and exits before
    # reading a single command, so a worker with no model fails here, loudly, rather than at the
    # CLI. Dropping --provider instead would let Pi fall back to its own default provider, which is
    # never the server-side approved one.
    if [[ -z "${DIRECT_MODEL:-}" ]]; then
        log "Pi 1.x selects a provider only together with a model; DIRECT_MODEL is required"
        exit 1
    fi
    PI_MODEL_ARGS+=(--model "${DIRECT_MODEL}")

    PI_STREAM_FILE=/tmp/pi-stream.jsonl
    : > "$PI_STREAM_FILE"
    PI_DONE_MARKER=/tmp/pi-done
    PI_REJECTED_FILE=/tmp/pi-rejected
    PI_CONSUMER_DONE=/tmp/pi-consumer-done
    rm -f "$PI_DONE_MARKER" "$PI_REJECTED_FILE" "$PI_CONSUMER_DONE"

    PIPE=/tmp/pi-in
    mkfifo "$PIPE"

    # The pipe's write end is held open for the whole session by a dedicated process, independent of
    # the feeder below - the piece whose absence killed every Pi session: Pi's RPC mode treats a
    # closed stdin as the client leaving and exits 0 mid-turn, before a single assistant event, so
    # the fifo may never close while the session is expected to keep running. Stopped by
    # stop_pipe_holder on every session-end path below.
    sleep infinity > "$PIPE" &
    PIPE_HOLDER_PID=$!

    # Feeder: the initial prompt as a `prompt` command, then every line arriving on the container's
    # stdin becomes a `steer` command queued into the running session - Pi's own dedicated command
    # for injecting text into an already-running turn (see wrap_pi_prompt/wrap_pi_steer above). Reads
    # fd 3 - the container's real stdin dup'd near the top of this file - because a background job's
    # inherited fd 0 is /dev/null (see the exec 3<&0 note there). Killed once the session settles,
    # alongside the Pi process itself (see the function comment above).
    {
        wrap_pi_prompt_file "$PROMPT_FILE"
        while IFS= read -r -u 3 line; do
            [[ -n "$line" ]] && wrap_pi_steer "$line"
        done
    } > "$PIPE" &
    FEEDER_PID=$!

    # Headroom (DIRECT_HEADROOM, issue #586, azure-openai-responses added by #646): started before
    # configure_pi_provider() so that function can see whether the proxy actually came up (HEADROOM_PID)
    # and wire the provider at it only then - the same fail-open ordering run_claude_code() uses.
    # --openai-api-url is only needed for the two providers whose real endpoint is otherwise unknown to
    # Headroom (anthropic/openai use Headroom's own vendor defaults):
    #   - direct-openai-compatible: Headroom wants a bare origin and appends its own
    #     /v1/chat/completions, so a configured endpoint that already carries /v1 (the OpenAI-SDK-style
    #     convention DIRECT_PROVIDER_ENDPOINT follows) is stripped here to avoid doubling it up.
    #   - azure-openai-responses: DIRECT_PROVIDER_ENDPOINT is the bare resource origin
    #     (AzureOpenAIProviderClient.cs uses it directly as the prefix before
    #     /openai/deployments/...), so Headroom's upstream needs /openai appended to land requests on
    #     the same .../openai/v1/responses path Pi's direct client would target.
    HEADROOM_ARGS=()
    if [[ "${DIRECT_PROVIDER:-}" == "direct-openai-compatible" && -n "${DIRECT_PROVIDER_ENDPOINT:-}" ]]; then
        HEADROOM_ARGS=(--openai-api-url "${DIRECT_PROVIDER_ENDPOINT%/v1}")
    elif [[ "${DIRECT_PROVIDER:-}" == "azure-openai-responses" && -n "${DIRECT_PROVIDER_ENDPOINT:-}" ]]; then
        HEADROOM_ARGS=(--openai-api-url "${DIRECT_PROVIDER_ENDPOINT%/}/openai")
    fi
    start_headroom "${HEADROOM_ARGS[@]}" && log "Model requests route through Headroom"

    configure_pi_provider

    PI_STARTED_AT=$(date +%s%3N)

    # --no-approve/--no-extensions: a cloned repository is untrusted input, and Pi's project-local
    # settings/extensions are arbitrary code that would otherwise run with the CLI's own full
    # permissions (Pi has no built-in sandbox or per-tool approval step at all - verified against
    # docs/security.md and docs/containerization.md - so there is no "skip permissions" flag to pass
    # the way claude -p needs --dangerously-skip-permissions; declining project trust is the
    # equivalent safety decision here). --no-session: this container is thrown away after one unit of
    # work. --no-skills/--no-prompt-templates/--no-themes: no such resources ship in this image - the
    # Claude Skills vendored for Cratis/Stagehand#118 live under the Claude image's ~/.claude/skills
    # (see Dockerfile.claude) in a format Pi 0.84.x has no loader for, so they stay unused here rather
    # than half-applied.
    # --offline: skips Pi's own startup version/catalog network calls, verified to still resolve
    # --model patterns correctly (catalogs ship built into the package). --tools: the full built-in
    # toolset by name, matching Claude Code's default tool availability - grep/find/ls are off by
    # default in Pi 0.84.x otherwise. --provider is always DIRECT_PROVIDER, resolved server-side
    # against the Direct's own approved-providers allow-list - never a value this script invents.
    exec_agent_with_credentials "${DIRECT_PROVIDER:-anthropic}" pi --mode rpc \
        --no-session \
        --no-approve \
        --offline \
        --no-extensions \
        "${PI_EXTENSION_ARGS[@]}" \
        --no-skills \
        --no-prompt-templates \
        --no-themes \
        --provider "${DIRECT_PROVIDER:-anthropic}" \
        --tools "$PI_TOOLS" \
        "${PI_PROFILE_ARGS[@]}" \
        "${PI_MODEL_ARGS[@]}" < "$PIPE" > >(
            while IFS= read -r event; do
                printf '%s\n' "$event"
                printf '%s\n' "$event" >> "$PI_STREAM_FILE"
                EVENT_TYPE=$(jq -r '.type // empty' <<<"$event" 2>/dev/null)
                if [[ "$EVENT_TYPE" == "agent_settled" ]]; then
                    printf '%s\n' '{"id":"direct-final-text","type":"get_last_assistant_text"}' > "$PIPE"
                    printf '%s\n' '{"id":"direct-final-stats","type":"get_session_stats"}' > "$PIPE"
                fi
                if [[ "$(jq -r '.id // empty' <<<"$event" 2>/dev/null)" == "direct-final-stats" ]]; then
                    touch "$PI_DONE_MARKER"
                fi

                # The `prompt` command can itself come back rejected - "success: false means the
                # prompt was rejected before acceptance" per docs/rpc.md, verified firsthand: a
                # session with no usable credential for the selected provider gets exactly this,
                # synchronously, and never starts a turn at all - no agent_start, no agent_settled,
                # nothing the checks above would ever see. Caught here as its own, distinct, terminal
                # outcome rather than falling through to the generic "exited before settling" failure
                # (accurate, but discards the one line of the whole session that says why).
                if [[ "$EVENT_TYPE" == "response" ]] &&
                    [[ "$(jq -r '.command // empty' <<<"$event" 2>/dev/null)" == "prompt" ]] &&
                    [[ "$(jq -r '.success' <<<"$event" 2>/dev/null)" == "false" ]]; then
                    jq -r '.error // "Pi rejected the prompt"' <<<"$event" 2>/dev/null > "$PI_REJECTED_FILE"
                    touch "$PI_DONE_MARKER"
                fi
            done

            # Marks the event-consuming subshell's own completion, distinct from the Pi process
            # dying. The two are not the same moment: this reads from Pi's stdout through the process
            # substitution's own pipe, which can still hold buffered, unprocessed lines - including
            # the very "prompt rejected" line above - after the Pi process itself has already exited.
            # Waiting on process liveness alone raced this subshell and lost often enough in testing
            # to be worth this explicit marker instead.
            touch "$PI_CONSUMER_DONE"
        ) &
    PI_PID=$!

    # Published for the TERM/INT traps, so a stopped or evicted container stops the agent before it
    # pushes. The polling loop below keeps this path interruptible without the background-and-wait
    # dance run_claude_code needs: the foreground command a signal can land during is a 0.1s sleep.
    AGENT_PID=$PI_PID

    # Waits for the two follow-up responses above, or for a rejected prompt, or for this subshell's
    # own consumer to finish reading everything Pi ever wrote (see the comment on PI_CONSUMER_DONE
    # above) - not for Pi's own process to exit, and not merely for it to die, per the function
    # comment above. A generous 180s safety ceiling applies to this round trip specifically, not to
    # the work itself, which agent_settled has by definition already finished.
    PI_WAITED=0
    while [[ ! -f "$PI_DONE_MARKER" ]] && [[ ! -f "$PI_CONSUMER_DONE" ]] && [[ $PI_WAITED -lt 1800 ]]; do
        sample_pi_usage "$PI_PID"
        sleep 0.1
        PI_WAITED=$((PI_WAITED + 1))
    done
    sample_pi_usage "$PI_PID"

    kill "$FEEDER_PID" 2>/dev/null || true
    stop_pipe_holder
    kill "$PI_PID" 2>/dev/null || true
    wait "$PI_PID" 2>/dev/null
    PI_EXIT=$?
    AGENT_PID=""

    # The session is over one way or another (settled, rejected, or the process died before either) -
    # reported to the log and stopped here, once, so every exit path below - both early failures and
    # the normal success/failure branches further down - is covered by this single call.
    stop_headroom

    if [[ ! -f "$PI_DONE_MARKER" ]]; then
        log "Pi CLI exited with ${PI_EXIT} before settling"
        report failed "Pi CLI exited with ${PI_EXIT} before completing" 0 0 0 0 "$PI_CPU_SECONDS" "$PI_PEAK_MEMORY_BYTES"
        exit 1
    fi

    if [[ -f "$PI_REJECTED_FILE" ]]; then
        REJECTION=$(cat "$PI_REJECTED_FILE")
        log "Pi rejected the prompt: ${REJECTION}"
        report failed "${REJECTION:-Pi rejected the prompt}" 0 0 0 0 "$PI_CPU_SECONDS" "$PI_PEAK_MEMORY_BYTES"
        exit 1
    fi

    LAST_ASSISTANT_EVENT=$(jq -c 'select(.type == "message_end" and .message.role == "assistant")' "$PI_STREAM_FILE" 2>/dev/null | tail -1)
    STOP_REASON=$(jq -r '.message.stopReason // empty' <<<"$LAST_ASSISTANT_EVENT" 2>/dev/null)
    ERROR_MESSAGE=$(jq -r '.message.errorMessage // empty' <<<"$LAST_ASSISTANT_EVENT" 2>/dev/null)

    FINAL_TEXT_EVENT=$(jq -c 'select(.type == "response" and .id == "direct-final-text")' "$PI_STREAM_FILE" 2>/dev/null | tail -1)
    FINAL_STATS_EVENT=$(jq -c 'select(.type == "response" and .id == "direct-final-stats")' "$PI_STREAM_FILE" 2>/dev/null | tail -1)
    RESULT=$(jq -r '.data.text // empty' <<<"$FINAL_TEXT_EVENT" 2>/dev/null)

    # get_session_stats reports cacheRead/cacheWrite apart from input - summed into INPUT_TOKENS the
    # same way Claude's cache_creation/cache_read fields are, for a comparable figure across harnesses.
    INPUT_TOKENS=$(jq -r '(.data.tokens.input // 0) + (.data.tokens.cacheRead // 0) + (.data.tokens.cacheWrite // 0)' <<<"$FINAL_STATS_EVENT" 2>/dev/null || echo 0)
    OUTPUT_TOKENS=$(jq -r '.data.tokens.output // 0' <<<"$FINAL_STATS_EVENT" 2>/dev/null || echo 0)
    COST=$(jq -r '.data.cost // 0' <<<"$FINAL_STATS_EVENT" 2>/dev/null || echo 0)

    # Pi's RPC protocol reports no duration anywhere in its own events (unlike Claude's `result` event,
    # which carries duration_ms directly) - computed here from wall-clock instead.
    DURATION=$(( $(date +%s%3N) - PI_STARTED_AT ))

    # Before reporting anything: the Direct acts on the report, so the branch has to be on
    # the remote by the time it arrives. The EXIT trap pushes too, but only after that.
    if ! push_workspaces; then
        report failed "Could not push committed work"
        exit 1
    fi

    if [[ "$STOP_REASON" == "error" ]] && QUOTA_CODE=$(quota_exhaustion_code "$ERROR_MESSAGE"); then
        log "Pi agent turn stopped because the provider's quota is used up"
        report failed "${ERROR_MESSAGE}" "$INPUT_TOKENS" "$OUTPUT_TOKENS" "$COST" "$DURATION" "$PI_CPU_SECONDS" "$PI_PEAK_MEMORY_BYTES" \
            quotaExhausted "${DIRECT_PROVIDER:-anthropic}" "${DIRECT_MODEL:-}" "$QUOTA_CODE"
        exit 1
    fi

    if [[ "$STOP_REASON" == "error" || "$STOP_REASON" == "aborted" ]]; then
        log "Pi agent turn ended with stopReason=${STOP_REASON}"
        report failed "${ERROR_MESSAGE:-Pi agent turn ended with stopReason ${STOP_REASON}}" "$INPUT_TOKENS" "$OUTPUT_TOKENS" "$COST" "$DURATION" "$PI_CPU_SECONDS" "$PI_PEAK_MEMORY_BYTES"
        exit 1
    fi

    if [[ "${DIRECT_RUN_MODE:-}" == bundle-diff ]]; then
        complete_worker "${RESULT:-Work completed}" "$INPUT_TOKENS" "$OUTPUT_TOKENS" "$COST" "$DURATION" "$PI_CPU_SECONDS" "$PI_PEAK_MEMORY_BYTES"
    else
        verify_workspaces
        report completed "${RESULT:-Work completed}" "$INPUT_TOKENS" "$OUTPUT_TOKENS" "$COST" "$DURATION" "$PI_CPU_SECONDS" "$PI_PEAK_MEMORY_BYTES"
    fi
    log "Done"
}

# The Copilot path - drives GitHub's Copilot CLI (@github/copilot) in its programmatic mode
# instead of Claude Code or Pi. Three things about that mode shape this function, and
# each is a deliberate difference from the two above rather than an omission:
#
#   1. There is no steering channel. Copilot's documented programmatic stdin mode reads a single
#      prompt through EOF and exits after running it. Pipe the file without --prompt (which ignores
#      stdin) so a large prompt does not have to fit in one OS argument.
#
#   2. There is no system-prompt flag. Claude takes --append-system-prompt-file and Pi takes
#      --append-system-prompt; Copilot CLI takes neither, and its custom-instructions mechanism
#      (AGENTS.md / .github/copilot-instructions.md) lives in the checkout, which is untrusted input
#      this script must not write into. The reviewed AI profile prompt is therefore prepended to the
#      prompt itself - the same content, delivered the one way this CLI accepts it.
#
#   3. Headroom is not wired in. The proxy speaks the first-party Anthropic and OpenAI APIs; a
#      Copilot session talks to GitHub's own Copilot endpoints, which it cannot forward. Routing it
#      there would break the session rather than compress it, so the session goes direct and the log
#      says so - the same "a preset upstream wins" reasoning run_claude_code() applies to Z.ai.
run_copilot() {
    log "Starting Copilot CLI (model: ${DIRECT_MODEL:-default})"

    if [[ "${DIRECT_HEADROOM:-}" == "1" ]]; then
        log "DIRECT_HEADROOM is set but the Copilot harness cannot route through it - continuing without it"
    fi

    # See point 2 above. Written to a new file rather than appended to DIRECT_PROMPT_FILE, which is
    # delivered read-only on the credentials volume.
    COPILOT_PROMPT_FILE="$PROMPT_FILE"
    if [[ -n "${DIRECT_AI_PROFILE_PROMPT_FILE:-}" ]]; then
        [[ -f "$DIRECT_AI_PROFILE_PROMPT_FILE" ]] || { log "Reviewed AI profile prompt is missing"; exit 1; }
        COPILOT_PROMPT_FILE=/tmp/copilot-prompt.md
        cat "$DIRECT_AI_PROFILE_PROMPT_FILE" > "$COPILOT_PROMPT_FILE"
        printf '\n\n' >> "$COPILOT_PROMPT_FILE"
        cat "$PROMPT_FILE" >> "$COPILOT_PROMPT_FILE"
    fi

    COPILOT_MODEL_ARGS=()
    if [[ -n "${DIRECT_MODEL:-}" ]]; then
        COPILOT_MODEL_ARGS+=(--model "${DIRECT_MODEL}")
    fi

    # The same report_progress MCP server the Claude path wires in, with the same
    # DIRECT_PROGRESS_URL/DIRECT_CALLBACK_TOKEN contract - Copilot CLI is an MCP client, so the
    # server is consumed verbatim rather than reinvented. The schema is Copilot's own
    # (~/.copilot/mcp-config.json): `type: "local"` for a stdio server, and an explicit tools list.
    # Written even when no DIRECT_PROGRESS_URL was handed out, exactly as run_claude_code() does:
    # the tool then reports every call as a soft failure to the agent instead of special-casing it
    # away here. Passed with --additional-mcp-config so the checkout's own .mcp.json cannot displace
    # it - the session-scoped option has the highest precedence in the CLI's own merge order.
    prepare_mcp_credentials || fail "Could not prepare MCP credentials"
    COPILOT_MCP_CONFIG=/tmp/copilot-mcp-config.json
    jq -cn \
        --arg progress_url "$AGENT_PROGRESS_URL" \
        --arg credential_dir "$MCP_CREDENTIAL_DIR" \
        '{
            mcpServers: {
                direct_progress: {
                    type: "local",
                    command: "node",
                    args: ["/usr/local/lib/direct-progress-mcp/progress-mcp-server.mjs"],
                    env: {
                        DIRECT_PROGRESS_URL: $progress_url
                    },
                    tools: ["*"]
                }
            }
        }' > "$COPILOT_MCP_CONFIG"
    if [[ -n "${DIRECT_TOOLS_MCP_URL:-}" ]]; then
        jq --arg credential_dir "$MCP_CREDENTIAL_DIR" \
            '.mcpServers.direct_tools = {type: "local", command: "node", args: ["/usr/local/lib/direct-progress-mcp/credential-mcp-server.mjs", ($credential_dir + "/direct-tools.json")], tools: ["*"]}' \
            "$COPILOT_MCP_CONFIG" > /tmp/copilot-mcp-direct-tools-config.json || fail "Could not configure Direct tools MCP"
        mv /tmp/copilot-mcp-direct-tools-config.json "$COPILOT_MCP_CONFIG" || fail "Could not configure Direct tools MCP"
    fi

    COPILOT_MCP_ARGS=(--additional-mcp-config "@${COPILOT_MCP_CONFIG}")
    [[ "${DIRECT_RUN_MODE:-}" != bundle-diff ]] || COPILOT_MCP_ARGS=()

    COPILOT_STREAM_FILE=/tmp/copilot-stream.jsonl
    : > "$COPILOT_STREAM_FILE"
    COPILOT_EXIT_FILE=/tmp/copilot-exit
    rm -f "$COPILOT_EXIT_FILE"

    # GNU time's own report of the wrapped command's resource usage, read back by the same two
    # helpers the Claude path uses - `time` returns the wrapped command's status, so PIPESTATUS[1]
    # below is still the CLI's own exit code rather than the wrapper's.
    COPILOT_TIME_FILE=/tmp/copilot-time
    rm -f "$COPILOT_TIME_FILE"

    COPILOT_STARTED_AT=$(date +%s%3N)

    # Backgrounded and waited on for the same reason run_claude_code() is: bash defers a trapped
    # signal received during a *foreground* command until that command finishes, and Kubernetes
    # signals only this process - so an evicted container would never run its push.
    #
    # --allow-all-tools/--allow-all-paths/--allow-all-urls: the CLI refuses to act non-interactively
    # without at least the first (its own documentation calls it required for programmatic use), and
    # this container is the sandbox - the equivalent decision to Claude's
    # --dangerously-skip-permissions and Pi's --no-approve. --no-ask-user: there is nobody to answer.
    # --output-format json emits JSONL, one object per line, which is what makes the stream readable
    # below. --no-color keeps the log free of escape sequences.
    {
        cat "$COPILOT_PROMPT_FILE" |
        exec_agent_with_credentials copilot /usr/bin/time -v -o "$COPILOT_TIME_FILE" -- copilot \
            --allow-all-tools \
            --allow-all-paths \
            --allow-all-urls \
            --no-ask-user \
            --no-color \
            --output-format json \
            "${COPILOT_MCP_ARGS[@]}" \
            "${COPILOT_MODEL_ARGS[@]}" |
        while IFS= read -r event; do
            printf '%s\n' "$event"
            printf '%s\n' "$event" >> "$COPILOT_STREAM_FILE"
        done
        printf '%s' "${PIPESTATUS[1]}" > "$COPILOT_EXIT_FILE"
    } &
    AGENT_PID=$!
    wait "$AGENT_PID"
    AGENT_PID=""
    COPILOT_EXIT=$(cat "$COPILOT_EXIT_FILE" 2>/dev/null || echo '')
    COPILOT_EXIT=${COPILOT_EXIT:-1}

    # The CLI's JSONL event names are not part of its documented interface, so nothing here depends
    # on one: the final text is the last line carrying any of the fields the stream is observed to
    # use for it, and a line that carries none contributes nothing. A release that renames them
    # costs the summary text, never the work - which has already been done and pushed by this point.
    RESULT=$(jq -rs '[.[] | (.data.text? // .text? // .content? // .response? // .message?)
                          | select(type == "string") | select(length > 0)] | last // ""' \
        "$COPILOT_STREAM_FILE" 2>/dev/null || echo '')

    # Usage, when the stream reports any. Copilot meters premium requests rather than tokens, so a
    # session commonly reports none at all - summed across whatever the stream did carry, and left
    # at zero otherwise with a line in the log saying so, rather than presented as a measured zero.
    INPUT_TOKENS=$(jq -rs '[.[] | (.usage?.input_tokens? // .usage?.prompt_tokens? // .usage?.input? // 0)] | add // 0 | floor' "$COPILOT_STREAM_FILE" 2>/dev/null || echo 0)
    OUTPUT_TOKENS=$(jq -rs '[.[] | (.usage?.output_tokens? // .usage?.completion_tokens? // .usage?.output? // 0)] | add // 0 | floor' "$COPILOT_STREAM_FILE" 2>/dev/null || echo 0)
    INPUT_TOKENS=${INPUT_TOKENS:-0}
    OUTPUT_TOKENS=${OUTPUT_TOKENS:-0}
    if [[ "$INPUT_TOKENS" == "0" && "$OUTPUT_TOKENS" == "0" ]]; then
        log "Copilot reported no token usage for this session - Copilot meters premium requests, not tokens"
    fi

    # Copilot bills entitlement rather than per-token cost, so there is no cost to report. Reported
    # as zero because the callback's contract has no "unknown", and stated here so a reader does not
    # take a zero for a measurement.
    COST=0
    DURATION=$(( $(date +%s%3N) - COPILOT_STARTED_AT ))
    CPU_SECONDS=$(claude_cpu_seconds_from_time_file "$COPILOT_TIME_FILE")
    MEMORY_BYTES=$(claude_memory_bytes_from_time_file "$COPILOT_TIME_FILE")

    # Before reporting anything: the dispatching product acts on the report, so the branch has to be
    # on the remote by the time it arrives. The EXIT trap pushes too, but only after that.
    if ! push_workspaces; then
        report failed "Could not push committed work"
        exit 1
    fi

    # The quota check reads only what the CLI reported as an error. RESULT is the last text of any
    # kind, which on a failed session may be the agent's own prose about quotas rather than the
    # error that ended it - so an error event, or an errored result event, is the only evidence.
    COPILOT_ERROR=$(jq -rs '[.[]
                              | select(((.type? // "") | tostring | test("error"; "i")) or (.is_error? == true))
                              | (.data.message? // .message? // .error?.message? // .error? // .data.text? // .text? // .result?)
                              | select(type == "string") | select(length > 0)] | last // ""' \
        "$COPILOT_STREAM_FILE" 2>/dev/null || echo '')

    if [[ ${COPILOT_EXIT} -ne 0 ]] && QUOTA_CODE=$(quota_exhaustion_code "$COPILOT_ERROR"); then
        log "Copilot session stopped because the provider's quota is used up (exit ${COPILOT_EXIT})"
        report failed "${RESULT}" 0 0 0 0 "$CPU_SECONDS" "$MEMORY_BYTES" \
            quotaExhausted "${DIRECT_PROVIDER:-github-copilot}" "${DIRECT_MODEL:-}" "$QUOTA_CODE"
        exit 1
    fi

    if [[ ${COPILOT_EXIT} -ne 0 ]] || { [[ "${DIRECT_RUN_MODE:-}" == bundle-diff && -z "$RESULT" ]]; }; then
        log "Copilot CLI exited with ${COPILOT_EXIT}"
        report failed "${RESULT:-Copilot CLI exited with ${COPILOT_EXIT}}" 0 0 0 0 "$CPU_SECONDS" "$MEMORY_BYTES"
        exit 1
    fi

    if [[ "${DIRECT_RUN_MODE:-}" == bundle-diff ]]; then
        complete_worker "${RESULT:-Work completed}" "$INPUT_TOKENS" "$OUTPUT_TOKENS" "$COST" "$DURATION" "$CPU_SECONDS" "$MEMORY_BYTES"
    else
        verify_workspaces
        report completed "${RESULT:-Work completed}" "$INPUT_TOKENS" "$OUTPUT_TOKENS" "$COST" "$DURATION" "$CPU_SECONDS" "$MEMORY_BYTES"
    fi
    log "Done"
}

prepare_ai_profile_prompt() {
    local manifest="${DIRECT_AI_CONFIGURATION_MANIFEST:-}"
    local directory="${DIRECT_AI_PROFILE_DIRECTORY:-}"
    [[ -z "$manifest" || -z "$directory" ]] && return 0

    local workspace="${DIRECT_WORKSPACE_ROOT:-/workspace}"
    local output=/tmp/direct-ai-profile-prompt.md
    : > "$output"
    while IFS= read -r profile; do
        local repository_has_profile=false
        while IFS= read -r repository_config; do
            if jq -e --arg profile "$profile" '.profiles // [] | index($profile) != null' "$repository_config" >/dev/null 2>&1; then
                repository_has_profile=true
                break
            fi
        done < <(find "$workspace" -path '*/.cratis/ai.json' -type f -print 2>/dev/null)
        [[ "$repository_has_profile" == true ]] && continue

        local profile_file="${directory}/ai-profile-${profile//\//-}.md"
        [[ -f "$profile_file" ]] || { log "Reviewed AI profile content is missing for ${profile}"; exit 1; }
        printf '\n\n' >> "$output"
        cat "$profile_file" >> "$output"
    done < <(jq -r '.items[] | select(.kind == "Profile" and .enabled == true) | .id' "$manifest")

    if [[ -s "$output" ]]; then
        export DIRECT_AI_PROFILE_PROMPT_FILE="$output"
    else
        unset DIRECT_AI_PROFILE_PROMPT_FILE
    fi
}

validate_ai_configuration_manifest() {
    local manifest="${DIRECT_AI_CONFIGURATION_MANIFEST:-}"
    [[ -z "$manifest" ]] && return 0
    [[ -f "$manifest" ]] || { log "AI configuration manifest is missing"; exit 1; }

    jq -e '
        (.harness | type == "string") and
        (.items | type == "array") and
        (all(.items[];
            (.id | type == "string" and length > 0) and
            (.source | type == "string" and (startswith("npm:") or startswith("cratis-ai:"))) and
            (.origin == "Global" or .origin == "Repository") and
            (.enabled == true)))' "$manifest" >/dev/null || {
        log "AI configuration manifest is invalid"
        exit 1
    }

    if grep -Eqi 'api[_-]?key|access[_-]?token|refresh[_-]?token|password|credential' "$manifest"; then
        log "AI configuration manifest contains a secret-shaped field"
        exit 1
    fi

    log "Validated $(jq '.items | length' "$manifest") resolved AI configuration item(s)"
}

validate_ai_configuration_manifest
prepare_ai_profile_prompt

# The one place the harness is chosen. Deliberately a case over exact values with Claude Code as the
# default arm rather than a chain of "not pi" tests: a mistake here does not fail loudly, it runs the
# wrong agent against somebody's repository with somebody else's credential. An unknown value lands
# on Claude Code, which is what every container did before DIRECT_HARNESS existed - it must never
# silently become Copilot or Pi. Pinned by for_entrypoint/copilot-harness-selection.sh.
case "${DIRECT_HARNESS:-}" in
    pi)
        run_pi
        ;;
    copilot)
        run_copilot
        ;;
    *)
        run_claude_code
        ;;
esac
