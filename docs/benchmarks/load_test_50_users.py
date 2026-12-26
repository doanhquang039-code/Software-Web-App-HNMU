"""
Load test simulating 50 students from the SAME lab IP simultaneously:
1. Registers & logs in N students concurrently (verifies AuthPolicy does not lock out a 50-seat room).
2. Fetches practice questions & submits SQL concurrently.
3. Polls until every submission settles out of Pending/Grading and prints p50/p95/max latency.

Usage:
    python docs/benchmarks/load_test_50_users.py --base-url http://127.0.0.1:5050 --users 50
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import statistics
import time
import urllib.error
import urllib.request


def api_json(base_url: str, method: str, path: str, token: str | None = None, payload: dict | None = None) -> tuple[int, str]:
    headers = {"Content-Type": "application/json; charset=utf-8"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    data = json.dumps(payload).encode("utf-8") if payload is not None else None
    req = urllib.request.Request(f"{base_url}{path}", data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=30) as resp:
            return resp.status, resp.read().decode("utf-8", errors="replace")
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8", errors="replace")


def percentile(values: list[float], pct: float) -> float:
    if not values:
        return 0.0
    s = sorted(values)
    idx = min(len(s) - 1, int(round((pct / 100.0) * (len(s) - 1))))
    return s[idx]


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--base-url", default="http://127.0.0.1:5050")
    parser.add_argument("--users", type=int, default=50)
    args = parser.parse_args()

    base = args.base_url.rstrip("/")
    n = args.users
    prefix = f"lt_{int(time.time())}"
    pwd = "LoadTestPassword123!"

    print(f"=== Load Test: {n} concurrent users from same IP against {base} ===")

    # 1. Concurrent Register + Login
    def register_and_login(i: int) -> tuple[int, int, str | None, int | None]:
        uname = f"{prefix}_{i}"
        r_code, _ = api_json(base, "POST", "/api/auth/register", payload={
            "username": uname, "fullName": f"Load User {i}", "email": f"{uname}@test.edu.vn", "password": pwd
        })
        l_code, l_body = api_json(base, "POST", "/api/auth/login", payload={"username": uname, "password": pwd})
        if l_code != 200:
            return r_code, l_code, None, None
        obj = json.loads(l_body)
        return r_code, l_code, obj["token"], obj["id"]

    t0 = time.perf_counter()
    with concurrent.futures.ThreadPoolExecutor(max_workers=n) as ex:
        auth_results = list(ex.map(register_and_login, range(n)))
    auth_elapsed = time.perf_counter() - t0
    tokens = [(tok, uid) for _, lc, tok, uid in auth_results if lc == 200 and tok]
    auth_429 = sum(1 for rc, lc, _, _ in auth_results if rc == 429 or lc == 429)
    print(f"[Auth] {len(tokens)}/{n} logged in ({auth_429} hit HTTP 429) in {auth_elapsed:.2f}s")
    if not tokens:
        return 1

    # 2. Pick a SQL practice problem
    p_code, p_body = api_json(base, "GET", "/api/bank/practice", token=tokens[0][0])
    if p_code != 200:
        print(f"[ERROR] /api/bank/practice returned {p_code}")
        return 1
    items = json.loads(p_body)
    sql_item = next((q for q in items if "SQL" in (q.get("tags") or "") or "SQL" in q.get("title", "")), None)
    if not sql_item:
        print("[ERROR] No SQL practice question found.")
        return 1
    qid = sql_item["id"]
    print(f"[Target] Question #{qid}: {sql_item['title']}")

    # 3. Concurrent SQL submissions + wait for completion
    sql_code = "SELECT Name, Score FROM Students WHERE Score >= 8 ORDER BY Id ASC;"

    def submit_and_wait(item: tuple[str, int]) -> tuple[int, str, float]:
        tok, uid = item
        start = time.perf_counter()
        s_code, s_body = api_json(base, "POST", "/api/submissions", token=tok, payload={
            "questionId": qid, "studentId": uid, "language": "sql", "sourceCode": sql_code
        })
        if s_code != 202:
            return s_code, f"HTTP_{s_code}", (time.perf_counter() - start) * 1000.0
        sub_id = json.loads(s_body)["id"]
        deadline = time.time() + 45
        while time.time() < deadline:
            d_code, d_body = api_json(base, "GET", f"/api/submissions/{sub_id}", token=tok)
            if d_code == 200:
                status = json.loads(d_body).get("status")
                if status and status not in ("Pending", "Grading"):
                    return 202, status, (time.perf_counter() - start) * 1000.0
            time.sleep(0.25)
        return 202, "TIMEOUT", (time.perf_counter() - start) * 1000.0

    t1 = time.perf_counter()
    with concurrent.futures.ThreadPoolExecutor(max_workers=n) as ex:
        sub_results = list(ex.map(submit_and_wait, tokens))
    total_sec = time.perf_counter() - t1

    latencies = [ms for code, st, ms in sub_results if code == 202 and st not in ("TIMEOUT",)]
    status_counts: dict[str, int] = {}
    for _, st, _ in sub_results:
        status_counts[st] = status_counts.get(st, 0) + 1

    print(f"[Submit] Completed {len(latencies)}/{len(tokens)} in {total_sec:.2f}s "
          f"(throughput={len(latencies) / max(0.01, total_sec) * 60:.1f} jobs/min)")
    print(f"[Statuses] {status_counts}")
    if latencies:
        print(f"[Latency ms] avg={statistics.mean(latencies):.1f}  p50={percentile(latencies, 50):.1f}  "
              f"p95={percentile(latencies, 95):.1f}  max={max(latencies):.1f}")

    stuck = status_counts.get("TIMEOUT", 0)
    http_429 = status_counts.get("HTTP_429", 0)
    return 0 if (stuck == 0 and http_429 == 0 and auth_429 == 0) else 1


if __name__ == "__main__":
    raise SystemExit(main())

