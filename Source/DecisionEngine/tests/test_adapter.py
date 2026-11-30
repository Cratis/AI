"""Wire-contract checks without downloading model weights."""
import asyncio
import importlib.util
import json
import os
import sys
import threading
import types
import unittest
from pathlib import Path
from unittest.mock import patch

from fastapi.testclient import TestClient


class Tokenizer:
    mask_token = "[MASK]"

    def __call__(self, text, *, add_special_tokens):
        assert not add_special_tokens
        return {"input_ids": text.split()}


class Router:
    loaded = ["multilingual"]
    loaded_revisions = {"multilingual": "test-revision"}

    def __init__(self, **_kwargs):
        pass

    def load(self, name):
        assert name == "multilingual"
        return types.SimpleNamespace(cfg={"max_len": 512, "head_max_len": 192}, tok=Tokenizer())

    def predict(self, state, questions, model):
        assert model == "multilingual"
        assert state
        assert len(questions) == 1
        return {"answers": {key: (
            {"probabilities": {name: 1 / len(q["criteria"]) for name in q["criteria"]}}
            if q["type"] == "choice" else {"noul": 0.75}
        ) for key, q in questions.items()}}


source = Path(__file__).parents[1] / "adapter.py"
if source.exists():
    sys.path.insert(0, str(source.parent / "upstream"))
    try:
        # Reuse the pinned prompt rendering even on the host; only the model is fake.
        importlib.import_module("laya.common")
    finally:
        sys.path.pop(0)
else:
    source = Path("/opt/laya/adapter.py")
    importlib.import_module("laya.common")


def load_adapter():
    router = types.ModuleType("laya.router")
    router.Router = Router
    with patch.dict(sys.modules, {"laya.router": router}):
        spec = importlib.util.spec_from_file_location("decision_adapter", source)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
    return module


def decision(**fields):
    return {"context": {"text": "some issue"}, "choices": ["bug", "task"], **fields}


class AdapterTests(unittest.TestCase):
    def setUp(self):
        self.module = load_adapter()
        self.addCleanup(self.module.pool.shutdown)
        self.client = TestClient(self.module.app)

    def test_probes_and_model(self):
        self.assertEqual(self.client.get("/readyz").status_code, 200)
        self.assertEqual(self.client.get("/v1/model").json()["revision"], "test-revision")
        self.assertEqual(self.client.get("/metrics").status_code, 200)

    def test_structured_only_single_choice_and_empty_request_id(self):
        response = self.client.post("/v1/decisions", json={"context": {"structured": {"issue": "bug"}}, "choices": ["bug"]})
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["choices"], {"bug": 1.0})
        self.assertEqual(response.json()["requestId"], "")

    def test_batch_order_and_distribution(self):
        decisions = [{"requestId": str(i), "context": {"text": "some issue"},
                      "choices": ["bug", "task"]} for i in range(3)]
        response = self.client.post("/v1/decisions/batch", json={"decisions": decisions})
        self.assertEqual(response.status_code, 200)
        self.assertEqual([r["requestId"] for r in response.json()["results"]], ["0", "1", "2"])
        self.assertAlmostEqual(sum(response.json()["results"][0]["choices"].values()), 1.0)

    def test_labels_select_multiple(self):
        response = self.client.post("/v1/labels", json={"context": {"text": "A bug"},
            "labels": ["bug", "documentation"], "threshold": 0.5})
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["labels"], ["bug", "documentation"])
        self.assertEqual(set(response.json()["probabilities"]), {"bug", "documentation"})

    def test_long_context_is_bounded_for_model(self):
        text = "BEGIN " + "x" * 7900 + " END"
        with patch.object(self.module.router, "predict", wraps=self.module.router.predict) as predict:
            response = self.client.post("/v1/decisions", json=decision(context={"text": text}))
        self.assertEqual(response.status_code, 200)
        model_text = predict.call_args.args[0]["text"]
        self.assertTrue(model_text.startswith("BEGIN "))
        self.assertTrue(model_text.endswith(" END"))
        self.assertLess(len(model_text), 1600)

    def test_many_labels_are_scored_in_bounded_passes(self):
        labels = [f"label-{i}" for i in range(32)]
        response = self.client.post("/v1/labels", json={
            "context": {"text": "A bug"}, "labels": labels})
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["labels"], labels)
        self.assertEqual(list(response.json()["probabilities"]), labels)

    def test_invalid_context_and_duplicate_labels(self):
        self.assertEqual(self.client.post("/v1/decisions", json={"context": {}, "choices": ["x"]}).status_code, 422)
        self.assertEqual(self.client.post("/v1/labels", json={"context": {"text": "issue"},
            "labels": ["bug", "bug"]}).status_code, 422)

    def test_oversized_fields_never_reach_the_router(self):
        large = "å" * 150
        cases = [
            ("decisions", decision(context={"structured": {large: "v"}})),
            ("decisions", decision(context={"structured": {"k": large}})),
            ("decisions", decision(question=large)),
            ("decisions", decision(descriptions={large: "unused"})),
            ("decisions", decision(descriptions={"bug": large})),
            ("decisions", decision(requestId=large, choices=["bug"])),
            ("decisions", decision(choices=[large, "task"])),
            ("labels", {"context": {"text": "some issue"}, "labels": [large]}),
        ]
        with (patch.object(self.module, "MAX_ITEM_BYTES", 256),
              patch.object(self.module.router, "predict") as predict):
            for route, payload in cases:
                with self.subTest(route=route, field=next(reversed(payload))):
                    self.assertEqual(self.client.post(f"/v1/{route}", json=payload).status_code, 413)
            predict.assert_not_called()

    def test_batch_checks_aggregate_fields_before_inference(self):
        item = decision(requestId="a" * 220)
        with (patch.object(self.module, "MAX_ITEM_BYTES", 400),
              patch.object(self.module, "MAX_PAYLOAD_BYTES", 500),
              patch.object(self.module.router, "predict", wraps=self.module.router.predict) as predict):
            self.assertEqual(self.client.post("/v1/decisions", json=item).status_code, 200)
            predict.reset_mock()
            response = self.client.post("/v1/decisions/batch", json={"decisions": [item, item]})
            self.assertEqual(response.status_code, 413)
            predict.assert_not_called()

    def test_batch_rejects_a_late_item_that_would_be_truncated_by_the_model(self):
        context = {"structured": {"body": "x " * 500}}
        cases = {
            "full_sequence": decision(context=context),
            "instructions": decision(question="x " * 195),
            "one_option": decision(descriptions={"bug": "x " * 50}),
            "all_options": decision(choices=[str(i) for i in range(16)],
                                    descriptions={str(i): "x " * 13 for i in range(16)}),
        }
        with patch.object(self.module.router, "predict") as predict:
            for limit, item in cases.items():
                with self.subTest(limit=limit):
                    response = self.client.post("/v1/decisions/batch", json={"decisions": [decision(), item]})
                    self.assertEqual(response.status_code, 413)
            predict.assert_not_called()

    def test_pass_budget_counts_batch_decisions_and_labels_before_inference(self):
        one_choice = decision(choices=["bug"])
        cases = [
            ("decisions/batch", {"decisions": [decision(), decision(), one_choice]}, 200),
            ("decisions/batch", {"decisions": [decision()] * 3}, 413),
            ("labels", {"context": {"text": "some issue"}, "labels": ["a", "b", "c"]}, 413),
        ]
        with (patch.object(self.module, "MAX_PASSES", 2),
              patch.object(self.module.router, "predict", wraps=self.module.router.predict) as predict):
            for route, payload, status in cases:
                with self.subTest(route=route, status=status):
                    response = self.client.post(f"/v1/{route}", json=payload)
                    self.assertEqual(response.status_code, status)
            self.assertEqual(predict.call_count, 2)

    def test_invalid_service_limits_fail_startup(self):
        cases = [("DECISION_MAX_BODY_BYTES", "0"), ("DECISION_MAX_WAITING", "-1"),
                 ("DECISION_MAX_PASSES", "one"), ("DECISION_REQUEST_TIMEOUT_SECONDS", "inf")]
        for setting, value in cases:
            with self.subTest(setting=setting), patch.dict(os.environ, {setting: value}):
                with self.assertRaises(ValueError):
                    load_adapter()


class Exchange:
    def __init__(self, app, method="POST", path="/v1/decisions", length=None):
        self.incoming = asyncio.Queue()
        self.receiving = asyncio.Event()
        self.reads = 0
        self.response = []
        headers = [(b"content-type", b"application/json")]
        if length is not None:
            headers.append((b"content-length", str(length).encode("ascii")))
        scope = {"type": "http", "method": method, "path": path, "root_path": "",
                 "query_string": b"", "headers": headers}
        self.task = asyncio.create_task(app(scope, self.receive, self.send))

    def feed(self, body, more=False):
        self.incoming.put_nowait({"type": "http.request", "body": body, "more_body": more})

    def disconnect(self):
        self.incoming.put_nowait({"type": "http.disconnect"})

    async def receive(self):
        self.reads += 1
        if self.incoming.empty():
            self.receiving.set()
        return await self.incoming.get()

    async def send(self, message):
        self.response.append(message)

    async def result(self):
        await asyncio.wait_for(self.task, 2)
        headers = self.response[0]
        return headers["status"], dict(headers["headers"])


class AdmissionTests(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        self.module = load_adapter()
        self.addCleanup(self.module.pool.shutdown)
        self.body = json.dumps(decision()).encode()

    def post(self, **kwargs):
        return Exchange(self.module.app, **kwargs)

    async def status(self, exchange, status):
        actual, headers = await exchange.result()
        self.assertEqual(actual, status)
        if status == 503:
            self.assertEqual(headers[b"retry-after"], b"1")

    async def test_actual_and_declared_body_limits_are_checked_before_parsing(self):
        limit = len(self.body) + 10
        cases = [(limit - 1, limit - 1, 200), (limit + 1, limit + 1, 413),
                 (limit - 1, None, 200), (limit + 1, None, 413), (limit + 1, limit - 1, 413)]
        with patch.object(self.module, "MAX_BODY_BYTES", limit):
            for actual, declared, status in cases:
                with self.subTest(actual=actual, declared=declared):
                    exchange = self.post(length=declared)
                    exchange.feed(self.body, more=True)
                    exchange.feed(b" " * (actual - len(self.body)))
                    await self.status(exchange, status)
                    if declared is not None and declared > limit:
                        self.assertEqual(exchange.reads, 0)

    async def test_slow_body_times_out_and_disconnect_during_body_frees_slot(self):
        with (patch.object(self.module, "MAX_WAITING", 0),
              patch.object(self.module, "REQUEST_TIMEOUT", 0.15)):
            for disconnected in (False, True):
                with self.subTest(disconnected=disconnected):
                    slow = self.post()
                    slow.feed(self.body[:8], more=True)
                    await asyncio.wait_for(slow.receiving.wait(), 1)
                    if disconnected:
                        slow.disconnect()
                        await asyncio.wait_for(slow.task, 1)
                        self.assertEqual(slow.response, [])
                    else:
                        await self.status(slow, 503)
                    next_request = self.post()
                    next_request.feed(self.body)
                    await self.status(next_request, 200)

    async def test_unfinished_worker_keeps_its_slot_then_releases_capacity(self):
        loop = asyncio.get_running_loop()
        diagnostics = []
        loop.set_exception_handler(lambda _, context: diagnostics.append(context))
        self.addCleanup(loop.set_exception_handler, None)
        for disconnected in (False, True):
            with self.subTest(disconnected=disconnected):
                await self.exercise_worker_lifetime(disconnected)
        self.assertEqual(diagnostics, [])

    async def exercise_worker_lifetime(self, disconnected):
        loop = asyncio.get_running_loop()
        entered = asyncio.Event()
        release = threading.Event()
        predict = self.module.router.predict

        def hold_worker(context, questions, model):
            loop.call_soon_threadsafe(entered.set)
            if not release.wait(3):
                raise RuntimeError("test did not release worker")
            return predict(context, questions, model)

        with patch.object(self.module.router, "predict", side_effect=hold_worker) as mocked:
            try:
                with patch.object(self.module, "REQUEST_TIMEOUT", 1 if disconnected else 0.15):
                    running = self.post(path="/v1/decisions/batch")
                    running.feed(json.dumps({"decisions": [decision()] * 2}).encode())
                    await asyncio.wait_for(entered.wait(), 1)
                    if disconnected:
                        running.disconnect()
                        await asyncio.wait_for(running.task, 1)
                        self.assertEqual(running.response, [])
                    else:
                        await self.status(running, 503)

                with patch.object(self.module, "REQUEST_TIMEOUT", 0.15):
                    expired = self.post()
                    expired.feed(self.body)
                    await asyncio.wait_for(expired.receiving.wait(), 1)
                    excess = self.post()
                    await self.status(excess, 503)
                    self.assertEqual(excess.reads, 0)
                    await self.status(Exchange(self.module.app, method="GET", path="/readyz"), 200)
                    await self.status(expired, 503)
                    self.assertEqual(mocked.call_count, 1)

                admitted = self.post()
                admitted.feed(self.body)
                await asyncio.wait_for(admitted.receiving.wait(), 1)
                release.set()
                await self.status(admitted, 200)
                self.assertEqual(mocked.call_count, 2)
            finally:
                release.set()


if __name__ == "__main__":
    unittest.main()
