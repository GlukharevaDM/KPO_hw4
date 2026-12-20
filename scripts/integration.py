#!/usr/bin/env python3

import concurrent.futures
import json
import os
import subprocess
import time
import urllib.error
import urllib.request
import uuid
from decimal import Decimal
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

BASE = os.environ.get(
    "MARKET_URL",
    f"http://localhost:{os.environ.get('MARKET_PORT', '8081')}"
)

TIMEOUT = 90


def compose(*args):
    return subprocess.check_output(
        ["docker", "compose", *args],
        cwd=ROOT,
        text=True,
        timeout=120
    ).strip()


def sql(service, database, statement):
    return compose(
        "exec", "-T", service,
        "psql", "-U", "market", "-d", database,
        "-v", "ON_ERROR_STOP=1",
        "-qAt", "-c", statement
    )


def api(method, path, user, expected, body=None):
    url = f"{BASE}{path}?user_id={user}"

    data = None if body is None else json.dumps(body).encode()

    request = urllib.request.Request(
        url,
        method=method,
        data=data,
        headers={"Content-Type": "application/json"}
    )

    try:
        response = urllib.request.urlopen(request, timeout=20)
    except urllib.error.HTTPError as error:
        response = error

    with response:
        payload = response.read().decode()

        assert response.code == expected, (
            method, path, expected, response.code, payload
        )

        return (
            json.loads(payload, parse_float=Decimal)
            if payload else None
        )


def wait(predicate, label):
    end = time.monotonic() + TIMEOUT

    while time.monotonic() < end:
        result = predicate()

        if result:
            return result

        time.sleep(0.35)

    raise AssertionError(f"Timed out: {label}")


def fresh_user():
    user = str(uuid.uuid4())

    assert api("POST", "/accounts", user, 201)["balance"] == 0

    return user


def topup(user, amount):
    return api(
        "POST",
        "/accounts/top-up",
        user,
        200,
        {"amount": amount}
    )


def balance(user):
    return Decimal(
        api("GET", "/accounts/balance", user, 200)["balance"]
    )


def order(user, amount):
    result = api(
        "POST",
        "/orders",
        user,
        202,
        {
            "amount": amount,
            "description": "Integration test"
        }
    )

    assert result["status"] == "NEW"

    return result["id"]


def get(user, oid):
    return api("GET", "/orders/" + oid, user, 200)


def completed(user, oid):
    def predicate():
        row = get(user, oid)
        return row if row["status"] != "NEW" else None

    return wait(predicate, "order " + oid)


def parallel(fn, values):
    with concurrent.futures.ThreadPoolExecutor(
        max_workers=12
    ) as executor:
        return list(executor.map(fn, values))


def test_api():
    user = fresh_user()

    api("POST", "/accounts", user, 409)

    api("POST", "/accounts/top-up",
        user, 400, {"amount": -1})

    api("POST", "/accounts/top-up",
        user, 400, {"amount": 0.001})

    api("POST", "/orders",
        user, 400, {"amount": 0})

    other = str(uuid.uuid4())

    api("GET", "/accounts/balance", other, 404)

    api("POST", "/accounts/top-up",
        other, 404, {"amount": 1})

    topup(user, 100)

    paid = order(user, 30)

    assert completed(user, paid)["status"] == "FINISHED"
    assert balance(user) == 70

    failed = order(user, 100)

    assert completed(user, failed)["status"] == "CANCELLED"
    assert balance(user) == 70

    no_account = order(other, 10)

    assert completed(other, no_account)["status"] == "CANCELLED"

    api("GET", "/orders/" + paid, other, 404)

    assert len(api("GET", "/orders", user, 200)) == 2

    print("PASS: API operations and validation", flush=True)

    return user, paid


def test_replay(user, oid):
    before = balance(user)

    event = sql("orders-db", "orders", f"""
        SELECT id FROM outbox
        WHERE payload::jsonb->>'orderId' = '{oid}'
    """)

    uuid.UUID(event)

    duplicate = str(uuid.uuid4())

    sql("orders-db", "orders", f"""
        BEGIN;

        UPDATE outbox SET sent_at = NULL
        WHERE id = '{event}';

        INSERT INTO outbox(id, queue, payload)
        SELECT
            '{duplicate}',
            queue,
            jsonb_set(
                payload::jsonb,
                '{{messageId}}',
                to_jsonb('{duplicate}'::text)
            )::text
        FROM outbox WHERE id = '{event}';

        COMMIT;
    """)

    wait(
        lambda: sql("payments-db", "payments", f"""
            SELECT count(*) FROM inbox
            WHERE message_id IN ('{event}', '{duplicate}')
        """) == "2",
        "duplicate payment request"
    )

    assert sql("payments-db", "payments", f"""
        SELECT count(*) FROM payments
        WHERE order_id = '{oid}'
    """) == "1"

    assert sql("payments-db", "payments", f"""
        SELECT count(*) FROM outbox
        WHERE payload::jsonb->>'orderId' = '{oid}'
    """) == "1"

    assert balance(user) == before
    assert get(user, oid)["status"] == "FINISHED"

    result_id = sql("payments-db", "payments", f"""
        SELECT id FROM outbox
        WHERE payload::jsonb->>'orderId' = '{oid}'
    """)

    uuid.UUID(result_id)

    response_duplicate = str(uuid.uuid4())

    sql("payments-db", "payments", f"""
        BEGIN;

        UPDATE outbox SET sent_at = NULL
        WHERE id = '{result_id}';

        INSERT INTO outbox(id, queue, payload)
        SELECT
            '{response_duplicate}',
            queue,
            jsonb_set(
                payload::jsonb,
                '{{messageId}}',
                to_jsonb('{response_duplicate}'::text)
            )::text
        FROM outbox WHERE id = '{result_id}';

        COMMIT;
    """)

    wait(
        lambda: sql("orders-db", "orders", f"""
            SELECT count(*) FROM inbox
            WHERE message_id IN (
                '{result_id}', '{response_duplicate}'
            )
        """) == "2",
        "duplicate payment result"
    )

    assert get(user, oid)["status"] == "FINISHED"
    assert balance(user) == before

    print("PASS: duplicate messages and effectively exactly once", flush=True)


def test_concurrency():
    user = fresh_user()

    parallel(lambda _: topup(user, 10), range(10))

    assert balance(user) == 100

    ids = parallel(lambda _: order(user, 10), range(20))

    states = parallel(
        lambda oid: completed(user, oid)["status"],
        ids
    )

    assert states.count("FINISHED") == 10
    assert states.count("CANCELLED") == 10
    assert balance(user) == 0

    user = fresh_user()

    topup(user, 100)

    operations = [("buy", 15)] * 12 + [("credit", 5)] * 8

    results = parallel(
        lambda op: (
            order(user, op[1])
            if op[0] == "buy"
            else topup(user, op[1])
        ),
        operations
    )

    ids = [
        result
        for op, result in zip(operations, results)
        if op[0] == "buy"
    ]

    states = parallel(
        lambda oid: completed(user, oid)["status"],
        ids
    )

    expected = 140 - 15 * states.count("FINISHED")

    assert balance(user) == expected
    assert expected >= 0

    print("PASS: concurrent balance operations", flush=True)


def test_outages():
    user = fresh_user()

    topup(user, 100)

    try:
        compose("stop", "rabbitmq")

        oid = order(user, 20)

        assert get(user, oid)["status"] == "NEW"
        assert balance(user) == 100

        assert sql("orders-db", "orders", f"""
            SELECT count(*) FROM outbox
            WHERE payload::jsonb->>'orderId' = '{oid}'
                AND sent_at IS NULL
        """) == "1"

        compose("start", "rabbitmq")

        assert completed(user, oid)["status"] == "FINISHED"
        assert balance(user) == 80

        compose("stop", "payments")

        oid = order(user, 30)

        assert get(user, oid)["status"] == "NEW"

        compose("start", "payments")

        assert completed(user, oid)["status"] == "FINISHED"
        assert balance(user) == 50

    finally:
        compose("start", "rabbitmq", "payments")

    print("PASS: broker and payment service recovery", flush=True)


if __name__ == "__main__":
    user, paid = test_api()
    test_replay(user, paid)
    test_concurrency()
    test_outages()

    print("ALL INTEGRATION SCENARIOS PASSED", flush=True)
