# Cratis Decision Engine (Laya)

Decision API v1 implemented as a small FastAPI adapter around stock [Laya](https://github.com/NandhaKishorM/laya) at commit `4066d5d5fbf08b66c6757ddeedbd797bd7655bc0`. The source under `upstream/` is copied unmodified from that commit (including Apache-2.0 LICENSE). The Dockerfile follows Laya's CPU image build with a Cratis adapter entry point. The adapter runs in **the same process and memory limit** as the preloaded model. For upstream updates, replace `upstream/` from a reviewed pinned commit, update the revision in Dockerfile/docs, and rerun tests. Never silently track `main`.

Build and run locally (Docker + network for the first Hugging Face download):

```sh
docker build -t cratis/decision-engine:local Source/DecisionEngine
docker run --rm --name cratis-decision-engine --cpus=2 --memory=2g --memory-swap=2g \
  -p 127.0.0.1:8080:8080 -v decision-model-cache:/home/laya/.cache/huggingface \
  cratis/decision-engine:local
# in another shell:
DECISION_ENGINE_BASE_URL=http://127.0.0.1:8080 Source/DecisionEngine/decision-engine-test.sh
python3 Source/DecisionEngine/benchmark.py
```

From the repository root, tests without weights: `docker run --rm --entrypoint python -v "$PWD/Source/DecisionEngine/tests:/tests:ro" cratis/decision-engine:local -m unittest discover -s /tests`.

Default model: `convaiinnovations/laya-multilingual` (mmBERT-base, 322M); checkpoint revision `55cf4c4ebb4ebe31b2550e8bdf3bd21b99753851`. Environment: `DECISION_LAYA_MODEL` (`multilingual`, `english`, or `typed-decisions`), `DECISION_MODEL_REVISION`, `LAYA_THREADS=2`, `HF_HOME=/home/laya/.cache/huggingface`. Only the selected checkpoint is preloaded. English/typed-decisions are larger and **not validated under 2 GiB**; English OOM-killed locally. Keep revisions pinned. The built-in C# model name is for display and usage reporting; it does not switch models per request.

## API

`GET /healthz` is liveness, `GET /readyz` readiness after preload, `GET /v1/model` reports the checkpoint, revision, runtime and load time; `GET /metrics` exports request counters. Laya's own `/v1/systemone` is intentionally **not exposed**: letting requests select a second checkpoint could OOM this constrained container. **Only expose on trusted internal networks**: no authentication is configured.

`POST /v1/decisions` accepts `requestId` (optional), `context` containing nonempty `text` and/or `structured` string pairs, `choices` (one to 32 distinct strings), optional `question` and `descriptions` keyed by choice. Response: `requestId`, `choices` (every choice scored, normalized to sum to 1), `model`, `engine`, `latencyMs`. `POST /v1/decisions/batch` accepts `{ "decisions": [ ... ] }` (max 32) and returns `{ "results": [ ... ] }` in the same order. It serializes inference for bounded memory; batch saves network round trips, not model time. This preserves the existing C# `BuiltInDecisionEngineClient` contract.

`POST /v1/labels` is **multi-label**: `{ "context": { "text": "Issue title and body" }, "labels": ["bug", "documentation"], "threshold": 0.5, "descriptions": {} }`. Response: `{ "labels": [...], "probabilities": { "bug": 0.7, "documentation": 0.6 }, "model": "...", "latencyMs": 123 }`. Each candidate is independently asked as a Laya `noul` question. Labels are scored one per forward pass and inference text longer than 1,500 characters keeps its first and last 750 characters. Valid 8K contexts OOM-killed 2 GiB pods (even for one label on Apple Silicon); callers may still send up to 8K, but middle text is not read by the model. This retains the existing text window at the cost of information loss and higher multi-label latency. Evaluate that trade-off on representative issues. The C# `BuiltInDecisionEngineClient.ClassifyLabels` calls this route. Direct integration is tracked by [Cratis/Direct#1287](https://github.com/Cratis/Direct/issues/1287). These probabilities need calibration on your issues before automating labels.

## Service limits

Inference POSTs reserve capacity before reading the body. The following environment variables configure the limits for each adapter process. Startup rejects invalid values. The Docker image runs one server worker per process.

| Variable | Default | What it limits |
| --- | --- | --- |
| `DECISION_MAX_BODY_BYTES` | 1,048,576 (1 MiB) | Bytes received per request, including chunked bodies. An oversized declared length is refused without reading the body. |
| `DECISION_MAX_ITEM_BYTES` | 65,536 (64 KiB) | UTF-8 JSON bytes per validated decision or labels payload, including keys, context, question, choices or labels, descriptions, and request ID. The full text counts before the model's text window is applied. |
| `DECISION_MAX_PAYLOAD_BYTES` | 1,048,576 (1 MiB) | Sum of the validated item sizes for the whole request, including a batch. |
| `DECISION_MAX_TOKENS` | 512 | Tokens per model pass, including serialized context, rendered instructions, options, and special tokens. The checkpoint's sequence, question head, and option limits also apply. Requests that would require the model to truncate its input are refused. |
| `DECISION_MAX_PASSES` | 32 | Model passes per request: one per multi-choice decision or candidate label, zero for a single-choice decision. The entire batch is checked before any pass runs. |
| `DECISION_MAX_WAITING` | 1 | Additional admitted requests beyond one execution slot. Requests still sending their bodies use admission capacity too. Set to `0` to admit only one request at a time. |
| `DECISION_REQUEST_TIMEOUT_SECONDS` | 30 | Elapsed seconds from admission through body read, queue wait, and inference. |

Byte, token, and pass limits must be positive integers. The waiting limit must be a nonnegative integer, and the timeout must be positive and finite. The existing API field and item count limits still apply.

- **413 Payload Too Large:** A body, validated payload, token, or pass limit was exceeded. Reduce or split the input before retrying. The adapter does not drop choices or return partial batch results.
- **503 Service Unavailable** with **`Retry-After: 1`**: No admission slot was available, or the request exceeded its deadline. Back off before retrying. A timeout or disconnect does not interrupt a native model call already in progress; it holds its slot until it returns. Expired or disconnected requests do not start any more model passes. Use external supervision if you need to terminate a hung call.

Health, readiness, model metadata, and metrics do not use admission slots. Check representative batches, deadlines, and peak memory in your deployment before increasing any budget.

## Known limitations

The packaged image on Apple Silicon Docker Desktop (2 CPU / 2 GiB) answered ten sample issues: 30 sequential decisions in 4.12 s, 30 batched in 3.97 s, and ten multi-label requests in 6.96 s. A 100-request short-prompt benchmark yielded p50 92.33 ms, p95 96.92 ms, p99 99.63 ms and 10.76 req/s, followed by 40 concurrent-client requests at 10.91 req/s with no failures. Memory after these tests was ~1.912 GiB / 2 GiB. An earlier Compose trial using the same checkpoint reached **1.996 GiB / 2 GiB** and restarted once after the issue workload. Labeling also missed obvious examples. This is an experiment, **not demonstrated stable or accurate on the production x86 node**. Do not deploy automatically on the strength of local latency; verify OOM events, memory high-water mark, and issue-label quality in staging first.
