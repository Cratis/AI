"""Cratis Decision API v1 adapter for stock Laya. No Laya source changes."""
import asyncio
import math
import os
import threading
import time
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone

from fastapi import FastAPI, HTTPException, Request
from fastapi.responses import JSONResponse, PlainTextResponse
from pydantic import BaseModel, Field, model_validator
from laya.common import encode_text, render_options, serialize_state
from laya.router import Router
from starlette._utils import get_route_path


def integer_setting(name, default, minimum=1):
    try:
        value = int(os.environ.get(name, default))
    except ValueError:
        value = minimum - 1
    if value < minimum:
        raise ValueError(f"{name} must be an integer >= {minimum}")
    return value


def deadline_setting():
    name = "DECISION_REQUEST_TIMEOUT_SECONDS"
    try:
        value = float(os.environ.get(name, "30"))
    except ValueError:
        value = 0
    if not math.isfinite(value) or value <= 0:
        raise ValueError(f"{name} must be a positive finite number")
    return value


MAX_BODY_BYTES = integer_setting("DECISION_MAX_BODY_BYTES", 1024 * 1024)
MAX_ITEM_BYTES = integer_setting("DECISION_MAX_ITEM_BYTES", 64 * 1024)
MAX_PAYLOAD_BYTES = integer_setting("DECISION_MAX_PAYLOAD_BYTES", 1024 * 1024)
MAX_TOKENS = integer_setting("DECISION_MAX_TOKENS", 512)
MAX_PASSES = integer_setting("DECISION_MAX_PASSES", 32)
MAX_WAITING = integer_setting("DECISION_MAX_WAITING", 1, minimum=0)
REQUEST_TIMEOUT = deadline_setting()
INFERENCE_PATHS = {"/v1/decisions", "/v1/decisions/batch", "/v1/labels"}
RETRY_HEADERS = {"Retry-After": "1"}
DEADLINE_DETAIL = "inference deadline exceeded"

MODEL = os.environ.get("DECISION_LAYA_MODEL", "multilingual")
if MODEL not in ("multilingual", "english", "typed-decisions"):
    raise ValueError(f"unsupported Laya checkpoint: {MODEL}")
MODEL_ID = "convaiinnovations/laya" + (f"-{MODEL}" if MODEL != "english" else "")
REVISION = os.environ.get("DECISION_MODEL_REVISION", "55cf4c4ebb4ebe31b2550e8bdf3bd21b99753851")
router = Router(device="cpu", revision=REVISION, max_loaded=1)
agent = router.load(MODEL)  # only one checkpoint: fail startup rather than silently download another
PASS_TOKEN_LIMIT = min(MAX_TOKENS, agent.cfg.get("max_len", 512))
HEAD_TOKEN_LIMIT = agent.cfg.get("head_max_len", 192)
loaded_at = datetime.now(timezone.utc).isoformat()
app = FastAPI(title="Cratis Decision Engine (Laya)")
pool = ThreadPoolExecutor(max_workers=1)
gate = asyncio.Lock()
completed = 0
failed = 0


class Admission:
    def __init__(self, active):
        self.active = active
        self.deadline = time.monotonic() + REQUEST_TIMEOUT
        self.stopped = threading.Event()
        self.executing = False
        self.closed = False

    def check(self):
        if self.stopped.is_set() or time.monotonic() >= self.deadline:
            raise HTTPException(503, DEADLINE_DETAIL, headers=RETRY_HEADERS)

    def close(self):
        self.closed = True
        self.stopped.set()
        if not self.executing:
            self.active.discard(self)

    def finish(self, future):
        gate.release()
        self.executing = False
        if self.closed:
            self.active.discard(self)
        future.exception()  # also observe errors after the caller has gone


def declared_too_large(scope):
    limit = str(MAX_BODY_BYTES).encode("ascii")
    for name, value in scope["headers"]:
        if name == b"content-length" and value.isdigit():
            digits = value.lstrip(b"0")
            if (len(digits), digits) > (len(limit), limit):
                return True
    return False


async def read_body(scope, receive):
    if declared_too_large(scope):
        raise HTTPException(413, "request body exceeds byte limit")
    body = bytearray()
    while True:
        message = await receive()
        if message["type"] == "http.disconnect":
            return None
        chunk = message.get("body", b"")
        if len(body) + len(chunk) > MAX_BODY_BYTES:
            raise HTTPException(413, "request body exceeds byte limit")
        body.extend(chunk)
        if not message.get("more_body", False):
            return bytes(body)


def is_inference(scope):
    return (scope["type"] == "http" and scope["method"] == "POST"
            and get_route_path(scope) in INFERENCE_PATHS)


class InferenceAdmission:
    def __init__(self, app):
        self.app = app
        self.active = set()

    async def __call__(self, scope, receive, send):
        if not is_inference(scope):
            await self.app(scope, receive, send)
            return
        if len(self.active) >= 1 + MAX_WAITING:
            response = JSONResponse({"detail": "inference capacity full"}, 503, headers=RETRY_HEADERS)
            await response(scope, receive, send)
            return
        await self.admit(scope, receive, send)

    async def admit(self, scope, receive, send):
        admission = Admission(self.active)
        self.active.add(admission)  # reserve before the first await, including body reads
        scope.setdefault("state", {})["admission"] = admission
        response_started = False

        async def track_response(message):
            nonlocal response_started
            if message["type"] == "http.response.start":
                response_started = True
            await send(message)

        try:
            async with asyncio.timeout(admission.deadline - time.monotonic()):
                await self.exchange(scope, receive, track_response)
        except (HTTPException, TimeoutError) as exc:
            if not response_started:
                if isinstance(exc, TimeoutError):
                    exc = HTTPException(503, DEADLINE_DETAIL, headers=RETRY_HEADERS)
                response = JSONResponse({"detail": exc.detail}, exc.status_code, headers=exc.headers)
                await response(scope, receive, send)
        finally:
            admission.close()

    async def exchange(self, scope, receive, send):
        body = await read_body(scope, receive)
        if body is None:
            return
        admission = scope["state"]["admission"]

        async def watch_disconnect():
            while (await receive())["type"] != "http.disconnect":
                pass
            admission.stopped.set()

        async def replay_body():
            nonlocal body
            if body is not None:
                chunk, body = body, None
                return {"type": "http.request", "body": chunk}
            await asyncio.shield(disconnect)
            return {"type": "http.disconnect"}

        disconnect = asyncio.create_task(watch_disconnect())
        handler = asyncio.create_task(self.app(scope, replay_body, send))
        try:
            done, _ = await asyncio.wait((handler, disconnect), return_when=asyncio.FIRST_COMPLETED)
            if handler in done:
                await handler
            if disconnect in done:
                disconnect.result()
        finally:
            admission.stopped.set()
            handler.cancel()
            disconnect.cancel()
            await asyncio.gather(handler, disconnect, return_exceptions=True)


app.add_middleware(InferenceAdmission)


class Context(BaseModel):
    text: str | None = Field(default=None, max_length=8000)
    structured: dict[str, str] | None = None

    @model_validator(mode="after")
    def requires_content(self):
        if not (self.text or "").strip() and not self.structured:
            raise ValueError("context must contain text or structured data")
        return self


class Decision(BaseModel):
    requestId: str = ""
    context: Context
    choices: list[str] = Field(min_length=1, max_length=32)
    question: str | None = None
    descriptions: dict[str, str] = Field(default_factory=dict)


class Batch(BaseModel):
    decisions: list[Decision] = Field(min_length=1, max_length=32)


class Labels(BaseModel):
    context: Context
    labels: list[str] = Field(min_length=1, max_length=32)
    threshold: float = Field(default=0.5, ge=0, le=1)
    descriptions: dict[str, str] = Field(default_factory=dict)


def check_choices(choices):
    if len(set(choices)) != len(choices) or any(not c.strip() for c in choices):
        raise HTTPException(422, "choices/labels must be nonempty and unique")


def state(context):
    # Laya's attention memory grows with input tokens. Valid 8K contexts can OOM a
    # 2 GiB pod even for a single label; retain title/prefix and recent suffix.
    text = context.text
    if text and len(text) > 1500:
        text = text[:750] + "\n... [middle truncated] ...\n" + text[-750:]
    return {**({"text": text} if text else {}),
            **({"structured": context.structured} if context.structured else {})}


def decision_passes(request):
    check_choices(request.choices)
    if len(request.choices) == 1:
        return []
    return [{"decision": {
        "type": "choice",
        "instructions": request.question or "Which option best applies to this context?",
        "criteria": {c: request.descriptions.get(c, c) for c in request.choices},
    }}]


def label_passes(request):
    check_choices(request.labels)
    return [{f"label_{i}": {
        "type": "noul",
        "instructions": f"Does this issue warrant the label '{label}'? "
                        f"{request.descriptions.get(label, '')}",
    }} for i, label in enumerate(request.labels)]


def token_count(text):
    return len(encode_text(agent.tok, text.replace(agent.tok.mask_token, " "),
                           add_special_tokens=False)["input_ids"])


def exceeds_option_limits(option_sizes, head_room):
    largest = max(option_sizes)
    if largest > 49:  # pinned build_sequence limits each option to 48 tokens plus its marker
        return True
    per_option = max(4, (HEAD_TOKEN_LIMIT - 16) // len(option_sizes))
    return head_room < 16 and largest > per_option


def check_question_tokens(question, state_tokens):
    kind = question["type"]
    instructions = token_count(f"{kind} question: {question['instructions']}")
    options = render_options({"t": kind, "crit": question.get("criteria")})
    option_sizes = [1 + token_count(" " + text) for text in options]  # includes [MASK]
    option_tokens = sum(option_sizes)
    head_room = HEAD_TOKEN_LIMIT - option_tokens
    if exceeds_option_limits(option_sizes, head_room) or instructions > max(8, head_room):
        raise HTTPException(413, "model input exceeds question token limit")
    if state_tokens + instructions + option_tokens + 4 > PASS_TOKEN_LIMIT:  # [CLS] and three [SEP]
        raise HTTPException(413, "model input exceeds sequence token limit")


def check_item_bytes(items, admission):
    total = 0
    for item in items:
        admission.check()
        size = len(item.model_dump_json().encode("utf-8"))
        total += size
        if size > MAX_ITEM_BYTES or total > MAX_PAYLOAD_BYTES:
            raise HTTPException(413, "decision fields exceed byte limit")


def check_pass_tokens(context, passes, admission):
    if not passes:
        return
    admission.check()
    state_tokens = token_count(serialize_state(context))
    for questions in passes:
        admission.check()
        check_question_tokens(next(iter(questions.values())), state_tokens)


def prepare_inputs(items, make_passes, admission):
    check_item_bytes(items, admission)
    prepared = [(state(item.context), make_passes(item)) for item in items]
    if sum(len(passes) for _, passes in prepared) > MAX_PASSES:
        raise HTTPException(413, "request exceeds inference pass limit")
    # Check the entire batch before any forward pass, including a late invalid item.
    for context, passes in prepared:
        check_pass_tokens(context, passes, admission)
    return prepared


def infer(context, questions, admission):
    admission.check()
    return router.predict(context, questions, model=MODEL)["answers"]


def decide(request, context, passes, admission):
    if not passes:
        return {"requestId": request.requestId, "choices": {request.choices[0]: 1.0},
                "model": MODEL_ID, "engine": "laya-choice/v1", "latencyMs": 0.0}
    started = time.perf_counter()
    probabilities = infer(context, passes[0], admission)["decision"]["probabilities"]
    # Laya rounds to four decimals; renormalize to honor the v1 sum-to-one guarantee.
    total = sum(probabilities.values())
    if not math.isfinite(total) or total <= 0:
        raise ValueError("invalid model probabilities")
    scores = {c: probabilities[c] / total for c in request.choices}
    return {"requestId": request.requestId, "choices": scores, "model": MODEL_ID,
            "engine": "laya-choice/v1", "latencyMs": (time.perf_counter() - started) * 1000}


def decide_request(request, admission):
    items = request.decisions if isinstance(request, Batch) else [request]
    inputs = prepare_inputs(items, decision_passes, admission)
    results = [decide(item, context, passes, admission) for item, (context, passes) in zip(items, inputs)]
    return {"results": results} if isinstance(request, Batch) else results[0]


def classify_labels(request, admission):
    (context, passes), = prepare_inputs([request], label_passes, admission)
    started = time.perf_counter()
    # Score one label per pass to bound peak memory.
    answers = {}
    for questions in passes:
        answers.update(infer(context, questions, admission))
    probabilities = {label: answers[f"label_{i}"]["noul"]
                     for i, label in enumerate(request.labels)}
    return {"labels": [label for label in request.labels if probabilities[label] >= request.threshold],
            "probabilities": probabilities, "model": MODEL_ID,
            "latencyMs": (time.perf_counter() - started) * 1000}


async def submit(fn, arg, admission):
    await gate.acquire()
    try:
        admission.check()
        future = asyncio.get_running_loop().run_in_executor(pool, fn, arg, admission)
    except BaseException:
        gate.release()
        raise
    # Cancelling the HTTP handler does not stop native work. Its callback owns the gate.
    admission.executing = True
    future.add_done_callback(admission.finish)
    await asyncio.wait((future,))  # cancellation of the waiter must not cancel the future
    return future.result()


async def run(fn, arg, admission):
    global completed, failed
    try:
        result = await submit(fn, arg, admission)
        admission.check()
        completed += 1
        return result
    except HTTPException:
        failed += 1
        raise
    except ValueError as exc:
        failed += 1
        raise HTTPException(422, str(exc)) from exc
    except Exception as exc:
        failed += 1
        raise HTTPException(500, "inference failed; check container logs") from exc


@app.get("/healthz")
async def healthz():
    return {"status": "ok"}


@app.get("/readyz")
async def readyz():
    if MODEL not in router.loaded:
        raise HTTPException(503, "model not loaded")
    return {"status": "ready"}


@app.get("/metrics", response_class=PlainTextResponse)
async def metrics():
    return ("# TYPE decision_engine_requests_total counter\n"
            f'decision_engine_requests_total{{status="success"}} {completed}\n'
            f'decision_engine_requests_total{{status="failure"}} {failed}\n')


@app.get("/v1/model")
async def model():
    return {"model": MODEL_ID, "revision": router.loaded_revisions.get(MODEL, "unknown"),
            "runtime": "laya/cpu", "loadedAt": loaded_at}


@app.post("/v1/decisions")
async def decisions(request: Decision, http: Request):
    return await run(decide_request, request, http.state.admission)


@app.post("/v1/decisions/batch")
async def batch(request: Batch, http: Request):
    return await run(decide_request, request, http.state.admission)


@app.post("/v1/labels")
async def labels(request: Labels, http: Request):
    return await run(classify_labels, request, http.state.admission)
