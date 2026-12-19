"""
Benchmark throughput & latency for Web-ChamThi (Docker Sandbox & SQL Grader via REST API).

Usage:
  python docs/benchmarks/benchmark_api.py --base-url http://localhost:5050 \
      --username student --password 123456 --question-id 1 --language cpp --count 20
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import statistics
import time
import urllib.error
import urllib.request

DEFAULT_SOURCES = {
    "cpp": "#include <iostream>\nusing namespace std;\nint main(){long long a,b;if(cin>>a>>b)cout<<a+b;return 0;}",
    "python": "import sys\ndata = sys.stdin.read().split()\nif len(data)>=2: print(int(data[0])+int(data[1]))",
    "java": "import java.util.*;\npublic class Main{public static void main(String[] a){Scanner s=new Scanner(System.in);if(s.hasNextLong())System.out.print(s.nextLong()+s.nextLong());}}",
    "javascript": "const fs=require('fs');const d=fs.readFileSync(0,'utf8').trim().split(/\\s+/);if(d.length>=2)console.log(Number(d[0])+Number(d[1]));",
    "sql": "SELECT Name, Score FROM Students WHERE Score >= 8 ORDER BY Id;",
}


def http_json(method: str, url: str, payload: dict | None = None, token: str | None = None) -> dict:
    body = json.dumps(payload).encode("utf-8") if payload is not None else None
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    req = urllib.request.Request(url, data=body, headers=headers, method=method)
    with urllib.request.urlopen(req, timeout=30) as resp:
        return json.loads(resp.read().decode("utf-8"))


def percentile(sorted_vals: list[float], pct: float) -> float:
    if not sorted_vals:
        return 0.0
    idx = min(len(sorted_vals) - 1, max(0, int(round((pct / 100.0) * (len(sorted_vals) - 1)))))
    return sorted_vals[idx]


def run_one(base_url: str, token: str, question_id: int, language: str, source: str, input_text: str) -> tuple[bool, float, str]:
    t0 = time.perf_counter()
    try:
        res = http_json(
            "POST",
            f"{base_url}/api/submissions/run-custom",
            {"language": language, "sourceCode": source, "customInput": input_text, "questionId": question_id},
            token=token,
        )
        elapsed_ms = (time.perf_counter() - t0) * 1000.0
        status = res.get("status", "Unknown")
        return status == "Success", elapsed_ms, status
    except urllib.error.HTTPError as ex:
        elapsed_ms = (time.perf_counter() - t0) * 1000.0
        return False, elapsed_ms, f"HTTP_{ex.code}"
    except Exception as ex:
        elapsed_ms = (time.perf_counter() - t0) * 1000.0
        return False, elapsed_ms, f"ERR:{ex}"


def main() -> None:
    parser = argparse.ArgumentParser(description="Benchmark Web-ChamThi sandbox latency & throughput")
    parser.add_argument("--base-url", default="http://localhost:5050")
    parser.add_argument("--username", default="student")
    parser.add_argument("--password", default="123456")
    parser.add_argument("--question-id", type=int, default=1)
    parser.add_argument("--language", choices=list(DEFAULT_SOURCES.keys()), default="cpp")
    parser.add_argument("--count", type=int, default=10, help="Total requests (note SubmitPolicy allows 6/min/user by default)")
    parser.add_argument("--concurrency", type=int, default=4)
    parser.add_argument("--input", default="3 5")
    args = parser.parse_args()

    base = args.base_url.rstrip("/")
    login = http_json("POST", f"{base}/api/auth/login", {"username": args.username, "password": args.password})
    token = login["token"]
    source = DEFAULT_SOURCES[args.language]

    t_start = time.perf_counter()
    results: list[tuple[bool, float, str]] = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.concurrency) as pool:
        futs = [
            pool.submit(run_one, base, token, args.question_id, args.language, source, args.input)
            for _ in range(args.count)
        ]
        for fut in concurrent.futures.as_completed(futs):
            results.append(fut.result())
    total_sec = time.perf_counter() - t_start

    ok = [r for r in results if r[0]]
    latencies = sorted(r[1] for r in ok)
    statuses: dict[str, int] = {}
    for _, _, st in results:
        statuses[st] = statuses.get(st, 0) + 1

    print(f"=== Benchmark {args.language.upper()} ({args.count} jobs, concurrency={args.concurrency}) ===")
    print(f"Total time   : {total_sec:.2f}s")
    print(f"Throughput   : {(len(ok) / max(total_sec, 1e-6)) * 60.0:.1f} successful jobs/min")
    print(f"Success rate : {len(ok)}/{len(results)} ({statuses})")
    if latencies:
        print(f"Latency avg  : {statistics.mean(latencies):.1f} ms")
        print(f"Latency p50  : {percentile(latencies, 50):.1f} ms")
        print(f"Latency p95  : {percentile(latencies, 95):.1f} ms")


if __name__ == "__main__":
    main()

