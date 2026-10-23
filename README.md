# Job Clock

A local .NET 10 job scheduling API with delayed SHA-256 tasks, status tracking, and cancellation.
Submit a text payload, choose a delay, and retrieve its digest when the job completes.

## Requirements

.NET 10 SDK. No external NuGet packages are required.

## Quick start

```bash
dotnet build
export API_TOKEN='local-job-token-change-me'
dotnet run
```

Submit a job from another terminal:

```bash
export API_TOKEN='local-job-token-change-me'
curl -sS -X POST http://127.0.0.1:8081/jobs \
  -H "Authorization: Bearer $API_TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"kind":"sha256","text":"abc","delaySeconds":10}'
```

The API returns HTTP `202` with a job ID and a `queued` status.
Use the returned ID to inspect the job:

```bash
curl -sS http://127.0.0.1:8081/jobs/JOB_ID \
  -H "Authorization: Bearer $API_TOKEN"
```

After the delay, the status changes to `completed` and `result` contains the
lowercase hexadecimal SHA-256 digest. For `abc`, the result is:

```text
ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad
```

Cancel a queued job:

```bash
curl -i -X DELETE http://127.0.0.1:8081/jobs/JOB_ID \
  -H "Authorization: Bearer $API_TOKEN"
```

Cancellation returns `204`. Jobs that do not exist or are no longer queued
return `409` on cancellation.

## Configuration

| Variable | Description | Default |
|---|---|---|
| `API_TOKEN` | Bearer token, at least 16 characters. | Required |
| `LISTEN_URL` | HTTP listening URL. | `http://127.0.0.1:8081` |

The example token is for development; configure your own value.

## API behavior

| Operation | Success | Other responses |
|---|---|---|
| `POST /jobs` | `202` | `400` invalid input; `503` history capacity reached |
| `GET /jobs/{id}` | `200` | `404` job not found |
| `DELETE /jobs/{id}` | `204` | `409` missing job or job not queued |

All routes require a bearer token. Invalid credentials return `401`.
Only the `sha256` job kind is supported. Text can contain up to 10,000 UTF-16
code units, delays range from 0 to 86,400 seconds, and HTTP request bodies
are limited to 64 KiB. The scheduler retains up to 10,000 jobs.

## Scheduling and storage

The worker checks for due jobs every 250 milliseconds. Jobs are processed in a
single process, and state transitions share a lock with cancellation operations.
Job state is stored in memory and resets on restart. Recurring jobs, persistent
storage, retries, and distributed scheduling are not implemented.

## Tests

```bash
dotnet run -- --self-test
```

The self-test checks that a job does not run early, that its digest is correct,
and that a cancelled job is not executed. Success prints `3 scheduler checks passed`.

## Docker

```bash
docker build -t job-clock .
docker run --rm -p 127.0.0.1:8081:8081 -e API_TOKEN job-clock
```

The image listens on `0.0.0.0:8081` inside the container.

## License

MIT. See [LICENSE](LICENSE).
