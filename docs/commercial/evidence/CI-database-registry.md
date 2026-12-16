# The database job's Postgres image, and why it moved

## What happened

The Database job failed twice in a row on 2026-12-16 without running a single test. From the raw job log on run
49899389400, job 153781754128, step "Initialize containers": the failing image was `postgres:16`, resolved as
`docker.io/library/postgres:16`. The first pull came back authentication-required, and both retries then failed to get
an OAuth token from `auth.docker.io/token` with HTTP 429 Too Many Requests. `mcr.microsoft.com/mssql/server:2022-latest`
pulled normally in the same step.

So it was Docker Hub's anonymous pull limit on a hosted runner, not a broken image and not the code. The run at 5712a2e
had the same job green an hour earlier with the same workflow, which is what a rate limit looks like: the same
instruction, a different answer.

## What changed

- The Postgres service now pulls `mirror.gcr.io/library/postgres:16.16`. It is the same official Docker Official
  Image, served through Google's registry mirror, which does not apply Docker Hub's anonymous pull limit. The tag is
  pinned to a version rather than the moving `16`; 16.16 was confirmed present on Docker Hub and served by the mirror
  on 2026-12-16.
- The SQL Server image is unchanged: it comes from Microsoft's registry, which had no part in the failure and has no
  such limit. Pinning it blind would risk naming a tag that does not exist, which is a worse failure than the one
  being fixed.
- A new step, "Confirm both engines answer", runs `pg_isready` against the Postgres service and `SELECT 1` through
  `sqlcmd` against SQL Server before the tests. A container that never came up now fails the job by name, at the point
  where it went wrong, instead of surfacing later as a wall of failing tests.

## What did not change

The job still runs the SQL tests against a live SQL Server and a live PostgreSQL, still refuses a run where the tests
were skipped (`SANF_REQUIRE_LIVE_DB=1` and the skipped count check), still refuses a run with fewer tests than the
project holds, and still names failing tests as annotations. Nothing about the evidence this job produces is weaker:
the engines are the same engines, at a version that will not move under it.
